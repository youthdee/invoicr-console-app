using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Invoicr.Objects;
using Invoicr.Repositories;
using Invoicr.Web.Models;
using Microsoft.Extensions.Options;

namespace Invoicr.Web.Services;

// Třída, která vezme dodavatele a faktury z CSV repozitářů a složí z nich EPO XML (DPFDP7) pro finančák.
// Používám čistý System.Xml.Linq (XDocument), protože na tuhle strukturu je to přehlednější a bez zbytečných závislostí.
public class EpoXmlExporter
{
    // repozitáře a výchozí konfigurace předané přes DI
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

    // Spočítá příjmy ze všech faktur, paušální výdaje (§ 7), základ daně a výslednou daň po slevě na poplatníka.
    public TaxCalculationSummary CalculateSummary(int? supplierId = null, TaxExportOptions? customOptions = null)
    {
        TaxExportOptions opts = customOptions ?? defaultOptions;
        Supplier? supplier = ResolveSupplier(supplierId);

        // sečteme všechny faktury z invoices.csv (hodiny * hodinová sazba) a zaokrouhlíme na celé koruny
        decimal rawIncome = invoiceRepository.Items.Sum(i => i.HoursWorked * i.HourRate);
        decimal totalIncome = Math.Round(rawIncome, 0, MidpointRounding.AwayFromZero);

        // paušální výdaje podle § 7 ZDP (výchozí 60 % pro volnou živnost)
        int expenseRate = Math.Clamp(opts.ExpenseRatePercent, 0, 80);
        decimal expenses = Math.Round(totalIncome * (expenseRate / 100m), 0, MidpointRounding.AwayFromZero);

        // u 60% paušálu je zákonný strop výdajů 1 200 000 Kč, tak to pro jistotu hlídám
        if (expenseRate == 60 && expenses > 1_200_000m)
        {
            expenses = 1_200_000m;
        }

        // dílčí základ daně (§ 7) nesmí jít pod nulu; pro výpočet daně se pak zaokrouhluje na celá sta dolů
        decimal taxBase = Math.Max(0m, totalIncome - expenses);
        decimal roundedTaxBase = Math.Floor(taxBase / 100m) * 100m;

        // 15% daň ze zaokrouhleného základu a odečtení základní slevy na poplatníka (30 840 Kč)
        decimal taxBeforeCredit = Math.Round(roundedTaxBase * (opts.TaxRatePercent / 100m), 0, MidpointRounding.AwayFromZero);
        decimal appliedCredit = Math.Max(0m, opts.TaxpayerCredit);
        decimal finalTax = Math.Max(0m, taxBeforeCredit - appliedCredit);

        return new TaxCalculationSummary
        {
            SupplierName = supplier?.Name ?? "Nenastaveno",
            InvoiceCount = invoiceRepository.Items.Count,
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

    // Vygeneruje výsledný EPO XML soubor (<Pisemnost><DPFDP7>...</DPFDP7></Pisemnost>) jako UTF-8 pole bajtů pro stažení.
    public byte[] ExportXml(int? supplierId = null, TaxExportOptions? customOptions = null)
    {
        TaxExportOptions opts = customOptions ?? defaultOptions;
        Supplier? supplier = ResolveSupplier(supplierId);
        TaxCalculationSummary summary = CalculateSummary(supplierId, opts);

        // v CSV máme celé jméno v jednom sloupci (Name) a číslo popisné v Number, ale EPO to chce rozdělené
        var (firstName, lastName) = SplitName(supplier?.Name);
        var (houseNumber, orientationNumber) = SplitHouseNumber(supplier?.Address?.Number);

        // pokud uživatel v UI něco nechal prázdné, spadneme zpět na rozumné defaulty z appsettings.json
        string cUfo = string.IsNullOrWhiteSpace(opts.CUfo) ? defaultOptions.CUfo : opts.CUfo.Trim();
        string cPracUfo = string.IsNullOrWhiteSpace(opts.CPracUfo) ? defaultOptions.CPracUfo : opts.CPracUfo.Trim();
        string rodneCislo = CleanRodneCislo(string.IsNullOrWhiteSpace(opts.RodneCislo) ? defaultOptions.RodneCislo : opts.RodneCislo);
        int year = opts.TaxYear is >= 2020 and <= 2100 ? opts.TaxYear : DateTime.Today.Year;
        string today = DateTime.Today.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

        // VetaD - hlavička přiznání a hlavní vypočítané řádky (základ daně, daň, slevy, doplatek)
        var vetaD = new XElement("VetaD",
            new XAttribute("dokument", "DP7"),
            new XAttribute("k_uladis", "DPF"),
            new XAttribute("dap_typ", "B"), // B = řádné přiznání
            new XAttribute("rok", year.ToString(CultureInfo.InvariantCulture)),
            new XAttribute("zdobd_od", $"01.01.{year}"),
            new XAttribute("zdobd_do", $"31.12.{year}"),
            new XAttribute("c_ufo_cil", cUfo),
            new XAttribute("kc_zd7", FormatKc(summary.TaxBase)),
            new XAttribute("kc_zakldan23", FormatKc(summary.TaxBase)),
            new XAttribute("kc_zakldan", FormatKc(summary.TaxBase)),
            new XAttribute("kc_zdzaokr", FormatKc(summary.RoundedTaxBase)),
            new XAttribute("da_sazba", FormatKc(summary.TaxBeforeCredit)),
            new XAttribute("da_celk", FormatKc(summary.TaxBeforeCredit)),
            new XAttribute("da_slev35ba", FormatKc(summary.TaxpayerCredit)),
            new XAttribute("uhrn_slev35ba", FormatKc(summary.TaxpayerCredit)),
            new XAttribute("da_slevy", FormatKc(summary.FinalTax)),
            new XAttribute("zbyva_doplatit", FormatKc(summary.FinalTax)),
            new XAttribute("d_poddp", today)
        );

        // VetaP - údaje poplatníka vytažené ze SupplierRepository + kódy FÚ a RČ
        var vetaP = new XElement("VetaP",
            new XAttribute("c_ufo", cUfo),
            new XAttribute("c_pracufo", cPracUfo),
            new XAttribute("rod_c", rodneCislo),
            new XAttribute("prijmeni", lastName),
            new XAttribute("jmeno", firstName),
            new XAttribute("ulice", supplier?.Address?.Street ?? string.Empty),
            new XAttribute("c_pop", houseNumber),
            new XAttribute("naz_obce", supplier?.Address?.City ?? string.Empty),
            new XAttribute("psc", supplier?.Address?.PSC > 0 ? supplier.Address.PSC.ToString(CultureInfo.InvariantCulture) : string.Empty),
            new XAttribute("stat", "ČESKÁ REPUBLIKA")
        );

        // volitelné atributy přidám jen když je máme vyplněné, ať tam zbytečně nejsou prázdné tagy
        if (!string.IsNullOrWhiteSpace(orientationNumber))
        {
            vetaP.Add(new XAttribute("c_orient", orientationNumber));
        }

        if (supplier?.DIC is not null)
        {
            vetaP.Add(new XAttribute("dic", supplier.DIC.Value.ToString(CultureInfo.InvariantCulture)));
        }

        if (!string.IsNullOrWhiteSpace(supplier?.Email))
        {
            vetaP.Add(new XAttribute("email", supplier.Email));
        }

        // VetaT - Příloha č. 1 (příjmy a paušální výdaje ze samostatné činnosti podle § 7)
        var vetaT = new XElement("VetaT",
            new XAttribute("prijmy_7", FormatKc(summary.TotalIncome)),
            new XAttribute("vydaje_7", FormatKc(summary.Expenses)),
            new XAttribute("rozdil_7", FormatKc(summary.TaxBase)),
            new XAttribute("vyd_pausal", "A"),
            new XAttribute("sazba_pausal", summary.ExpenseRatePercent.ToString(CultureInfo.InvariantCulture)),
            new XAttribute("druh_cinnosti", string.IsNullOrWhiteSpace(opts.ActivityDescription) ? defaultOptions.ActivityDescription : opts.ActivityDescription.Trim()),
            new XAttribute("kc_prij7", FormatKc(summary.TotalIncome)),
            new XAttribute("kc_vyd7", FormatKc(summary.Expenses)),
            new XAttribute("kc_zd7", FormatKc(summary.TaxBase))
        );

        // složení celého XML dokumentu podle EPO struktury
        var doc = new XDocument(
            new XDeclaration("1.0", "UTF-8", null),
            new XElement("Pisemnost",
                new XAttribute("nazevSW", "Invoicr"),
                new XAttribute("verzeSW", "1.0"),
                new XElement("DPFDP7",
                    new XAttribute("verzePis", "01.01"),
                    vetaD,
                    vetaP,
                    vetaT
                )
            )
        );

        // uložím do MemoryStreamu jako čisté UTF-8 bez BOMu (portál MOJE daně s BOMem občas zlobí)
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

    // Vrátí zvoleného dodavatele, případně prvního v CSV, když žádný nebyl vybrán.
    private Supplier? ResolveSupplier(int? supplierId)
    {
        if (supplierId.HasValue)
        {
            Supplier? found = supplierRepository.Get(supplierId.Value);
            if (found != null) return found;
        }

        return supplierRepository.Items.FirstOrDefault();
    }

    // formát celých korun bez mezer a desetinných míst (InvariantCulture, ať se nehádá lokalizace)
    private static string FormatKc(decimal amount) =>
        Math.Round(amount, 0, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);

    // Rozdělí název typu "Jakub Veselý" na jméno a příjmení. Když je tam jen jedno slovo, hodím ho do příjmení.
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

    // Pokud je číslo popisné zadané i s orientačním (např. "1234/5"), rozsekne ho na obě části.
    private static (string HouseNumber, string? OrientationNumber) SplitHouseNumber(string? number)
    {
        if (string.IsNullOrWhiteSpace(number))
            return (string.Empty, null);

        string[] parts = number.Trim().Split('/', 2, StringSplitOptions.TrimEntries);
        return parts.Length == 2 ? (parts[0], parts[1]) : (parts[0], null);
    }

    // Z rodného čísla vyháže lomítka a mezery, protože EPO v atributu rod_c čeká jen čisté číslice.
    private static string CleanRodneCislo(string? rc)
    {
        if (string.IsNullOrWhiteSpace(rc))
            return string.Empty;

        return new string(rc.Where(char.IsDigit).ToArray());
    }
}
