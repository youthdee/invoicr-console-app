using Invoicr.Repositories;
using Invoicr.Web.Components;
using Invoicr.Web.Models;
using Invoicr.Web.Services;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

// zapnutí Blazor Web App v režimu Interactive Server
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// nabindování sekcí z appsettings.json do typovaných objektů
builder.Services.Configure<InvoicrWebSettings>(builder.Configuration.GetSection("Invoicr"));
builder.Services.Configure<TaxExportOptions>(builder.Configuration.GetSection("TaxExport"));

// Vyřešení cesty k data/csv - schválně vůči ContentRootPath, aby to fungovalo jak z rootu repa,
// tak když člověk spustí dotnet run přímo uvnitř složky Invoicr.Web nebo z Rideru.
string configuredCsvFolder = builder.Configuration["Invoicr:CsvFolder"] ?? "../data/csv";
string csvFolder = ResolveCsvFolder(builder.Environment.ContentRootPath, configuredCsvFolder);

// Repozitáře registruji jako Scoped (ne Singleton), aby každý Blazor obvod i HTTP request na XML export
// vždy načetl aktuální data z CSV souborů a nebylo to zaseklé v paměti.
builder.Services.AddScoped(_ => new SupplierRepository(csvFolder));
builder.Services.AddScoped(_ => new ClientRepository(csvFolder));
builder.Services.AddScoped(sp => new InvoiceRepository(
    csvFolder,
    sp.GetRequiredService<SupplierRepository>(),
    sp.GetRequiredService<ClientRepository>()));

// služba pro generování EPO XML pro finanční úřad
builder.Services.AddScoped<EpoXmlExporter>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

app.UseStaticFiles();
app.UseAntiforgery();

// Minimal API endpoint pro stažení hotového EPO XML jedním kliknutím.
// Volitelné query parametry dovolí přepsat výchozí hodnoty z appsettings.json podle toho, co uživatel zadal v UI.
app.MapGet("/api/export/tax-xml", (
    EpoXmlExporter exporter,
    IOptions<TaxExportOptions> defaultOptions,
    int? supplierId,
    int? year,
    string? cUfo,
    string? cPracUfo,
    string? rodneCislo,
    int? expenseRate,
    string? cNace) =>
{
    TaxExportOptions options = defaultOptions.Value.Clone();

    if (year.HasValue) options.TaxYear = year.Value;
    if (!string.IsNullOrWhiteSpace(cUfo)) options.CUfo = cUfo;
    if (!string.IsNullOrWhiteSpace(cPracUfo)) options.CPracUfo = cPracUfo;
    if (!string.IsNullOrWhiteSpace(rodneCislo)) options.RodneCislo = rodneCislo;
    if (expenseRate.HasValue) options.ExpenseRatePercent = expenseRate.Value;
    if (!string.IsNullOrWhiteSpace(cNace)) options.CNace = cNace;

    byte[] xmlBytes = exporter.ExportXml(supplierId, options);
    return Results.File(xmlBytes, "application/xml", "DPFDP7_export.xml");
});

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

// Pomocná metoda pro spolehlivé nalezení složky data/csv bez ohledu na pracovní adresář.
static string ResolveCsvFolder(string contentRootPath, string configuredFolder)
{
    // pokud je v appsettings absolutní cesta, není co řešit
    if (Path.IsPathRooted(configuredFolder))
        return configuredFolder;

    // jinak cestu vyhodnotíme relativně vůči projektu Invoicr.Web (../data/csv -> root/data/csv)
    string fromContentRoot = Path.GetFullPath(Path.Combine(contentRootPath, configuredFolder));
    if (Directory.Exists(fromContentRoot))
        return fromContentRoot;

    // záloha pro případ, že by aplikace běžela z jiného místa, ale data/csv bylo v aktuálním adresáři
    string fromCwd = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "data", "csv"));
    if (Directory.Exists(fromCwd))
        return fromCwd;

    // když složka ještě neexistuje vůbec, vrátíme výchozí cestu a Repository si ji samo vytvoří
    return fromContentRoot;
}
