namespace Oficina.Auth.Application;

public sealed record CustomerAuthentication(Guid Id, bool IsActive);

public interface ICustomerRepository
{
    Task<CustomerAuthentication?> FindByDocumentAsync(string document, CancellationToken cancellationToken);
}
