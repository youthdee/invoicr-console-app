using System.Text;

namespace Invoicr.Managers;

// Statická třída pro přímou práci s CSV soubory.
// Udělal jsem ji statickou, protože nepotřebuje stav a můžu její metody volat rovnou na třídě.
public static class CsvManager
{
    // CSV separátor, typicky středník (kvůli českému Excelu a desetinným čárkám)
    private const char Separator = ';';

    // Helper metoda pro escapování hodnot v jednotlivých sloupcích.
    public static string Escape(string? text)
    {
        if (text == null)
        {
            text = string.Empty;
        }

        // podmínky, kdy potřebuju text obalit uvozovkami
        bool containsSeparator = text.Contains(Separator);
        bool containsQuote = text.Contains('"');
        bool containsNewline = text.Contains('\n') || text.Contains('\r');

        if (containsSeparator || containsQuote || containsNewline)
        {
            string escapedContent = text.Replace("\"", "\"\"");
            return $"\"{escapedContent}\"";
        }

        return text;
    }

    // Rozparsuje celý řádek CSV do pole stringů s ohledem na text v uvozovkách a zdvojené uvozovky.
    public static string[] ParseLine(string line)
    {
        var fields = new List<string>();
        var currentField = new StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];

            if (inQuotes)
            {
                if (c == '"')
                {
                    // zdvojená uvozovka uvnitř uvozovek znamená znak "
                    if (i + 1 < line.Length && line[i + 1] == '"')
                    {
                        currentField.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    currentField.Append(c);
                }
            }
            else
            {
                if (c == '"')
                {
                    inQuotes = true;
                }
                else if (c == Separator)
                {
                    fields.Add(currentField.ToString());
                    currentField.Clear();
                }
                else
                {
                    currentField.Append(c);
                }
            }
        }

        // přidáme i poslední pole za posledním středníkem
        fields.Add(currentField.ToString());

        return fields.ToArray();
    }

    // Složí jeden řádek připravený pro zápis do CSV souboru.
    public static string Row(params string[] cols) =>
        string.Join(Separator, cols.Select(Escape));
}
