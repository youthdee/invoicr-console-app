using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Invoicr.Objects;
using Invoicr.Repositories;
using Invoicr.Web.Models;
using Microsoft.Extensions.Options;

namespace Invoicr.Web.Services;

// Třída, která vezme dodavatele a faktury z CSV repozitářů a složí z nich EPO XML (DPFDP7) podle oficiálního schématu dpfdp7_epo2.xsd.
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

        // paušální výdaje podle § 7 ZDP (povolené sazby jsou 30, 40, 60 nebo 80 %, výchozí 60 %)
        int expenseRate = NormalizeExpenseRate(opts.ExpenseRatePercent);
        decimal expenses = Math.Round(totalIncome * (expenseRate / 100m), 0, MidpointRounding.AwayFromZero);

        // u 60% paušálu je zákonný strop výdajů 1 200 000 Kč, tak to pro jistotu hlídám
        if (expenseRate == 60 && expenses > 1_200_000m)
        {
            expenses = 1_200_000m;
        }

        // dílčí základ daně (§ 7) nesmí jít pod nulu; pro výpočet daně se pak zaokrouhluje na celá sta dolů (ř. 56)
        decimal taxBase = Math.Max(0m, totalIncome - expenses);
        decimal roundedTaxBase = Math.Floor(taxBase / 100m) * 100m;

        // 15% daň ze zaokrouhleného základu (ř. 57/60) a odečtení základní slevy na poplatníka 30 840 Kč (ř. 64)
        decimal taxBeforeCredit = Math.Ceiling(roundedTaxBase * (opts.TaxRatePercent / 100m));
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

    // Vygeneruje výsledný EPO XML soubor (<Pisemnost><DPFDP7>...</DPFDP7></Pisemnost>) přesně podle dpfdp7_epo2.xsd.
    public byte[] ExportXml(int? supplierId = null, TaxExportOptions? customOptions = null)
    {
        TaxExportOptions opts = customOptions ?? defaultOptions;
        Supplier? supplier = ResolveSupplier(supplierId);
        TaxCalculationSummary summary = CalculateSummary(supplierId, opts);

        // v CSV máme celé jméno v jednom sloupci (Name) a číslo popisné v Number, ale EPO to chce rozdělené
        var (firstName, lastName) = SplitName(supplier?.Name);
        var (houseNumber, orientationNumber) = SplitHouseNumber(supplier?.Address?.Number);

        // pokud uživatel v UI něco nechal prázdné, spadneme zpět na rozumné defaulty z appsettings.json
        string cUfo = CleanDigits(string.IsNullOrWhiteSpace(opts.CUfo) ? defaultOptions.CUfo : opts.CUfo);
        string cPracUfo = CleanDigits(string.IsNullOrWhiteSpace(opts.CPracUfo) ? defaultOptions.CPracUfo : opts.CPracUfo);
        string rodneCislo = CleanDigits(string.IsNullOrWhiteSpace(opts.RodneCislo) ? defaultOptions.RodneCislo : opts.RodneCislo);
        string cNace = CleanDigits(string.IsNullOrWhiteSpace(opts.CNace) ? defaultOptions.CNace : opts.CNace);
        int year = opts.TaxYear is >= 2024 and <= 2030 ? opts.TaxYear : defaultOptions.TaxYear;

        // VetaD - hlavička přiznání + souhrnné řádky daně a slev (ř. 58, 60, 64, 70, 71, 74, 75, 77, 91)
        var vetaD = new XElement("VetaD",
            new XAttribute("dokument", "DP7"),
            new XAttribute("k_uladis", "DPF"),
            new XAttribute("dap_typ", "B"), // B = řádné přiznání
            new XAttribute("rok", year.ToString(CultureInfo.InvariantCulture)),
            new XAttribute("zdobd_od", $"01.01.{year}"),
            new XAttribute("zdobd_do", $"31.12.{year}"),
            new XAttribute("c_ufo_cil", cUfo),
            new XAttribute("pln_moc", "N"), // bez daňového poradce
            new XAttribute("audit", "N"),   // bez povinného auditu
            new XAttribute("da_slezap", FormatKc(summary.TaxBeforeCredit)),       // ř. 58
            new XAttribute("da_celod13", FormatKc(summary.TaxBeforeCredit)),      // ř. 60
            new XAttribute("kc_op15_1a", FormatKc(summary.TaxpayerCredit)),       // ř. 64 - základní sleva na poplatníka 30 840 Kč
            new XAttribute("uhrn_slevy35ba", FormatKc(summary.TaxpayerCredit)),   // ř. 70 - úhrn slev
            new XAttribute("da_slevy35ba", FormatKc(summary.FinalTax)),           // ř. 71 - daň po slevách
            new XAttribute("da_slevy35c", FormatKc(summary.FinalTax)),            // ř. 74
            new XAttribute("kc_dan_celk", FormatKc(summary.FinalTax)),            // ř. 75 - daň celkem
            new XAttribute("kc_dan_po_db", FormatKc(summary.FinalTax)),           // ř. 77 - daň po bonusu
            new XAttribute("kc_zbyvpred", FormatKc(summary.FinalTax))             // ř. 91 - zbývá doplatit
        );

        // VetaP - identifikační údaje poplatníka ze SupplierRepository (pozor: c_ufo patří do VetaD, sem jde jen c_pracufo)
        var vetaP = new XElement("VetaP",
            new XAttribute("c_pracufo", cPracUfo),
            new XAttribute("rod_c", rodneCislo),
            new XAttribute("prijmeni", lastName),
            new XAttribute("jmeno", firstName),
            new XAttribute("ulice", supplier?.Address?.Street ?? string.Empty),
            new XAttribute("c_pop", CleanDigits(houseNumber)),
            new XAttribute("naz_obce", supplier?.Address?.City ?? string.Empty),
            new XAttribute("psc", supplier?.Address?.PSC > 0 ? supplier.Address.PSC.ToString(CultureInfo.InvariantCulture) : string.Empty),
            new XAttribute("k_stat", "CZ"),
            new XAttribute("stat", "ČESKÁ REPUBLIKA")
        );

        if (!string.IsNullOrWhiteSpace(orientationNumber))
        {
            vetaP.Add(new XAttribute("c_orient", orientationNumber));
        }

        // u fyzické osoby musí mít DIČ 9 až 10 číslic (typicky rodné číslo); krátké testovací DIČ ze CSV raději přeskočím, aby nepadla kontrola v EPO
        if (supplier?.DIC is not null)
        {
            string dicStr = supplier.DIC.Value.ToString(CultureInfo.InvariantCulture);
            if (dicStr.Length is >= 9 and <= 10)
            {
                vetaP.Add(new XAttribute("dic", dicStr));
            }
        }

        if (!string.IsNullOrWhiteSpace(supplier?.Email))
        {
            vetaP.Add(new XAttribute("email", supplier.Email));
        }

        // VetaO - 2. oddíl přiznání (dílčí základ daně podle § 7 a celkový základ daně: ř. 37, 41, 42, 45)
        var vetaO = new XElement("VetaO",
            new XAttribute("kc_zd7", FormatKc(summary.TaxBase)),       // ř. 37
            new XAttribute("kc_uhrn", FormatKc(summary.TaxBase)),      // ř. 41
            new XAttribute("kc_zakldan23", FormatKc(summary.TaxBase)), // ř. 42
            new XAttribute("kc_zakldan", FormatKc(summary.TaxBase))    // ř. 45
        );

        // VetaS - 3. a 4. oddíl (snížený a zaokrouhlený základ daně a daň podle § 16: ř. 55, 56, 57)
        var vetaS = new XElement("VetaS",
            new XAttribute("kc_zdsniz", FormatKc(summary.TaxBase)),         // ř. 55
            new XAttribute("kc_zdzaokr", FormatKc(summary.RoundedTaxBase)), // ř. 56
            new XAttribute("da_dan16", FormatKc(summary.TaxBeforeCredit))   // ř. 57
        );

        // VetaB - seznam příloh (pokud je vyplněn § 7, EPO vyžaduje priloha1="1")
        var vetaB = new XElement("VetaB",
            new XAttribute("priloha1", "1"),
            new XAttribute("priloh_celk", "1")
        );

        // VetaT - Příloha č. 1 (příjmy a paušální výdaje podle § 7: ř. 101, 102, 104, 113 + tabulka B)
        var vetaT = new XElement("VetaT",
            new XAttribute("vyd7proc", "A"), // A = uplatňuji výdaje procentem z příjmů (paušál)
            new XAttribute("kc_prij7", FormatKc(summary.TotalIncome)),      // ř. 101
            new XAttribute("kc_vyd7", FormatKc(summary.Expenses)),          // ř. 102
            new XAttribute("kc_hosp_rozd", FormatKc(summary.TaxBase)),      // ř. 104
            new XAttribute("kc_zd7p", FormatKc(summary.TaxBase)),           // ř. 113
            new XAttribute("pr_prij7", FormatKc(summary.TotalIncome)),      // tabulka B - příjmy
            new XAttribute("pr_sazba", summary.ExpenseRatePercent.ToString(CultureInfo.InvariantCulture)),
            new XAttribute("pr_vyd7", FormatKc(summary.Expenses)),          // tabulka B - výdaje
            new XAttribute("celk_pr_prij7", FormatKc(summary.TotalIncome)),
            new XAttribute("celk_pr_vyd7", FormatKc(summary.Expenses))
        );

        if (!string.IsNullOrWhiteSpace(cNace))
        {
            vetaT.Add(new XAttribute("c_nace", cNace));
        }

        // Pořadí vět uvnitř <DPFDP7> je pevně dané XSD schématem (VetaD -> VetaP -> VetaO -> VetaS -> VetaB -> VetaT)
        var doc = new XDocument(
            new XDeclaration("1.0", "UTF-8", null),
            new XElement("Pisemnost",
                new XAttribute("nazevSW", "Invoicr"),
                new XAttribute("verzeSW", "1.0"),
                new XElement("DPFDP7",
                    new XAttribute("verzePis", "01.01"),
                    vetaD,
                    vetaP,
                    vetaO,
                    vetaS,
                    vetaB,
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

    // EPO dovoluje pro paušál jen zákonné sazby 30, 40, 60 nebo 80 %
    private static int NormalizeExpenseRate(int rate) => rate is 30 or 40 or 60 or 80 ? rate : 60;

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

    // Ponechá jen čisté číslice (pro rodné číslo, kódy FÚ, c_pop, c_nace).
    private static string CleanDigits(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        return new string(value.Where(char.IsDigit).ToArray());
    }
}
