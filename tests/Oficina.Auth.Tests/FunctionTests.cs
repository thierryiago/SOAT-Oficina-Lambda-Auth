using System.Text;
using System.Text.Json;
using Amazon.Lambda.APIGatewayEvents;
using Amazon.Lambda.Core;
using Amazon.Lambda.Serialization.SystemTextJson;
using Oficina.Auth.Application;
using Oficina.Auth.Lambda;

namespace Oficina.Auth.Tests;

public sealed class FunctionTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"cpf\":null}")]
    [InlineData("{\"cpf\":123}")]
    [InlineData("{\"cpf\":\"000.000.000-00\"}")]
    [InlineData("{\"cpf\":\"111.444.777-36\"}")]
    public async Task Bad_input_returns_400_without_database(string? body)
    {
        var repository = new StubCustomerRepository();
        var response = await Handler(repository).FunctionHandler(Request(body), new TestContext());
        Assert.Equal(400, response.StatusCode);
        Assert.Equal(0, repository.Calls);
    }

    [Theory]
    [InlineData(null, 401, "Não foi possível autenticar.")]
    [InlineData(false, 403, "Acesso não permitido.")]
    [InlineData(true, 200, null)]
    public async Task Maps_business_result_to_http(bool? active, int expected, string? message)
    {
        var id = Guid.NewGuid();
        var repository = new StubCustomerRepository(active.HasValue ? new(id, active.Value) : null);
        var response = await Handler(repository).FunctionHandler(Request(), new TestContext());
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal("no-store", response.Headers["Cache-Control"]);
        Assert.Equal("application/json; charset=utf-8", response.Headers["Content-Type"]);
        Assert.False(response.IsBase64Encoded);
        using var json = JsonDocument.Parse(response.Body);
        if (message is null) Assert.Equal(id, json.RootElement.GetProperty("customerId").GetGuid());
        else Assert.Equal(message, json.RootElement.GetProperty("message").GetString());
        Assert.DoesNotContain("52998224725", response.Body);
    }

    [Fact]
    public async Task Supports_gateway_envelope_and_base64_body()
    {
        var envelope = JsonSerializer.Serialize(new
        {
            path = "/auth/cpf", httpMethod = "POST", isBase64Encoded = true,
            body = Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"cpf\":\"529.982.247-25\"}"))
        });
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(envelope));
        var request = new DefaultLambdaJsonSerializer().Deserialize<APIGatewayProxyRequest>(stream);
        var repository = new StubCustomerRepository(new(Guid.NewGuid(), true));
        var response = await Handler(repository).FunctionHandler(request, new TestContext());
        Assert.Equal(200, response.StatusCode);
        Assert.Equal("52998224725", repository.Document);
    }

    [Theory]
    [InlineData("%%%")]
    [InlineData("/w==")]
    public async Task Rejects_invalid_base64_or_utf8(string body)
    {
        var request = Request(body);
        request.IsBase64Encoded = true;
        Assert.Equal(400, (await new Function().FunctionHandler(request, new TestContext())).StatusCode);
    }

    [Fact]
    public async Task Rejects_large_body_without_configuration() =>
        Assert.Equal(400, (await new Function().FunctionHandler(Request(new string(' ', 4097)), new TestContext())).StatusCode);

    [Theory]
    [InlineData("/other", "POST", 404)]
    [InlineData("/auth/cpf", "GET", 405)]
    public async Task Rejects_wrong_route_or_method(string path, string method, int status)
    {
        var request = Request();
        request.Path = path;
        request.HttpMethod = method;
        var response = await new Function().FunctionHandler(request, new TestContext());
        Assert.Equal(status, response.StatusCode);
        if (status == 405) Assert.Equal("POST", response.Headers["Allow"]);
    }

    [Fact]
    public async Task Hides_internal_details_from_response_and_logs()
    {
        const string sensitive = "Password=secret; CPF=52998224725";
        var context = new TestContext();
        var response = await Handler(new StubCustomerRepository { Exception = new InvalidOperationException(sensitive) })
            .FunctionHandler(Request(), context);
        Assert.Equal(500, response.StatusCode);
        Assert.DoesNotContain(sensitive, response.Body + context.Log.Text);
        Assert.Contains(context.AwsRequestId, context.Log.Text);
    }

    public static TheoryData<Exception> DependencyFailures => new()
    {
        new Npgsql.NpgsqlException("unavailable"),
        new Amazon.SimpleSystemsManagement.AmazonSimpleSystemsManagementException("unavailable"),
        new Amazon.Runtime.AmazonClientException("unavailable"),
        new OperationCanceledException(),
        new TimeoutException()
    };

    [Theory]
    [MemberData(nameof(DependencyFailures), DisableDiscoveryEnumeration = true)]
    public async Task Dependency_failure_returns_503(Exception exception)
    {
        var response = await Handler(new StubCustomerRepository { Exception = exception })
            .FunctionHandler(Request(), new TestContext());
        Assert.Equal(503, response.StatusCode);
    }

    [Fact]
    public async Task Missing_parameter_name_returns_500_and_logs_the_variable()
    {
        Assert.Null(Environment.GetEnvironmentVariable("DB_CONNECTION_STRING_PARAMETER"));
        var context = new TestContext();
        var response = await new Function().FunctionHandler(Request(), context);
        Assert.Equal(500, response.StatusCode);
        Assert.Contains("DB_CONNECTION_STRING_PARAMETER", context.Log.Text);
        Assert.DoesNotContain("DB_CONNECTION_STRING_PARAMETER", response.Body);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cpf_is_never_logged(bool? active)
    {
        var context = new TestContext();
        var repository = new StubCustomerRepository(active.HasValue ? new(Guid.NewGuid(), active.Value) : null);
        await Handler(repository).FunctionHandler(Request(), context);
        Assert.DoesNotContain("52998224725", context.Log.Text);
        Assert.DoesNotContain("529.982.247-25", context.Log.Text);
    }

    [Fact]
    public async Task Exhausted_execution_budget_does_not_query_database()
    {
        var repository = new StubCustomerRepository();
        var response = await Handler(repository).FunctionHandler(Request(), new TestContext { RemainingTime = TimeSpan.FromMilliseconds(100) });
        Assert.Equal(503, response.StatusCode);
        Assert.Equal(0, repository.Calls);
    }

    private static Function Handler(StubCustomerRepository repository) => new(new AuthenticateCustomer(repository));
    private static APIGatewayProxyRequest Request(string? body = "{\"cpf\":\"529.982.247-25\"}") =>
        new() { Path = "/auth/cpf", HttpMethod = "POST", Body = body! };
}

internal sealed class TestContext : ILambdaContext
{
    public string AwsRequestId => "test-request";
    public IClientContext ClientContext => null!;
    public string FunctionName => "oficina-auth";
    public string FunctionVersion => "1";
    public ICognitoIdentity Identity => null!;
    public string InvokedFunctionArn => "arn:aws:lambda:us-east-1:000000000000:function:oficina-auth";
    public ILambdaLogger Logger => Log;
    public TestLogger Log { get; } = new();
    public string LogGroupName => "test";
    public string LogStreamName => "test";
    public int MemoryLimitInMB => 256;
    public TimeSpan RemainingTime { get; init; } = TimeSpan.FromSeconds(10);
}

internal sealed class TestLogger : ILambdaLogger
{
    public string Text { get; private set; } = "";
    public void Log(string message) => Text += message;
    public void LogLine(string message) => Text += message + "\n";
}
