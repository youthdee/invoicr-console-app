using Invoicr.Repositories;
using Invoicr.Web.Components;
using Invoicr.Web.Models;
using Invoicr.Web.Services;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// načtení konfigurace z appsettings.json
builder.Services.Configure<InvoicrWebSettings>(builder.Configuration.GetSection("Invoicr"));
builder.Services.Configure<TaxExportOptions>(builder.Configuration.GetSection("TaxExport"));

// cesta ke složce s CSV soubory
string configuredCsvFolder = builder.Configuration["Invoicr:CsvFolder"] ?? "../data/csv";
string csvFolder = ResolveCsvFolder(builder.Environment.ContentRootPath, configuredCsvFolder);

// Registrace repozitářů jako Scoped kvůli HTTP requestům
builder.Services.AddScoped(_ => new SupplierRepository(csvFolder));
builder.Services.AddScoped(_ => new ClientRepository(csvFolder));
builder.Services.AddScoped(sp => new InvoiceRepository(
    csvFolder,
    sp.GetRequiredService<SupplierRepository>(),
    sp.GetRequiredService<ClientRepository>()));

builder.Services.AddScoped<EpoXmlExporter>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

app.UseStaticFiles();
app.UseAntiforgery();

// Endpoint pro stažení EPO XML pro Finanční úřad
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

    List<string> validationErrors = exporter.ValidateExportInputs(supplierId, options);
    if (validationErrors.Count > 0)
    {
        return Results.BadRequest(string.Join(" ", validationErrors));
    }

    byte[] xmlBytes = exporter.ExportXml(supplierId, options);
    return Results.File(xmlBytes, "application/xml", "DPFDP7_export.xml");
});

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

// Najde složku data/csv relativně k projektu (funguje na macOS i Windows)
static string ResolveCsvFolder(string contentRootPath, string configuredFolder)
{
    if (Path.IsPathRooted(configuredFolder))
        return configuredFolder;

    string fromContentRoot = Path.GetFullPath(Path.Combine(contentRootPath, configuredFolder));
    if (Directory.Exists(fromContentRoot))
        return fromContentRoot;

    string fromCwd = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "data", "csv"));
    if (Directory.Exists(fromCwd))
        return fromCwd;

    return fromContentRoot;
}
