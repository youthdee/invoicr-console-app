using Invoicr.Repositories;

namespace Invoicr.Objects;

public class Invoice : IObjectWithId<int>
{
    private const int MinValidYear = 2000;
    private const int MaxValidYear = 2100;
    private const decimal MaxHoursWorked = 10_000m;
    private const decimal MaxHourRate = 1_000_000m;

    // Primární identifikátor faktury
    public int Id { get; set; }

    // Číslo faktury (např. FAK0001)
    public string Number { get; set; } = string.Empty;

    // Vazba na dodavatele
    public int SupplierId { get; set; }
    public Supplier Supplier { get; set; } = null!;

    // Vazba na odběratele
    public int ClientId { get; set; }
    public Client Client { get; set; } = null!;

    // Datum vystavení a splatnosti
    public DateTime IssueDate { get; set; }
    public DateTime DueDate { get; set; }

    // Počet odpracovaných hodin
    public decimal HoursWorked { get; set; }

    private decimal? _hourRate;

    // Hodinová sazba v Kč (pokud není nastavena, přebere se od dodavatele)
    public decimal HourRate
    {
        get => _hourRate ?? Supplier?.HourRate ?? 0;
        set => _hourRate = value;
    }

    // Nepovinná poznámka
    public string? Note { get; set; }

    // Celková částka faktury v Kč
    public decimal Total => HoursWorked * HourRate;

    // Kontrola všech údajů faktury – každá chyba popisuje konkrétní pole
    public List<string> Validate()
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(Number))
            errors.Add("Zadejte číslo faktury.");

        if (IssueDate.Year < MinValidYear || IssueDate.Year > MaxValidYear)
            errors.Add($"Datum vystavení musí být v rozmezí let {MinValidYear} až {MaxValidYear}.");

        if (DueDate.Year < MinValidYear || DueDate.Year > MaxValidYear)
            errors.Add($"Datum splatnosti musí být v rozmezí let {MinValidYear} až {MaxValidYear}.");
        else if (DueDate.Date < IssueDate.Date)
            errors.Add("Datum splatnosti nesmí být dřívější než datum vystavení.");

        if (HoursWorked <= 0)
            errors.Add("Počet odpracovaných hodin musí být větší než 0.");
        else if (HoursWorked > MaxHoursWorked)
            errors.Add($"Počet odpracovaných hodin nesmí přesáhnout {MaxHoursWorked:N0}.");

        if (HourRate <= 0)
            errors.Add("Hodinová sazba musí být větší než 0 Kč.");
        else if (HourRate > MaxHourRate)
            errors.Add($"Hodinová sazba nesmí přesáhnout {MaxHourRate:N0} Kč/h.");

        return errors;
    }
}
