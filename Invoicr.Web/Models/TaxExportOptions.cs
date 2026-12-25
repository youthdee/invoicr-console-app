namespace Invoicr.Web.Models;

// Nastavení pro webovou část (cesta ke CSV a číslování nových faktur).
// Oddělil jsem to od AppSettings z konzolovky, abych nemusel sahat na původní třídu a nerozbil ji.
public class InvoicrWebSettings
{
    // relativní cesta z Invoicr.Web do sdílené složky s CSV soubory
    public string CsvFolder { get; set; } = "../data/csv";

    // prefix faktur (stejný princip jako v konzolovce, např. FAK)
    public string InvoicePrefix { get; set; } = "FAK";

    // startovní číslo řady faktur
    public int InvoiceStartNumber { get; set; } = 1;

    // krok číslování
    public int InvoiceStep { get; set; } = 1;
}

// Nastavení údajů pro export přiznání DPFDP7 na finančák.
// Výchozí hodnoty se berou z appsettings.json, ale v UI si je uživatel může před stažením upravit.
public class TaxExportOptions
{
    // kód územního finančního orgánu (např. 451 = FÚ pro hl. m. Prahu, 452 = Středočeský kraj)
    public string CUfo { get; set; } = "451";

    // kód konkrétního územního pracoviště FÚ
    public string CPracUfo { get; set; } = "2001";

    // rodné číslo poplatníka - může být zadané i s lomítkem, exportér si ho pak očistí
    public string RodneCislo { get; set; } = "9001011234";

    // zdaňovací období (rok), pro který přiznání generujeme
    public int TaxYear { get; set; } = DateTime.Today.Year;

    // výdajový paušál dle § 7 ZDP v procentech (60 % je standard pro volnou živnost)
    public int ExpenseRatePercent { get; set; } = 60;

    // základní roční sleva na poplatníka dle § 35ba ZDP (30 840 Kč)
    public decimal TaxpayerCredit { get; set; } = 30840m;

    // základní sazba daně z příjmů fyzických osob (15 %)
    public decimal TaxRatePercent { get; set; } = 15m;

    // popis činnosti do Přílohy č. 1 (VetaT)
    public string ActivityDescription { get; set; } = "Živnost volná - služby";

    // Udělám si mělkou kopii, aby úpravy ve formuláři nebo v endpointu nepřepisovaly sdílenou konfiguraci z DI.
    public TaxExportOptions Clone()
    {
        return new TaxExportOptions
        {
            CUfo = CUfo,
            CPracUfo = CPracUfo,
            RodneCislo = RodneCislo,
            TaxYear = TaxYear,
            ExpenseRatePercent = ExpenseRatePercent,
            TaxpayerCredit = TaxpayerCredit,
            TaxRatePercent = TaxRatePercent,
            ActivityDescription = ActivityDescription
        };
    }
}

// Jednoduché DTO pro výsledky výpočtu daně.
// Používám ho jak pro náhled v UI nad tabulkou faktur, tak přímo při generování XML, ať je výpočet na jednom místě.
public class TaxCalculationSummary
{
    public string SupplierName { get; set; } = "Nevybrán";
    public int InvoiceCount { get; set; }
    public decimal TotalIncome { get; set; }
    public int ExpenseRatePercent { get; set; }
    public decimal Expenses { get; set; }
    public decimal TaxBase { get; set; }
    public decimal RoundedTaxBase { get; set; }
    public decimal TaxBeforeCredit { get; set; }
    public decimal TaxpayerCredit { get; set; }
    public decimal FinalTax { get; set; }
}
