using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Invoicr.Objects;
using Invoicr.Repositories;
using Invoicr.Web.Models;
using Microsoft.Extensions.Options;

namespace Invoicr.Web.Services;

// Export daňového přiznání (DPFDP7) do EPO XML přes XDocument
public class EpoXmlExporter
{
    private const int DefaultFlatExpenseRate = 60;
    private const decimal PercentDivisor = 100m;
    private const string FlagYes = "A";
    private const string FlagNo = "N";
    private const string AttachmentCount = "1";

    private static readonly Regex CUfoRegex = new(@"^\d{3}$");
    private static readonly Regex CPracUfoRegex = new(@"^\d{4}$");
    private static readonly Regex RodneCisloRegex = new(@"^\d{6}/?\d{3,4}$");
    private static readonly Regex CNaceRegex = new(@"^\d{5,6}$");

    private readonly SupplierRepository supplierRepository;
    private readonly InvoiceRepository invoiceRepository;
    private readonly TaxExportOptions defaultOptions;

    public EpoXmlExporter(
        SupplierRepository supplierRepository,
        InvoiceRepository invoiceRepository,
        IOptions<TaxExportOptions> defaultOptions)
    {
        this.supplierRepository = supplierRepository;
        this.invoiceRepository = invoiceRepository;
        this.defaultOptions = defaultOptions.Value;
    }

    // Ověří vstupy pro EPO XML export (vrací seznam konkrétních chyb, prázdný = vše v pořádku)
    public List<string> ValidateExportInputs(int? supplierId, TaxExportOptions? customOptions = null)
    {
        TaxExportOptions opts = customOptions ?? defaultOptions;
        var errors = new List<string>();

        Supplier? supplier = ResolveSupplier(supplierId);
        if (supplier == null)
        {
            errors.Add("Pro export daňového přiznání nejprve přidejte alespoň jednoho dodavatele (poplatníka).");
        }

        if (opts.TaxYear < opts.MinTaxYear || opts.TaxYear > opts.MaxTaxYear)
        {
            errors.Add($"Zdaňovací rok pro formulář DPFDP7 musí být v rozmezí {opts.MinTaxYear} až {opts.MaxTaxYear}.");
        }

        if (opts.ExpenseRatePercent is not (30 or 40 or 60 or 80))
        {
            errors.Add("Výdajový paušál musí být 30, 40, 60 nebo 80 %.");
        }

        string cUfo = (opts.CUfo ?? string.Empty).Trim();
        if (!CUfoRegex.IsMatch(cUfo))
        {
            errors.Add("Kód finančního úřadu (c_ufo) musí být třímístné číslo (např. 451).");
        }

        string cPracUfo = (opts.CPracUfo ?? string.Empty).Trim();
        if (!CPracUfoRegex.IsMatch(cPracUfo))
        {
            errors.Add("Kód územního pracoviště (c_pracufo) musí být čtyřmístné číslo (např. 2001).");
        }

        string rodneCislo = (opts.RodneCislo ?? string.Empty).Trim();
        if (!RodneCisloRegex.IsMatch(rodneCislo))
        {
            errors.Add("Rodné číslo musí mít tvar 9 nebo 10 číslic, případně s lomítkem (např. 900101/1239).");
        }

        string cNace = (opts.CNace ?? string.Empty).Trim();
        if (!string.IsNullOrEmpty(cNace) && !CNaceRegex.IsMatch(cNace))
        {
            errors.Add("Kód činnosti CZ-NACE musí obsahovat 5 nebo 6 číslic (např. 620100).");
        }

        return errors;
    }

    // Spočítá příjmy vybraného poplatníka, paušální výdaje, základ daně a daň k úhradě
    public TaxCalculationSummary CalculateSummary(int? supplierId = null, TaxExportOptions? customOptions = null)
    {
        TaxExportOptions opts = customOptions ?? defaultOptions;
        Supplier? supplier = ResolveSupplier(supplierId);

        List<Invoice> supplierInvoices = supplier != null
            ? invoiceRepository.Items.Where(i => i.SupplierId == supplier.Id).ToList()
            : new List<Invoice>();

        // součet faktur vybraného dodavatele v celých korunách
        decimal rawIncome = supplierInvoices.Sum(i => i.Total);
        decimal totalIncome = Math.Round(rawIncome, 0, MidpointRounding.AwayFromZero);

        // Sazby na výdaje jsou 30, 40, 60 a 80 %. Výchozí je 60 %.
        int expenseRate = NormalizeExpenseRate(opts.ExpenseRatePercent);
        decimal expenses = Math.Round(totalIncome * (expenseRate / PercentDivisor), 0, MidpointRounding.AwayFromZero);

        // Zákonný strop paušálních výdajů podle § 7 odst. 7 ZDP (počítá se z max. základu 2 000 000 Kč)
        if (opts.MaxFlatExpenseIncomeBase > 0)
        {
            decimal maxExpenses = Math.Round(opts.MaxFlatExpenseIncomeBase * (expenseRate / PercentDivisor), 0, MidpointRounding.AwayFromZero);
            if (expenses > maxExpenses)
            {
                expenses = maxExpenses;
            }
        }

        // základ daně a zaokrouhlení na celá sta dolů
        decimal taxBase = Math.Max(0m, totalIncome - expenses);
        decimal roundingUnit = opts.TaxBaseRoundingUnit > 0 ? opts.TaxBaseRoundingUnit : PercentDivisor;
        decimal roundedTaxBase = Math.Floor(taxBase / roundingUnit) * roundingUnit;

        // 15% daň a odečtení slevy na poplatníka
        decimal taxBeforeCredit = Math.Ceiling(roundedTaxBase * (opts.TaxRatePercent / PercentDivisor));
        decimal appliedCredit = Math.Max(0m, opts.TaxpayerCredit);
        decimal finalTax = Math.Max(0m, taxBeforeCredit - appliedCredit);

        return new TaxCalculationSummary
        {
            SupplierName = supplier?.Name ?? "Nevybrán",
            InvoiceCount = supplierInvoices.Count,
            TotalIncome = totalIncome,
            ExpenseRatePercent = expenseRate,
            Expenses = expenses,
            TaxBase = taxBase,
            RoundedTaxBase = roundedTaxBase,
            TaxBeforeCredit = taxBeforeCredit,
            TaxpayerCredit = appliedCredit,
            FinalTax = finalTax
        };
    }

    // Sestaví výsledné EPO XML (<Pisemnost><DPFDP7>...</DPFDP7></Pisemnost>) jako UTF-8 bajty
    public byte[] ExportXml(int? supplierId = null, TaxExportOptions? customOptions = null)
    {
        TaxExportOptions opts = customOptions ?? defaultOptions;
        List<string> validationErrors = ValidateExportInputs(supplierId, opts);
        if (validationErrors.Count > 0)
        {
            throw new ArgumentException(string.Join(" ", validationErrors));
        }

        Supplier supplier = ResolveSupplier(supplierId)!;
        TaxCalculationSummary summary = CalculateSummary(supplier.Id, opts);

        string cUfo = CleanDigits(opts.CUfo);
        string cPracUfo = CleanDigits(opts.CPracUfo);
        string rodneCislo = CleanDigits(opts.RodneCislo);
        string cNace = CleanDigits(opts.CNace);

        // složení XML dokumentu (pořadí vět odpovídá XSD schématu)
        var doc = new XDocument(
            new XDeclaration("1.0", "UTF-8", null),
            new XElement("Pisemnost",
                new XAttribute("nazevSW", opts.SoftwareName),
                new XAttribute("verzeSW", opts.SoftwareVersion),
                new XElement("DPFDP7",
                    new XAttribute("verzePis", opts.FormVersion),
                    BuildVetaD(opts, summary, opts.TaxYear, cUfo),
                    BuildVetaP(opts, supplier, cPracUfo, rodneCislo),
                    BuildVetaO(summary),
                    BuildVetaS(summary),
                    BuildVetaB(),
                    BuildVetaT(summary, cNace)
                )
            )
        );

        return SerializeToUtf8(doc);
    }

    // VetaD - hlavička přiznání a souhrn daně a slev
    private static XElement BuildVetaD(TaxExportOptions opts, TaxCalculationSummary summary, int year, string cUfo)
    {
        return new XElement("VetaD",
            new XAttribute("dokument", opts.DocumentCode),
            new XAttribute("k_uladis", opts.TaxAgendaCode),
            new XAttribute("dap_typ", opts.ReturnType),
            new XAttribute("rok", year.ToString(CultureInfo.InvariantCulture)),
            new XAttribute("zdobd_od", $"01.01.{year}"),
            new XAttribute("zdobd_do", $"31.12.{year}"),
            new XAttribute("c_ufo_cil", cUfo),
            new XAttribute("pln_moc", FlagNo),
            new XAttribute("audit", FlagNo),
            new XAttribute("da_slezap", FormatKc(summary.TaxBeforeCredit)),
            new XAttribute("da_celod13", FormatKc(summary.TaxBeforeCredit)),
            new XAttribute("kc_op15_1a", FormatKc(summary.TaxpayerCredit)),
            new XAttribute("uhrn_slevy35ba", FormatKc(summary.TaxpayerCredit)),
            new XAttribute("da_slevy35ba", FormatKc(summary.FinalTax)),
            new XAttribute("da_slevy35c", FormatKc(summary.FinalTax)),
            new XAttribute("kc_dan_celk", FormatKc(summary.FinalTax)),
            new XAttribute("kc_dan_po_db", FormatKc(summary.FinalTax)),
            new XAttribute("kc_zbyvpred", FormatKc(summary.FinalTax))
        );
    }

    // VetaP - údaje o poplatníkovi
    private static XElement BuildVetaP(TaxExportOptions opts, Supplier supplier, string cPracUfo, string rodneCislo)
    {
        var (firstName, lastName) = SplitName(supplier.Name);
        var (houseNumber, orientationNumber) = SplitHouseNumber(supplier.Address.Number);

        var vetaP = new XElement("VetaP",
            new XAttribute("c_pracufo", cPracUfo),
            new XAttribute("rod_c", rodneCislo),
            new XAttribute("prijmeni", lastName),
            new XAttribute("jmeno", firstName),
            new XAttribute("ulice", supplier.Address.Street),
            new XAttribute("c_pop", CleanDigits(houseNumber)),
            new XAttribute("naz_obce", supplier.Address.City),
            new XAttribute("psc", supplier.Address.PSC > 0 ? supplier.Address.PSC.ToString(CultureInfo.InvariantCulture) : string.Empty),
            new XAttribute("k_stat", opts.CountryCode),
            new XAttribute("stat", opts.CountryName)
        );

        if (!string.IsNullOrWhiteSpace(orientationNumber))
        {
            vetaP.Add(new XAttribute("c_orient", orientationNumber));
        }

        // DIČ přidáme jen pokud má platnou délku pro FO (9 až 10 číslic)
        if (supplier.DIC is not null)
        {
            string dicStr = supplier.DIC.Value.ToString(CultureInfo.InvariantCulture);
            if (dicStr.Length >= opts.MinIndividualDicLength && dicStr.Length <= opts.MaxIndividualDicLength)
            {
                vetaP.Add(new XAttribute("dic", dicStr));
            }
        }

        if (!string.IsNullOrWhiteSpace(supplier.Email))
        {
            vetaP.Add(new XAttribute("email", supplier.Email));
        }

        return vetaP;
    }

    // VetaO - 2. oddíl (základ daně)
    private static XElement BuildVetaO(TaxCalculationSummary summary)
    {
        return new XElement("VetaO",
            new XAttribute("kc_zd7", FormatKc(summary.TaxBase)),
            new XAttribute("kc_uhrn", FormatKc(summary.TaxBase)),
            new XAttribute("kc_zakldan23", FormatKc(summary.TaxBase)),
            new XAttribute("kc_zakldan", FormatKc(summary.TaxBase))
        );
    }

    // VetaS - 3. a 4. oddíl (zaokrouhlený základ a daň § 16)
    private static XElement BuildVetaS(TaxCalculationSummary summary)
    {
        return new XElement("VetaS",
            new XAttribute("kc_zdsniz", FormatKc(summary.TaxBase)),
            new XAttribute("kc_zdzaokr", FormatKc(summary.RoundedTaxBase)),
            new XAttribute("da_dan16", FormatKc(summary.TaxBeforeCredit))
        );
    }

    // VetaB - přílohy (Příloha č. 1 pro § 7)
    private static XElement BuildVetaB()
    {
        return new XElement("VetaB",
            new XAttribute("priloha1", AttachmentCount),
            new XAttribute("priloh_celk", AttachmentCount)
        );
    }

    // VetaT - Příloha č. 1 (příjmy a paušální výdaje § 7)
    private static XElement BuildVetaT(TaxCalculationSummary summary, string cNace)
    {
        var vetaT = new XElement("VetaT",
            new XAttribute("vyd7proc", FlagYes),
            new XAttribute("kc_prij7", FormatKc(summary.TotalIncome)),
            new XAttribute("kc_vyd7", FormatKc(summary.Expenses)),
            new XAttribute("kc_hosp_rozd", FormatKc(summary.TaxBase)),
            new XAttribute("kc_zd7p", FormatKc(summary.TaxBase)),
            new XAttribute("pr_prij7", FormatKc(summary.TotalIncome)),
            new XAttribute("pr_sazba", summary.ExpenseRatePercent.ToString(CultureInfo.InvariantCulture)),
            new XAttribute("pr_vyd7", FormatKc(summary.Expenses)),
            new XAttribute("celk_pr_prij7", FormatKc(summary.TotalIncome)),
            new XAttribute("celk_pr_vyd7", FormatKc(summary.Expenses))
        );

        if (!string.IsNullOrWhiteSpace(cNace))
        {
            vetaT.Add(new XAttribute("c_nace", cNace));
        }

        return vetaT;
    }

    // zápis XML dokumentu do UTF-8 bez BOMu
    private static byte[] SerializeToUtf8(XDocument doc)
    {
        using var ms = new MemoryStream();
        var writerSettings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            Indent = true,
            OmitXmlDeclaration = false
        };

        using (var writer = XmlWriter.Create(ms, writerSettings))
        {
            doc.Save(writer);
        }

        return ms.ToArray();
    }

    private Supplier? ResolveSupplier(int? supplierId)
    {
        if (supplierId.HasValue)
        {
            return supplierRepository.Get(supplierId.Value);
        }

        return supplierRepository.Items.FirstOrDefault();
    }

    private static int NormalizeExpenseRate(int rate) => rate is 30 or 40 or 60 or 80 ? rate : DefaultFlatExpenseRate;

    private static string FormatKc(decimal amount) =>
        Math.Round(amount, 0, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);

    // rozdělí celé jméno na křestní jméno a příjmení
    private static (string FirstName, string LastName) SplitName(string? fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName))
            return (string.Empty, string.Empty);

        string[] parts = fullName.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 1)
            return (string.Empty, parts[0]);

        string lastName = parts[^1];
        string firstName = string.Join(' ', parts[..^1]);
        return (firstName, lastName);
    }

    // rozdělí číslo domu typu "1234/5" na popisné a orientační
    private static (string HouseNumber, string? OrientationNumber) SplitHouseNumber(string? number)
    {
        if (string.IsNullOrWhiteSpace(number))
            return (string.Empty, null);

        string[] parts = number.Trim().Split('/', 2, StringSplitOptions.TrimEntries);
        return parts.Length == 2 ? (parts[0], parts[1]) : (parts[0], null);
    }

    // nechá jen číslice (pro RČ, kódy FÚ apod.)
    private static string CleanDigits(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        return new string(value.Where(char.IsDigit).ToArray());
    }
}
