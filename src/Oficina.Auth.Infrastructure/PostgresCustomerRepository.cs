using Npgsql;
using NpgsqlTypes;
using Oficina.Auth.Application;

namespace Oficina.Auth.Infrastructure;

public sealed class PostgresCustomerRepository(IConnectionStringProvider connectionStrings) : ICustomerRepository, IAsyncDisposable
{
    // Guardado só em caso de sucesso: uma falha no SSM não inutiliza o ambiente de execução.
    // Dispensa lock porque cada ambiente do Lambda atende uma invocação por vez.
    private NpgsqlDataSource? _dataSource;

    public async Task<CustomerAuthentication?> FindByDocumentAsync(string document, CancellationToken cancellationToken)
    {
        _dataSource ??= CreateDataSource(await connectionStrings.GetAsync(cancellationToken));

        // Sem filtro por IsActive: o caso de uso diferencia cliente inativo de inexistente.
        // "Document" tem índice único na aplicação, então há no máximo uma linha.
        await using var command = _dataSource.CreateCommand("""
            SELECT "Id", "IsActive"
            FROM public."Customers"
            WHERE "Document" = $1
            """);
        command.Parameters.Add(new NpgsqlParameter<string> { NpgsqlDbType = NpgsqlDbType.Varchar, TypedValue = document });
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        return await reader.ReadAsync(cancellationToken)
            ? new CustomerAuthentication(reader.GetGuid(0), reader.GetBoolean(1))
            : null;
    }

    public ValueTask DisposeAsync() => _dataSource?.DisposeAsync() ?? ValueTask.CompletedTask;

    // O parâmetro do SSM traz só host, banco e credenciais; os limites são da Lambda.
    private static NpgsqlDataSource CreateDataSource(string connectionString) =>
        NpgsqlDataSource.Create(new NpgsqlConnectionStringBuilder(connectionString)
        {
            Timeout = 3,
            CommandTimeout = 3,
            MaxPoolSize = 1
        });
}
