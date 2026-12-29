namespace Invoicr.Web.Models;

// Nastavení pro webovou část (cesta k CSV a výchozí hodnoty faktur)
public class InvoicrWebSettings
{
    public string CsvFolder { get; set; } = "../data/csv";
    public string InvoicePrefix { get; set; } = "FAK";
    public int InvoiceStartNumber { get; set; } = 1;
    public int InvoiceStep { get; set; } = 1;
    public int DefaultDueDays { get; set; } = 14;
    public decimal DefaultHoursWorked { get; set; } = 160m;
}

// Výchozí údaje a konstanty pro export přiznání DPFDP7 (načítají se z appsettings.json)
public class TaxExportOptions
{
    // kód finančního úřadu (451 = Praha)
    public string CUfo { get; set; } = "451";

    // kód územního pracoviště FÚ (2001 = Praha 1)
    public string CPracUfo { get; set; } = "2001";

    // rodné číslo poplatníka
    public string RodneCislo { get; set; } = "9001011239";

    // zdaňovací období a povolený rozsah roků pro DPFDP7 v EPO
    public int TaxYear { get; set; } = 2025;
    public int MinTaxYear { get; set; } = 2024;
    public int MaxTaxYear { get; set; } = 2025;

    // výdajový paušál v % (30, 40, 60 nebo 80 %) a maximální základ příjmů pro výpočet stropu (2 000 000 Kč)
    public int ExpenseRatePercent { get; set; } = 60;
    public decimal MaxFlatExpenseIncomeBase { get; set; } = 2_000_000m;

    // zaokrouhlení základu daně dolů na celé stokoruny
    public decimal TaxBaseRoundingUnit { get; set; } = 100m;

    // základní sleva na poplatníka a sazba daně
    public decimal TaxpayerCredit { get; set; } = 30840m;
    public decimal TaxRatePercent { get; set; } = 15m;

    // kód činnosti CZ-NACE (620100 = Programování)
    public string CNace { get; set; } = "620100";

    // metadata formuláře EPO (DPFDP7)
    public string SoftwareName { get; set; } = "Invoicr";
    public string SoftwareVersion { get; set; } = "1.0";
    public string DocumentCode { get; set; } = "DP7";
    public string TaxAgendaCode { get; set; } = "DPF";
    public string ReturnType { get; set; } = "B";
    public string FormVersion { get; set; } = "01.01";
    public string CountryCode { get; set; } = "CZ";
    public string CountryName { get; set; } = "ČESKÁ REPUBLIKA";
    public int MinIndividualDicLength { get; set; } = 9;
    public int MaxIndividualDicLength { get; set; } = 10;

    // kopie nastavení, aby úpravy v UI nepřepisovaly výchozí konfiguraci
    public TaxExportOptions Clone()
    {
        return new TaxExportOptions
        {
            CUfo = CUfo,
            CPracUfo = CPracUfo,
            RodneCislo = RodneCislo,
            TaxYear = TaxYear,
            MinTaxYear = MinTaxYear,
            MaxTaxYear = MaxTaxYear,
            ExpenseRatePercent = ExpenseRatePercent,
            MaxFlatExpenseIncomeBase = MaxFlatExpenseIncomeBase,
            TaxBaseRoundingUnit = TaxBaseRoundingUnit,
            TaxpayerCredit = TaxpayerCredit,
            TaxRatePercent = TaxRatePercent,
            CNace = CNace,
            SoftwareName = SoftwareName,
            SoftwareVersion = SoftwareVersion,
            DocumentCode = DocumentCode,
            TaxAgendaCode = TaxAgendaCode,
            ReturnType = ReturnType,
            FormVersion = FormVersion,
            CountryCode = CountryCode,
            CountryName = CountryName,
            MinIndividualDicLength = MinIndividualDicLength,
            MaxIndividualDicLength = MaxIndividualDicLength
        };
    }
}

// Výsledek výpočtu daně pro zobrazení v UI i pro XML export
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
