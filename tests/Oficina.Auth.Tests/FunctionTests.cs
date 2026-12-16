using System.Text.Json;
using Amazon.Lambda.APIGatewayEvents;
using Amazon.Lambda.Core;
using Oficina.Auth.Lambda;

namespace Oficina.Auth.Tests;

public sealed class FunctionTests
{
    [Fact]
    public void Wrong_path_returns_404() =>
        AssertJsonError(Invoke("/other", "POST"), 404, "Rota não encontrada.");

    [Fact]
    public void Wrong_method_returns_405_with_allow_header()
    {
        var response = Invoke("/auth/cpf", "GET");
        AssertJsonError(response, 405, "Método não permitido.");
        Assert.Equal("POST", response.Headers["Allow"]);
    }

    [Fact]
    public void Post_auth_cpf_returns_501_until_authentication_is_implemented() =>
        AssertJsonError(Invoke("/auth/cpf", "POST"), 501, "Autenticação ainda não implementada.");

    private static APIGatewayProxyResponse Invoke(string path, string method) =>
        new Function().FunctionHandler(
            new APIGatewayProxyRequest { Path = path, HttpMethod = method, Body = "{\"cpf\":\"529.982.247-25\"}" },
            new TestContext());

    private static void AssertJsonError(APIGatewayProxyResponse response, int status, string message)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/json; charset=utf-8", response.Headers["Content-Type"]);
        Assert.Equal("no-store", response.Headers["Cache-Control"]);
        Assert.False(response.IsBase64Encoded);
        using var json = JsonDocument.Parse(response.Body);
        Assert.Equal(message, json.RootElement.GetProperty("message").GetString());
    }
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
