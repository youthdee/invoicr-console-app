using System.Globalization;
using System.Reflection;
using System.Text;
using Invoicr.Managers;

namespace Invoicr.Repositories;

// Interface garantující property Id pro generický repozitář
public interface IObjectWithId<TId> where TId : notnull
{
    public TId Id { get; set; }
}

// Generický repozitář pro CRUD operace nad CSV soubory
public abstract class Repository<TItem> where TItem : class, IObjectWithId<int>, new()
{
    private const string DateFormat = "dd.MM.yyyy";

    // Cesta k CSV souboru dané entity
    protected string FullPath { get; }

    // Záznamy načtené v paměti
    public List<TItem> Items { get; set; } = new();

    public Repository(string path, bool preload = true)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Cesta k CSV souboru nesmí být prázdná.", nameof(path));

        if (!File.Exists(path))
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
            File.Create(path).Close();
        }

        FullPath = path;
        if (preload)
            Load();
    }

    // Načte všechny záznamy z CSV do paměti
    public virtual void Load()
    {
        Items = ReadItems();
    }

    // Přečte CSV soubor, sloupce se mapují podle názvů v hlavičce (nezáleží na jejich pořadí)
    protected List<TItem> ReadItems()
    {
        var items = new List<TItem>();
        if (!File.Exists(FullPath)) return items;

        string[] lines = File.ReadAllLines(FullPath, Encoding.UTF8);
        if (lines.Length == 0) return items;

        Dictionary<string, PropertyInfo> propertiesByName = GetSimpleProperties().ToDictionary(p => p.Name);
        PropertyInfo?[] columns = CsvManager.ParseLine(lines[0])
            .Select(name => propertiesByName.GetValueOrDefault(name.Trim().Trim('\uFEFF')))
            .ToArray();

        for (int row = 1; row < lines.Length; row++)
        {
            if (string.IsNullOrWhiteSpace(lines[row])) continue;

            string[] values = CsvManager.ParseLine(lines[row]);
            var item = new TItem();

            for (int i = 0; i < columns.Length && i < values.Length; i++)
            {
                PropertyInfo? prop = columns[i];
                if (prop == null) continue; // sloupec, který třída nezná

                prop.SetValue(item, ConvertCell(values[i], prop, row + 1));
            }

            items.Add(item);
        }

        return items;
    }

    // Přepíše CSV soubor aktuálním seznamem Items
    public void Save()
    {
        var properties = GetSimpleProperties();
        var lines = new List<string>
        {
            // hlavička seřazená podle abecedy
            CsvManager.Row(properties.Select(p => p.Name).ToArray())
        };

        lines.AddRange(Items.Select(item =>
        {
            var values = properties.Select(p => FormatValue(p.GetValue(item))).ToArray();
            return CsvManager.Row(values);
        }));

        File.WriteAllLines(FullPath, lines, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    // Vrátí jednoduché public a internal vlastnosti (vnořené objekty řeší internal wrappery)
    private static PropertyInfo[] GetSimpleProperties()
    {
        var allProperties =
            typeof(TItem).GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

        return allProperties
            .Where(p =>
            {
                var getMethod = p.GetMethod;
                if (getMethod == null || p.SetMethod == null) return false;

                bool isPublicOrInternal = getMethod.IsPublic || getMethod.IsAssembly;
                if (!isPublicOrInternal) return false;

                Type type = Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType;

                return type.IsPrimitive ||
                       type == typeof(string) ||
                       type == typeof(decimal) ||
                       type == typeof(DateTime);
            })
            .OrderBy(x => x.Name)
            .ToArray();
    }

    private static string FormatValue(object? val)
    {
        if (val == null) return "";
        if (val is DateTime dt) return dt.ToString(DateFormat, CultureInfo.InvariantCulture);
        if (val is IFormattable formattable) return formattable.ToString(null, CultureInfo.InvariantCulture);
        return val.ToString() ?? "";
    }

    // Převod buňky na typ vlastnosti, při chybě řekne přesně kde v souboru je problém
    private object? ConvertCell(string value, PropertyInfo prop, int lineNumber)
    {
        try
        {
            return ConvertValue(value, prop.PropertyType);
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or InvalidCastException)
        {
            throw new InvalidDataException(
                $"Soubor {Path.GetFileName(FullPath)}, řádek {lineNumber}: neplatná hodnota '{value}' ve sloupci {prop.Name}.", ex);
        }
    }

    private static object? ConvertValue(string value, Type targetType)
    {
        Type? underlyingType = Nullable.GetUnderlyingType(targetType);
        Type actualType = underlyingType ?? targetType;

        if (string.IsNullOrWhiteSpace(value))
        {
            return underlyingType != null ? null : Activator.CreateInstance(actualType);
        }

        if (actualType == typeof(DateTime))
        {
            return DateTime.ParseExact(value, DateFormat, CultureInfo.InvariantCulture);
        }

        if (actualType == typeof(decimal))
        {
            return decimal.Parse(value, CultureInfo.InvariantCulture);
        }

        return Convert.ChangeType(value, actualType, CultureInfo.InvariantCulture);
    }

    // CRUD operace - případné chyby se vyhazují dál (neskrývají se)

    public TItem Create(TItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (Get(item.Id) != null)
            throw new InvalidOperationException($"Záznam s ID {item.Id} už existuje.");

        Items.Add(item);
        try
        {
            Save();
        }
        catch
        {
            // při chybě zápisu vrátíme stav v paměti zpět
            Items.Remove(item);
            throw;
        }

        return item;
    }

    public TItem Update(int id, TItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        int index = Items.FindIndex(x => x.Id.Equals(id));
        if (index == -1)
            throw new KeyNotFoundException($"Záznam s ID {id} nebyl nalezen.");

        TItem previous = Items[index];
        item.Id = id;
        Items[index] = item;

        try
        {
            Save();
        }
        catch
        {
            Items[index] = previous;
            throw;
        }

        return item;
    }

    public void Delete(int id)
    {
        int index = Items.FindIndex(x => x.Id.Equals(id));
        if (index == -1)
            throw new KeyNotFoundException($"Záznam s ID {id} nebyl nalezen.");

        TItem removed = Items[index];
        Items.RemoveAt(index);

        try
        {
            Save();
        }
        catch
        {
            Items.Insert(index, removed);
            throw;
        }
    }

    public TItem? Get(int id) => Items.SingleOrDefault(x => x.Id.Equals(id));

    public int NextId() => Items.Count > 0 ? Items.Max(x => x.Id) + 1 : 1;
}
