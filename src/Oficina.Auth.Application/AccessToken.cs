namespace Oficina.Auth.Application;

public sealed record AccessToken(string Value, DateTimeOffset ExpiresAt);

public interface IAccessTokenIssuer
{
    Task<AccessToken> IssueAsync(Guid customerId, CancellationToken cancellationToken);
}
