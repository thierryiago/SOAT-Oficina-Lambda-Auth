using Amazon.Runtime;
using Amazon.SimpleSystemsManagement;
using Amazon.SimpleSystemsManagement.Model;
using Oficina.Auth.Infrastructure;

namespace Oficina.Auth.Tests;

public sealed class SsmConnectionStringProviderTests
{
    [Fact]
    public async Task Reads_the_named_parameter_with_decryption()
    {
        using var ssm = new StubSsm();
        using var cancellation = new CancellationTokenSource();

        var value = await new SsmConnectionStringProvider(ssm, "/oficina/db/connection-string").GetAsync(cancellation.Token);

        Assert.Equal("Host=db", value);
        Assert.Equal("/oficina/db/connection-string", ssm.Request!.Name);
        Assert.True(ssm.Request.WithDecryption);
        Assert.Equal(cancellation.Token, ssm.CancellationToken);
    }

    private sealed class StubSsm() : AmazonSimpleSystemsManagementClient(new AnonymousAWSCredentials(), Amazon.RegionEndpoint.USEast1)
    {
        public GetParameterRequest? Request { get; private set; }
        public CancellationToken CancellationToken { get; private set; }

        public override Task<GetParameterResponse> GetParameterAsync(GetParameterRequest request, CancellationToken cancellationToken = default)
        {
            Request = request;
            CancellationToken = cancellationToken;
            return Task.FromResult(new GetParameterResponse { Parameter = new Parameter { Value = "Host=db" } });
        }
    }
}
