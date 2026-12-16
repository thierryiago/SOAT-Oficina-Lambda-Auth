using System.Text.Json;
using Amazon.Lambda.APIGatewayEvents;
using Amazon.Lambda.Core;
using Amazon.Lambda.Serialization.SystemTextJson;

[assembly: LambdaSerializer(typeof(DefaultLambdaJsonSerializer))]

namespace Oficina.Auth.Lambda;

public sealed class Function
{
    public APIGatewayProxyResponse FunctionHandler(APIGatewayProxyRequest request, ILambdaContext context)
    {
        if (request.Path != "/auth/cpf") return Error(404, "Rota não encontrada.");
        if (!string.Equals(request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase))
        {
            var response = Error(405, "Método não permitido.");
            response.Headers["Allow"] = "POST";
            return response;
        }

        return Error(501, "Autenticação ainda não implementada.");
    }

    private static APIGatewayProxyResponse Error(int status, string message) => Response(status, new { message });

    private static APIGatewayProxyResponse Response(int status, object body) => new()
    {
        StatusCode = status,
        Body = JsonSerializer.Serialize(body),
        IsBase64Encoded = false,
        Headers = new Dictionary<string, string>
        {
            ["Content-Type"] = "application/json; charset=utf-8",
            ["Cache-Control"] = "no-store"
        },
        MultiValueHeaders = new Dictionary<string, IList<string>>()
    };
}
