using DataBase.Model.EntitiesServer;

using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

using System.Security.Claims;
using System.Text;

namespace DataBase.Helper;

public static class ReadToken
{
    private static readonly JsonWebTokenHandler _handler = new();

    /// <summary>
    /// Używaj po stronie KLIENTA (użytkownika). 
    /// Odczytuje dane z tokena bez weryfikacji podpisu kryptograficznego (klient nie zna klucza serwera).
    /// </summary>
    public static (User user, DateTime expires) GetUserFromTokenClient(string token)
    {
        var cleanToken = RemoveBearer(token);
        var jwtToken = _handler.ReadJsonWebToken(cleanToken);
        var user = MapClaimsToUser(jwtToken.Claims, cleanToken);

        return (user, jwtToken.ValidTo);
    }

    /// <summary>
    /// Używaj po stronie SERWERA (np. przy odświeżaniu wygasłego tokena).
    /// Weryfikuje podpis tajnym kluczem z konfiguracji przed odczytaniem danych.
    /// </summary>
    public static async Task<(User user, DateTime expires)> ValidateAndGetUserServerAsync(
        string token,
        string secretKey,
        bool validateLifetime = true)
    {
        var cleanToken = RemoveBearer(token);

        var validationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey.Trim())),
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateLifetime = validateLifetime,
            ClockSkew = TimeSpan.Zero
        };

        var result = await _handler.ValidateTokenAsync(cleanToken, validationParameters);
        if (!result.IsValid)
        {
            throw result.Exception ?? new SecurityTokenException("Nieprawidłowy podpis lub format tokena.");
        }

        var jwtToken = (JsonWebToken)result.SecurityToken;
        var user = MapClaimsToUser(jwtToken.Claims, cleanToken);

        return (user, jwtToken.ValidTo);
    }

    /// <summary>
    /// Wspólna prywatna metoda mapująca claimy na obiekt User (zero duplikacji kodu).
    /// </summary>
    private static User MapClaimsToUser(IEnumerable<Claim> claims, string rawToken)
    {
        var user = new User { AccessToken = rawToken };

        foreach (var item in claims)
        {
            if (item.Type == JwtRegisteredClaimNames.Sub)
            {
                user.Name = item.Value;
            }
            else if (item.Type == JwtRegisteredClaimNames.Email)
            {
                user.Email = item.Value;
            }
            else if (item.Type == JwtRegisteredClaimNames.PhoneNumber)
            {
                user.PhoneNumber = item.Value;
            }
            else if (item.Type == ClaimTypes.Role || item.Type == "role")
            {
                if (Enum.TryParse<UserType>(item.Value, out var userType))
                    user.UserType = userType;
            }
            else if (item.Type == JwtRegisteredClaimNames.NameId)
            {
                if (Guid.TryParse(item.Value, out var id))
                    user.Id = id;
            }
            else if (item.Type == nameof(User.CreatedTicks))
            {
                if (long.TryParse(item.Value, out var created))
                    user.CreatedTicks = created;
            }
            else if (item.Type == nameof(User.UpdatedTicks))
            {
                if (long.TryParse(item.Value, out var updated))
                    user.UpdatedTicks = updated;
            }
            else if (item.Type == nameof(User.UserUpdatedId))
            {
                if (Guid.TryParse(item.Value, out var updatedId))
                    user.UserUpdatedId = updatedId;
            }
            else if (item.Type == nameof(User.IsDelete))
            {
                if (bool.TryParse(item.Value, out var isDelete))
                    user.IsDelete = isDelete;
            }
            else if (item.Type == JwtRegisteredClaimNames.EmailVerified)
            {
                if (bool.TryParse(item.Value, out var isVerified))
                    user.IsEmailConfirm = isVerified;
            }
        }

        return user;
    }

    public static string RemoveBearer(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
            return string.Empty;

        return token.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? token["Bearer ".Length..].Trim()
            : token.Trim();
    }
}
