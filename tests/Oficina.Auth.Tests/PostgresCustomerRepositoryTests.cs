using Npgsql;
using Oficina.Auth.Infrastructure;
using Testcontainers.PostgreSql;

namespace Oficina.Auth.Tests;

// Exige Docker: o Testcontainers sobe um PostgreSQL descartável.
[Trait("Category", "Integration")]
public sealed class PostgresCustomerRepositoryTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task Finds_active_customer()
    {
        await using var repository = new PostgresCustomerRepository(postgres.ConnectionStrings());
        var customer = await repository.FindByDocumentAsync("52998224725", default);
        Assert.Equal(new(Guid.Parse("11111111-1111-1111-1111-111111111111"), true), customer);
    }

    [Fact]
    public async Task Finds_inactive_customer()
    {
        await using var repository = new PostgresCustomerRepository(postgres.ConnectionStrings());
        var customer = await repository.FindByDocumentAsync("11144477735", default);
        Assert.Equal(new(Guid.Parse("22222222-2222-2222-2222-222222222222"), false), customer);
    }

    [Theory]
    [InlineData("01234567890")]
    [InlineData("' OR 1=1 --")]
    public async Task Returns_null_when_document_does_not_match(string document)
    {
        await using var repository = new PostgresCustomerRepository(postgres.ConnectionStrings());
        Assert.Null(await repository.FindByDocumentAsync(document, default));
    }

    [Fact]
    public async Task Reuses_the_connection_between_calls()
    {
        var connectionStrings = postgres.ConnectionStrings("auth-reuse");
        await using var repository = new PostgresCustomerRepository(connectionStrings);

        for (var i = 0; i < 3; i++) await repository.FindByDocumentAsync("52998224725", default);

        Assert.Equal(1, connectionStrings.Calls);
        Assert.Equal(1, await postgres.CountConnectionsAsync("auth-reuse"));
    }

    [Fact]
    public async Task Recovers_after_a_failure_reading_the_connection_string()
    {
        var connectionStrings = postgres.ConnectionStrings();
        connectionStrings.FailNext = true;
        await using var repository = new PostgresCustomerRepository(connectionStrings);

        await Assert.ThrowsAsync<TimeoutException>(() => repository.FindByDocumentAsync("52998224725", default));
        Assert.NotNull(await repository.FindByDocumentAsync("52998224725", default));
    }
}

public sealed class PostgresFixture : IAsyncLifetime
{
    // Reproduz a tabela criada pelas migrations da aplicação, com clientes fictícios.
    private const string Seed = """
        CREATE TABLE public."Customers" (
            "Id" uuid PRIMARY KEY,
            "Name" varchar(100) NOT NULL,
            "Email" varchar(100) NOT NULL,
            "TelephoneNumber" varchar(20) NOT NULL,
            "CreateDate" timestamp with time zone NOT NULL,
            "Document" varchar(20) NOT NULL,
            "IsActive" boolean NOT NULL
        );
        CREATE UNIQUE INDEX "IX_Customers_Document" ON public."Customers" ("Document");
        INSERT INTO public."Customers" VALUES
        ('11111111-1111-1111-1111-111111111111', 'Cliente Ativo', 'ativo@example.test', '11999990000', now(), '52998224725', true),
        ('22222222-2222-2222-2222-222222222222', 'Cliente Inativo', 'inativo@example.test', '11999990001', now(), '11144477735', false);
        """;

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:16-alpine").Build();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        await ExecuteAsync(Seed);
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    internal StubConnectionStringProvider ConnectionStrings(string applicationName = "auth-tests") =>
        new(new NpgsqlConnectionStringBuilder(_container.GetConnectionString()) { ApplicationName = applicationName }.ConnectionString);

    internal async Task<long> CountConnectionsAsync(string applicationName)
    {
        await using var source = NpgsqlDataSource.Create(_container.GetConnectionString());
        await using var command = source.CreateCommand("SELECT count(*) FROM pg_stat_activity WHERE application_name = $1");
        command.Parameters.AddWithValue(applicationName);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var source = NpgsqlDataSource.Create(_container.GetConnectionString());
        await using var command = source.CreateCommand(sql);
        await command.ExecuteNonQueryAsync();
    }
}

internal sealed class StubConnectionStringProvider(string value) : IConnectionStringProvider
{
    public int Calls { get; private set; }
    public bool FailNext { get; set; }

    public Task<string> GetAsync(CancellationToken cancellationToken)
    {
        Calls++;
        if (!FailNext) return Task.FromResult(value);
        FailNext = false;
        return Task.FromException<string>(new TimeoutException());
    }
}
