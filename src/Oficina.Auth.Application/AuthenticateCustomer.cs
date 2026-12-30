using Oficina.Auth.Domain;

namespace Oficina.Auth.Application;

public enum AuthenticationStatus { InvalidCpf, Unauthorized, Inactive, Authenticated }

public sealed record AuthenticationResult(AuthenticationStatus Status, AccessToken? Token = null);

public sealed class AuthenticateCustomer(ICustomerRepository customers, IAccessTokenIssuer tokens)
{
    public async Task<AuthenticationResult> ExecuteAsync(string? value, CancellationToken cancellationToken = default)
    {
        if (!Cpf.TryCreate(value, out var cpf)) return new(AuthenticationStatus.InvalidCpf);

        var customer = await customers.FindByDocumentAsync(cpf.Value, cancellationToken);
        if (customer is null) return new(AuthenticationStatus.Unauthorized);
        if (!customer.IsActive) return new(AuthenticationStatus.Inactive);

        // Só aqui a chave de assinatura é necessária: 400, 401 e 403 não a leem do SSM.
        return new(AuthenticationStatus.Authenticated, await tokens.IssueAsync(customer.Id, cancellationToken));
    }
}
