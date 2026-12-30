using System.IdentityModel.Tokens.Jwt;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using Oficina.Auth.Infrastructure;

namespace Oficina.Auth.Tests;

public sealed class JwtAccessTokenIssuerTests
{
    private static readonly Guid CustomerId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    [Fact]
    public async Task Emits_customer_claims_with_configured_issuer_and_audience()
    {
        var token = await TestJwt.Issuer().IssueAsync(CustomerId, default);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token.Value);

        Assert.Equal("HS256", jwt.Header.Alg);
        Assert.Equal("JWT", jwt.Header.Typ);
        Assert.Equal("Oficina.Api", jwt.Issuer);
        Assert.Equal(["Oficina.Administration"], jwt.Audiences);
        Assert.Equal(CustomerId.ToString(), jwt.Subject);
        Assert.Equal("customer", Assert.Single(jwt.Claims, c => c.Type == "role").Value);
        Assert.True(Guid.TryParse(jwt.Id, out _));
        Assert.Equal(["aud", "exp", "iat", "iss", "jti", "nbf", "role", "sub"], jwt.Claims.Select(c => c.Type).Order());
    }

    [Fact]
    public async Task Expires_after_the_configured_minutes()
    {
        var now = new DateTimeOffset(2026, 12, 29, 1, 30, 15, 900, TimeSpan.Zero);
        var settings = TestJwt.Settings with { ExpirationMinutes = 45 };
        var token = await TestJwt.Issuer(time: new FixedTimeProvider(now), settings: settings).IssueAsync(CustomerId, default);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token.Value);

        var issuedAt = new DateTimeOffset(2026, 12, 29, 1, 30, 15, TimeSpan.Zero);
        Assert.Equal(issuedAt.ToUnixTimeSeconds().ToString(), jwt.Claims.Single(c => c.Type == "iat").Value);
        Assert.Equal(issuedAt.UtcDateTime, jwt.ValidFrom);
        Assert.Equal(issuedAt.AddMinutes(45).UtcDateTime, jwt.ValidTo);
        // O expiresAt da resposta é o próprio exp do token.
        Assert.Equal(issuedAt.AddMinutes(45), token.ExpiresAt);
    }

    [Fact]
    public async Task Default_expiration_matches_the_api_admin_token()
    {
        Assert.Equal(120, JwtSettings.DefaultExpirationMinutes);
        var token = await TestJwt.Issuer().IssueAsync(CustomerId, default);
        Assert.Equal(TestJwt.Now.AddMinutes(120), token.ExpiresAt);
    }

    [Fact]
    public async Task Each_token_has_a_new_jti()
    {
        var issuer = TestJwt.Issuer();
        var first = await issuer.IssueAsync(CustomerId, default);
        var second = await issuer.IssueAsync(CustomerId, default);
        var handler = new JwtSecurityTokenHandler();
        Assert.NotEqual(handler.ReadJwtToken(first.Value).Id, handler.ReadJwtToken(second.Value).Id);
    }

    [Fact]
    public async Task Token_is_accepted_by_the_api_validation_as_the_customer()
    {
        var token = await TestJwt.Issuer(time: TimeProvider.System).IssueAsync(CustomerId, default);
        var result = await TestJwt.ValidateLikeApiAsync(token.Value);

        Assert.True(result.IsValid, result.Exception?.Message);
        // Mesmas regras de UserRoles e ClaimsPrincipalExtensions.CustomerId() da API.
        var identity = result.ClaimsIdentity;
        Assert.True(new System.Security.Claims.ClaimsPrincipal(identity).IsInRole("customer"));
        Assert.Equal(CustomerId, Guid.Parse(identity.FindFirst("sub")!.Value));
    }

    [Fact]
    public async Task Api_rejects_a_tampered_token()
    {
        var token = (await TestJwt.Issuer(time: TimeProvider.System).IssueAsync(CustomerId, default)).Value;
        var parts = token.Split('.');
        var payload = Base64UrlEncoder.Decode(parts[1]).Replace(CustomerId.ToString(), Guid.NewGuid().ToString());
        var tampered = $"{parts[0]}.{Base64UrlEncoder.Encode(payload)}.{parts[2]}";

        Assert.False((await TestJwt.ValidateLikeApiAsync(tampered)).IsValid);
    }

    [Fact]
    public async Task Api_rejects_a_token_signed_with_another_key()
    {
        var token = await TestJwt.Issuer(time: TimeProvider.System).IssueAsync(CustomerId, default);
        Assert.False((await TestJwt.ValidateLikeApiAsync(token.Value, "outra-chave-de-teste-local-only-com-32-bytes")).IsValid);
    }

    [Fact]
    public async Task Api_rejects_an_expired_token_after_the_clock_skew()
    {
        // Emitido 121 min atrás com validade de 120 min: passa 1 min do exp, além dos 30 s de tolerância.
        var time = new FixedTimeProvider(DateTimeOffset.UtcNow.AddMinutes(-121));
        var token = await TestJwt.Issuer(time: time).IssueAsync(CustomerId, default);
        var result = await TestJwt.ValidateLikeApiAsync(token.Value);
        Assert.IsType<SecurityTokenExpiredException>(result.Exception);
    }

    [Fact]
    public async Task Api_rejects_a_token_with_another_audience()
    {
        var settings = TestJwt.Settings with { Audience = "Outra.Api" };
        var token = await TestJwt.Issuer(time: TimeProvider.System, settings: settings).IssueAsync(CustomerId, default);
        Assert.False((await TestJwt.ValidateLikeApiAsync(token.Value)).IsValid);
    }

    [Theory]
    [InlineData("")]
    [InlineData("chave-com-31-bytes-local-only-x")]
    public async Task Rejects_a_short_key_without_exposing_it(string key)
    {
        Assert.Equal(31, Encoding.UTF8.GetByteCount("chave-com-31-bytes-local-only-x"));
        var exception = await Assert.ThrowsAsync<InvalidSigningKeyException>(
            () => TestJwt.Issuer(new StubSecretSource(key)).IssueAsync(CustomerId, default));
        if (key.Length > 0) Assert.DoesNotContain(key, exception.Message);
    }

    [Fact]
    public async Task Counts_the_key_in_utf8_bytes_like_the_api()
    {
        // 16 caracteres, 32 bytes em UTF-8.
        var key = new string('é', 16);
        var token = await TestJwt.Issuer(new StubSecretSource(key), TimeProvider.System).IssueAsync(CustomerId, default);
        Assert.True((await TestJwt.ValidateLikeApiAsync(token.Value, key)).IsValid);
    }

    [Fact]
    public async Task Reads_the_key_once_and_retries_after_a_failure()
    {
        var key = new StubSecretSource(TestJwt.Key) { FailNext = true };
        var issuer = TestJwt.Issuer(key);

        await Assert.ThrowsAsync<TimeoutException>(() => issuer.IssueAsync(CustomerId, default));
        await issuer.IssueAsync(CustomerId, default);
        await issuer.IssueAsync(CustomerId, default);

        Assert.Equal(2, key.Calls);
    }
}
