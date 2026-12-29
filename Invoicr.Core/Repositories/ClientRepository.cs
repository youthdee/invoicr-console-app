using Invoicr.Objects;

namespace Invoicr.Repositories;

// Repozitář odběratelů nad clients.csv
public class ClientRepository : Repository<Client>
{
    private const string FileName = "clients.csv";

    public ClientRepository(string basePath) : base(Path.Combine(basePath, FileName))
    {
    }
}
