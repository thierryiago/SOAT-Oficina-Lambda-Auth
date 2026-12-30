namespace Oficina.Auth.Infrastructure;

// Os valores precisam ser iguais aos Jwt__Issuer e Jwt__Audience da API, que valida o token.
// A expiração padrão é a mesma do token de admin (Jwt__ExpirationMinutes = 120 na API).
public sealed record JwtSettings(string Issuer, string Audience, int ExpirationMinutes)
{
    public const string DefaultIssuer = "Oficina.Api";
    public const string DefaultAudience = "Oficina.Administration";
    public const int DefaultExpirationMinutes = 120;
}
