using Invoicr.Objects;

namespace Invoicr.Repositories;

// Repozitář faktur nad invoices.csv – při načtení dotáhne dodavatele a odběratele
public class InvoiceRepository : Repository<Invoice>
{
    private const string FileName = "invoices.csv";

    private readonly SupplierRepository supplierRepository;
    private readonly ClientRepository clientRepository;

    public InvoiceRepository(string basePath, SupplierRepository supplierRepository, ClientRepository clientRepository)
        : base(Path.Combine(basePath, FileName), false)
    {
        this.supplierRepository = supplierRepository;
        this.clientRepository = clientRepository;

        Load();
    }

    public override void Load()
    {
        List<Invoice> invoices = ReadItems();

        // faktura bez existujícího dodavatele nebo odběratele je chyba v datech, ne něco, co se má tiše přeskočit
        foreach (Invoice invoice in invoices)
        {
            invoice.Supplier = supplierRepository.Get(invoice.SupplierId)
                ?? throw new InvalidDataException(
                    $"Faktura {invoice.Number} odkazuje na neexistujícího dodavatele (ID {invoice.SupplierId}).");

            invoice.Client = clientRepository.Get(invoice.ClientId)
                ?? throw new InvalidDataException(
                    $"Faktura {invoice.Number} odkazuje na neexistujícího odběratele (ID {invoice.ClientId}).");
        }

        Items = invoices;
    }
}
