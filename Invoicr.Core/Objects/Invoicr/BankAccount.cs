namespace Invoicr.Objects;

public class BankAccount
{
    // číslo účtu bez předčíslí a kódu banky
    public long AccountNumber { get; set; }

    // kód banky (např. 2010 nebo 300 -> při výpisu se doplní nuly přes D4)
    public int BankNumber { get; set; }

    // předčíslí účtu, nepovinné
    public int? Prefix { get; set; }

    // Formátovaný bankovní účet pro zobrazení v přehledu dodavatelů (D4 doplní vedoucí nuly u kódu banky)
    public override string ToString() =>
        $"{(Prefix.HasValue ? $"{Prefix}-" : string.Empty)}{AccountNumber}/{BankNumber:D4}";
}
