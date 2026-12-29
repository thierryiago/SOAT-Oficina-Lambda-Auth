using Oficina.Auth.Application;

namespace Oficina.Auth.Tests;

internal sealed class StubCustomerRepository(CustomerAuthentication? customer = null) : ICustomerRepository
{
    public int Calls { get; private set; }
    public string? Document { get; private set; }
    public CancellationToken CancellationToken { get; private set; }
    public Exception? Exception { get; init; }

    public Task<CustomerAuthentication?> FindByDocumentAsync(string document, CancellationToken cancellationToken)
    {
        Calls++;
        Document = document;
        CancellationToken = cancellationToken;
        return Exception is null ? Task.FromResult(customer) : Task.FromException<CustomerAuthentication?>(Exception);
    }
}
