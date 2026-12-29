namespace Invoicr.Objects;

// Dodavatel rozšiřuje LegalPerson o bankovní účet a výchozí hodinovou sazbu
public class Supplier : LegalPerson
{
    private const long MaxAccountNumber = 9_999_999_999;
    private const decimal MaxHourRate = 1_000_000m;
    private const int MaxBankNumber = 9999;
    private const int MaxBankPrefix = 999_999;

    // Bankovní účet dodavatele (nepovinný)
    public BankAccount? BankAccount { get; set; }

    // Internal vlastnosti pro uložení bankovního účtu do suppliers.csv
    internal long? AccountNumber
    {
        get => BankAccount?.AccountNumber;
        set
        {
            if (value == null) return;
            BankAccount ??= new BankAccount();
            BankAccount.AccountNumber = value.Value;
        }
    }

    internal int? BankNumber
    {
        get => BankAccount?.BankNumber;
        set
        {
            if (value == null) return;
            BankAccount ??= new BankAccount();
            BankAccount.BankNumber = value.Value;
        }
    }

    internal int? BankPrefix
    {
        get => BankAccount?.Prefix;
        set
        {
            if (value == null) return;
            BankAccount ??= new BankAccount();
            BankAccount.Prefix = value;
        }
    }

    // Výchozí hodinová sazba v Kč
    public decimal? HourRate { get; set; }

    public override List<string> Validate()
    {
        List<string> errors = base.Validate();

        if (HourRate is <= 0 or > MaxHourRate)
            errors.Add("Výchozí hodinová sazba musí být kladná částka (nejvýše 1 000 000 Kč/h).");

        if (BankAccount != null)
        {
            if (BankAccount.AccountNumber <= 0 || BankAccount.AccountNumber > MaxAccountNumber)
                errors.Add("Číslo bankovního účtu musí být kladné a mít nejvýše 10 číslic.");

            if (BankAccount.BankNumber <= 0 || BankAccount.BankNumber > MaxBankNumber)
                errors.Add("Kód banky musí být kladné číslo o délce nejvýše 4 číslic (např. 0800 nebo 2010).");

            if (BankAccount.Prefix is <= 0 or > MaxBankPrefix)
                errors.Add("Předčíslí bankovního účtu musí být kladné číslo o délce nejvýše 6 číslic (pokud účet předčíslí nemá, nechte pole prázdné).");
        }

        return errors;
    }
}
