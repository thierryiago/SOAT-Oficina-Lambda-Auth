namespace Oficina.Auth.Infrastructure;

public interface IConnectionStringProvider
{
    Task<string> GetAsync(CancellationToken cancellationToken);
}
