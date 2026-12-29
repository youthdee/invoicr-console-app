using System.Text.RegularExpressions;
using Invoicr.Repositories;

namespace Invoicr.Objects;

public class LegalPerson : IObjectWithId<int>
{
    private const int MaxIco = 99_999_999;
    private const long MinDic = 10_000_000;
    private const long MaxDic = 9_999_999_999;
    private const int MinPsc = 10_000;
    private const int MaxPsc = 99_999;

    private static readonly Regex EmailRegex = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.IgnoreCase);

    // Primární identifikátor
    public int Id { get; set; }

    // Název subjektu – firma nebo jméno a příjmení OSVČ
    public string Name { get; set; } = string.Empty;

    // Nepovinný popis
    public string? Description { get; set; }

    // IČO (1 až 8 číslic, při výpisu se doplňuje na 8 míst)
    public int ICO { get; set; }

    // Plátce DPH
    public bool VatPayer { get; set; }

    // Číselná část DIČ (8 až 10 číslic, u FO rodné číslo přesahuje int, proto long)
    public long? DIC { get; set; }

    // Adresa subjektu
    public Address Address { get; set; } = new Address();

    // Internal vlastnosti pro uložení adresy do plochého CSV
    internal string Street
    {
        get => Address.Street;
        set => Address.Street = value;
    }

    internal string City
    {
        get => Address.City;
        set => Address.City = value;
    }

    internal int PSC
    {
        get => Address.PSC;
        set => Address.PSC = value;
    }

    internal string Number
    {
        get => Address.Number;
        set => Address.Number = value;
    }

    public string Email { get; set; } = string.Empty;

    // Vrátí seznam konkrétních chyb ve vyplněných údajích (prázdný seznam = v pořádku)
    public virtual List<string> Validate()
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(Name))
            errors.Add("Zadejte název nebo jméno subjektu.");

        if (ICO <= 0 || ICO > MaxIco)
            errors.Add("IČO musí být kladné číslo o délce nejvýše 8 číslic.");

        if (VatPayer && DIC is null)
            errors.Add("U plátce DPH je nutné vyplnit DIČ.");

        if (DIC is not null && (DIC < MinDic || DIC > MaxDic))
            errors.Add("Číselná část DIČ musí mít 8 až 10 číslic (bez předpony CZ).");

        if (string.IsNullOrWhiteSpace(Address.Street))
            errors.Add("Zadejte ulici.");

        if (string.IsNullOrWhiteSpace(Address.Number))
            errors.Add("Zadejte číslo popisné.");

        if (string.IsNullOrWhiteSpace(Address.City))
            errors.Add("Zadejte město nebo obec.");

        if (Address.PSC < MinPsc || Address.PSC > MaxPsc)
            errors.Add("PSČ musí být pětimístné číslo (např. 16500).");

        if (string.IsNullOrWhiteSpace(Email))
            errors.Add("Zadejte e-mailovou adresu.");
        else if (!EmailRegex.IsMatch(Email))
            errors.Add("E-mailová adresa nemá platný tvar (např. jmeno@domena.cz).");

        return errors;
    }
}
