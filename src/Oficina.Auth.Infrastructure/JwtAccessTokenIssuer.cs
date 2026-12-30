using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using Oficina.Auth.Application;

namespace Oficina.Auth.Infrastructure;

// Mesmo formato do JwtAccessTokenGenerator da API (token de admin), trocando sub e role pelos do cliente.
public sealed class JwtAccessTokenIssuer(ISecretSource signingKey, JwtSettings settings, TimeProvider time) : IAccessTokenIssuer
{
    // Mesmo mínimo do JwtOptionsValidator da API: HMAC-SHA256 com chave de 256 bits.
    public const int MinimumKeyBytes = 32;
    public const string RoleClaimType = "role";
    public const string CustomerRole = "customer";

    private static readonly JwtSecurityTokenHandler Handler = new();

    // Guardada só em caso de sucesso, como o pool do banco: uma falha no SSM é tentada de novo na próxima invocação.
    private SigningCredentials? _credentials;

    public async Task<AccessToken> IssueAsync(Guid customerId, CancellationToken cancellationToken)
    {
        _credentials ??= CreateCredentials(await signingKey.GetAsync(cancellationToken));

        // Em segundos inteiros, para que o expiresAt da resposta seja igual ao exp do token.
        var now = DateTimeOffset.FromUnixTimeSeconds(time.GetUtcNow().ToUnixTimeSeconds());
        var expiresAt = now.AddMinutes(settings.ExpirationMinutes);
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, customerId.ToString()),
            new Claim(RoleClaimType, CustomerRole),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new Claim(JwtRegisteredClaimNames.Iat, now.ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64)
        };
        var token = new JwtSecurityToken(
            issuer: settings.Issuer,
            audience: settings.Audience,
            claims: claims,
            notBefore: now.UtcDateTime,
            expires: expiresAt.UtcDateTime,
            signingCredentials: _credentials);

        return new AccessToken(Handler.WriteToken(token), expiresAt);
    }

    private static SigningCredentials CreateCredentials(string key)
    {
        // A mensagem não leva a chave nem o tamanho dela.
        if (string.IsNullOrEmpty(key) || Encoding.UTF8.GetByteCount(key) < MinimumKeyBytes) throw new InvalidSigningKeyException();
        return new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)), SecurityAlgorithms.HmacSha256);
    }
}

public sealed class InvalidSigningKeyException()
    : Exception($"The JWT signing key must contain at least {JwtAccessTokenIssuer.MinimumKeyBytes} UTF-8 bytes.");
