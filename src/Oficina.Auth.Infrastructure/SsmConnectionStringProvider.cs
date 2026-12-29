using Amazon.SimpleSystemsManagement;
using Amazon.SimpleSystemsManagement.Model;

namespace Oficina.Auth.Infrastructure;

public sealed class SsmConnectionStringProvider(IAmazonSimpleSystemsManagement ssm, string parameterName) : IConnectionStringProvider
{
    public async Task<string> GetAsync(CancellationToken cancellationToken)
    {
        var request = new GetParameterRequest { Name = parameterName, WithDecryption = true };
        var response = await ssm.GetParameterAsync(request, cancellationToken);
        return response.Parameter.Value;
    }
}
