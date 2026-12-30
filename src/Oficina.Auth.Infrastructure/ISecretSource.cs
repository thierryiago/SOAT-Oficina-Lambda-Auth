namespace Oficina.Auth.Infrastructure;

// Valor sensível lido sob demanda, como a connection string e a chave do JWT.
public interface ISecretSource
{
    Task<string> GetAsync(CancellationToken cancellationToken);
}
