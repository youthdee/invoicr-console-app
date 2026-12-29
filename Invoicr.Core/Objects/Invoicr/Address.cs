namespace Invoicr.Objects;

public class Address
{
    // Ulice
    public string Street { get; set; } = string.Empty;

    // Poštovní směrovací číslo
    public int PSC { get; set; }

    // Město / obec
    public string City { get; set; } = string.Empty;

    // Číslo popisné (případně popisné/orientační, proto string)
    public string Number { get; set; } = string.Empty;

    // Formátovaná adresa pro zobrazení v tabulkách
    public override string ToString() => $"{PSC} {City}, {Street} {Number}";
}
