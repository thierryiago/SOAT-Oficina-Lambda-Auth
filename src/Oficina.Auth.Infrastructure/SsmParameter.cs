using Amazon.SimpleSystemsManagement;
using Amazon.SimpleSystemsManagement.Model;

namespace Oficina.Auth.Infrastructure;

// Parâmetro SecureString do SSM, descriptografado na leitura. Quem usa decide se guarda o valor.
public sealed class SsmParameter(IAmazonSimpleSystemsManagement ssm, string name) : ISecretSource
{
    public async Task<string> GetAsync(CancellationToken cancellationToken)
    {
        var request = new GetParameterRequest { Name = name, WithDecryption = true };
        var response = await ssm.GetParameterAsync(request, cancellationToken);
        return response.Parameter.Value;
    }
}
