using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Oficina.Auth.Application;
using Oficina.Auth.Infrastructure;

namespace Oficina.Auth.Tests;

internal sealed class StubSecretSource(string value) : ISecretSource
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

internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;
    public override DateTimeOffset GetUtcNow() => Now;
}

internal sealed class StubTokenIssuer : IAccessTokenIssuer
{
    public int Calls { get; private set; }
    public Guid? CustomerId { get; private set; }

    public Task<AccessToken> IssueAsync(Guid customerId, CancellationToken cancellationToken)
    {
        Calls++;
        CustomerId = customerId;
        return Task.FromResult(new AccessToken("token", DateTimeOffset.UnixEpoch));
    }
}

internal static class TestJwt
{
    // Fictícia, só para os testes.
    public const string Key = "chave-de-teste-local-only-com-mais-de-32-bytes";
    public static readonly JwtSettings Settings = new(JwtSettings.DefaultIssuer, JwtSettings.DefaultAudience, JwtSettings.DefaultExpirationMinutes);
    public static readonly DateTimeOffset Now = new(2026, 12, 29, 1, 30, 0, TimeSpan.Zero);

    public static JwtAccessTokenIssuer Issuer(StubSecretSource? key = null, TimeProvider? time = null, JwtSettings? settings = null) =>
        new(key ?? new StubSecretSource(Key), settings ?? Settings, time ?? new FixedTimeProvider(Now));

    // Cópia da validação da API: SOAT-Lil-Golden-Hammer, src/Oficina.Api/Program.cs em develop (6bda796),
    // com MapInboundClaims = false. O JwtBearer 10 valida com o JsonWebTokenHandler.
    // A validade é conferida com o relógio real, então o token a validar deve ser emitido com TimeProvider.System.
    public static Task<TokenValidationResult> ValidateLikeApiAsync(string token, string key = Key)
    {
        var parameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
            ValidateIssuer = true,
            ValidIssuer = JwtSettings.DefaultIssuer,
            ValidateAudience = true,
            ValidAudience = JwtSettings.DefaultAudience,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            RoleClaimType = "role"
        };
        return new JsonWebTokenHandler { MapInboundClaims = false }.ValidateTokenAsync(token, parameters);
    }
}
