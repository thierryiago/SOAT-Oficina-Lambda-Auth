using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Amazon.Lambda.APIGatewayEvents;
using Amazon.Lambda.Core;
using Amazon.Lambda.Serialization.SystemTextJson;
using Amazon.Runtime;
using Amazon.SimpleSystemsManagement;
using Npgsql;
using Oficina.Auth.Application;
using Oficina.Auth.Domain;
using Oficina.Auth.Infrastructure;

[assembly: LambdaSerializer(typeof(DefaultLambdaJsonSerializer))]

namespace Oficina.Auth.Lambda;

public sealed class Function
{
    private const string ConnectionStringParameterVariable = "DB_CONNECTION_STRING_PARAMETER";
    private const int MaxBodyLength = 4096;
    private static readonly TimeSpan ResponseReserve = TimeSpan.FromMilliseconds(500);
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    // Estático: o cliente do SSM e o pool do banco são reaproveitados entre invocações do mesmo ambiente.
    // PublicationOnly não guarda exceções, então uma falha na criação é tentada de novo.
    private static readonly Lazy<AuthenticateCustomer> SharedUseCase = new(CreateUseCase, LazyThreadSafetyMode.PublicationOnly);
    private readonly Func<AuthenticateCustomer> _useCase;

    public Function() => _useCase = () => SharedUseCase.Value;
    public Function(AuthenticateCustomer useCase) => _useCase = () => useCase;

    public async Task<APIGatewayProxyResponse> FunctionHandler(APIGatewayProxyRequest request, ILambdaContext context)
    {
        if (request.Path != "/auth/cpf") return Error(404, "Rota não encontrada.");
        if (!string.Equals(request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase))
        {
            var response = Error(405, "Método não permitido.");
            response.Headers["Allow"] = "POST";
            return response;
        }

        if (!TryReadCpf(request, out var cpf)) return Error(400, "Requisição inválida.");
        // Valida antes de criar o cliente do SSM ou abrir conexão com o banco.
        if (!Cpf.TryCreate(cpf, out _)) return Error(400, "CPF inválido.");

        try
        {
            var budget = context.RemainingTime - ResponseReserve;
            if (budget <= TimeSpan.Zero) return Error(503, "Serviço temporariamente indisponível.");
            using var timeout = new CancellationTokenSource(budget);
            var result = await _useCase().ExecuteAsync(cpf, timeout.Token);
            return result.Status switch
            {
                AuthenticationStatus.InvalidCpf => Error(400, "CPF inválido."),
                AuthenticationStatus.Unauthorized => Error(401, "Não foi possível autenticar."),
                AuthenticationStatus.Inactive => Error(403, "Acesso não permitido."),
                // TODO(LAMBDA-3): devolver o JWT no lugar do identificador do cliente.
                AuthenticationStatus.Authenticated => Response(200, new { customerId = result.CustomerId }),
                _ => Error(500, "Erro interno.")
            };
        }
        catch (Exception exception)
        {
            // Nunca registrar o corpo, o CPF, a connection string ou a mensagem da exceção.
            context.Logger.LogLine($"Authentication failed. RequestId={context.AwsRequestId}; ErrorType={exception.GetType().Name}; ErrorCode={ErrorCode(exception)}");
            return exception is NpgsqlException or AmazonClientException or AmazonServiceException or OperationCanceledException or TimeoutException
                ? Error(503, "Serviço temporariamente indisponível.")
                : Error(500, "Erro interno.");
        }
    }

    private static bool TryReadCpf(APIGatewayProxyRequest request, out string? cpf)
    {
        cpf = null;
        if (string.IsNullOrWhiteSpace(request.Body) || request.Body.Length > MaxBodyLength) return false;
        try
        {
            var body = request.IsBase64Encoded
                ? StrictUtf8.GetString(Convert.FromBase64String(request.Body))
                : request.Body;
            cpf = JsonSerializer.Deserialize<CpfRequest>(body)?.Cpf;
            return true;
        }
        catch (Exception exception) when (exception is JsonException or FormatException or DecoderFallbackException)
        {
            return false;
        }
    }

    private static AuthenticateCustomer CreateUseCase()
    {
        var parameterName = Environment.GetEnvironmentVariable(ConnectionStringParameterVariable);
        if (string.IsNullOrWhiteSpace(parameterName)) throw new MissingConfigurationException(ConnectionStringParameterVariable);

        // Sem endpoint nem credenciais no código: o SDK usa a cadeia padrão e respeita AWS_ENDPOINT_URL (LocalStack).
        var ssm = new AmazonSimpleSystemsManagementClient();
        return new AuthenticateCustomer(new PostgresCustomerRepository(new SsmConnectionStringProvider(ssm, parameterName)));
    }

    // Só códigos, que não carregam dados da requisição nem credenciais.
    private static string ErrorCode(Exception exception) => exception switch
    {
        MissingConfigurationException missing => missing.Variable,
        AmazonServiceException aws => aws.ErrorCode ?? "-",
        PostgresException postgres => postgres.SqlState,
        _ => "-"
    };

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

    private sealed record CpfRequest([property: JsonPropertyName("cpf")] string? Cpf);

    private sealed class MissingConfigurationException(string variable) : Exception($"{variable} is required.")
    {
        public string Variable { get; } = variable;
    }
}
