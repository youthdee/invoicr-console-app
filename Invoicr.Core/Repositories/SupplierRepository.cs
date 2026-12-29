using Invoicr.Objects;

namespace Invoicr.Repositories;

// Repozitář dodavatelů nad suppliers.csv
public class SupplierRepository : Repository<Supplier>
{
    private const string FileName = "suppliers.csv";

    public SupplierRepository(string basePath) : base(Path.Combine(basePath, FileName))
    {
    }
}
