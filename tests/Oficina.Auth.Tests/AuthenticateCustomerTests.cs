using Oficina.Auth.Application;

namespace Oficina.Auth.Tests;

public sealed class AuthenticateCustomerTests
{
    [Fact]
    public async Task Invalid_cpf_does_not_query_database()
    {
        var repository = new StubCustomerRepository();
        var result = await new AuthenticateCustomer(repository).ExecuteAsync("000.000.000-00");
        Assert.Equal(AuthenticationStatus.InvalidCpf, result.Status);
        Assert.Equal(0, repository.Calls);
    }

    [Theory]
    [InlineData(null, AuthenticationStatus.Unauthorized)]
    [InlineData(false, AuthenticationStatus.Inactive)]
    [InlineData(true, AuthenticationStatus.Authenticated)]
    public async Task Normalizes_document_and_distinguishes_customer_status(bool? active, AuthenticationStatus expected)
    {
        var id = Guid.NewGuid();
        var repository = new StubCustomerRepository(active.HasValue ? new(id, active.Value) : null);
        using var cancellation = new CancellationTokenSource();
        var result = await new AuthenticateCustomer(repository).ExecuteAsync(" 529.982.247-25 ", cancellation.Token);
        Assert.Equal(expected, result.Status);
        Assert.Equal(active is true ? id : (Guid?)null, result.CustomerId);
        Assert.Equal("52998224725", repository.Document);
        Assert.Equal(cancellation.Token, repository.CancellationToken);
        Assert.Equal(1, repository.Calls);
    }
}
