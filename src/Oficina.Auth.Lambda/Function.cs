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
    private const string SigningKeyParameterVariable = "JWT_SIGNING_KEY_PARAMETER";
    private const string IssuerVariable = "JWT_ISSUER";
    private const string AudienceVariable = "JWT_AUDIENCE";
    private const string ExpirationVariable = "JWT_EXPIRATION_MINUTES";
    private const int MaxBodyLength = 4096;
    private static readonly TimeSpan ResponseReserve = TimeSpan.FromMilliseconds(500);
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    // camelCase, como o AccessTokenResponse serializado pelo ASP.NET na API.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // Estático: o cliente do SSM, o pool do banco e a chave do JWT são reaproveitados entre invocações do mesmo ambiente.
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
                AuthenticationStatus.Authenticated when result.Token is { } token =>
                    Response(200, new AccessTokenResponse(token.Value, "Bearer", token.ExpiresAt)),
                _ => Error(500, "Erro interno.")
            };
        }
        catch (Exception exception)
        {
            // Nunca registrar o corpo, o CPF, a connection string, a chave, o token ou a mensagem da exceção.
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
        var connectionStringParameter = Required(ConnectionStringParameterVariable);
        var signingKeyParameter = Required(SigningKeyParameterVariable);
        var settings = new JwtSettings(
            Optional(IssuerVariable) ?? JwtSettings.DefaultIssuer,
            Optional(AudienceVariable) ?? JwtSettings.DefaultAudience,
            ExpirationMinutes());

        // Sem endpoint nem credenciais no código: o SDK usa a cadeia padrão e respeita AWS_ENDPOINT_URL (LocalStack).
        var ssm = new AmazonSimpleSystemsManagementClient();
        return new AuthenticateCustomer(
            new PostgresCustomerRepository(new SsmParameter(ssm, connectionStringParameter)),
            new JwtAccessTokenIssuer(new SsmParameter(ssm, signingKeyParameter), settings, TimeProvider.System));
    }

    private static string? Optional(string variable) =>
        Environment.GetEnvironmentVariable(variable) is { } value && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

    private static string Required(string variable) => Optional(variable) ?? throw new ConfigurationException(variable);

    private static int ExpirationMinutes() => Optional(ExpirationVariable) switch
    {
        null => JwtSettings.DefaultExpirationMinutes,
        var value when int.TryParse(value, out var minutes) && minutes >= 1 => minutes,
        _ => throw new ConfigurationException(ExpirationVariable)
    };

    // Só códigos, que não carregam dados da requisição nem credenciais.
    private static string ErrorCode(Exception exception) => exception switch
    {
        ConfigurationException configuration => configuration.Variable,
        InvalidSigningKeyException => SigningKeyParameterVariable,
        AmazonServiceException aws => aws.ErrorCode ?? "-",
        PostgresException postgres => postgres.SqlState,
        _ => "-"
    };

    private static APIGatewayProxyResponse Error(int status, string message) => Response(status, new { message });

    private static APIGatewayProxyResponse Response(int status, object body) => new()
    {
        StatusCode = status,
        Body = JsonSerializer.Serialize(body, Json),
        IsBase64Encoded = false,
        Headers = new Dictionary<string, string>
        {
            ["Content-Type"] = "application/json; charset=utf-8",
            ["Cache-Control"] = "no-store"
        },
        MultiValueHeaders = new Dictionary<string, IList<string>>()
    };

    private sealed record CpfRequest([property: JsonPropertyName("cpf")] string? Cpf);

    private sealed record AccessTokenResponse(string AccessToken, string TokenType, DateTimeOffset ExpiresAt);

    // Variável ausente ou com valor inválido.
    private sealed class ConfigurationException(string variable) : Exception($"{variable} is missing or invalid.")
    {
        public string Variable { get; } = variable;
    }
}
