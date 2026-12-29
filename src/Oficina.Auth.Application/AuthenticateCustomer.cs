using Oficina.Auth.Domain;

namespace Oficina.Auth.Application;

public enum AuthenticationStatus { InvalidCpf, Unauthorized, Inactive, Authenticated }

public sealed record AuthenticationResult(AuthenticationStatus Status, Guid? CustomerId = null);

public sealed class AuthenticateCustomer(ICustomerRepository customers)
{
    public async Task<AuthenticationResult> ExecuteAsync(string? value, CancellationToken cancellationToken = default)
    {
        if (!Cpf.TryCreate(value, out var cpf)) return new(AuthenticationStatus.InvalidCpf);

        var customer = await customers.FindByDocumentAsync(cpf.Value, cancellationToken);
        if (customer is null) return new(AuthenticationStatus.Unauthorized);
        if (!customer.IsActive) return new(AuthenticationStatus.Inactive);

        return new(AuthenticationStatus.Authenticated, customer.Id);
    }
}
