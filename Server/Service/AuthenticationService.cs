using DataBase.Data;
using DataBase.Model.EntitiesServer;

using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

using Server.Model;

using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace Server.Service
{
    public interface IAuthenticationService
    {
        Task<User> AuthenticateAsyncAccess(User request);
        Task<User> AuthenticateAsyncRefresh(User request);
    }

    public class AuthenticationService : IAuthenticationService
    {
        private readonly JSONWebTokensSettings _jwtSettings;
        private readonly IAccessDataBaseAoT _db;
        private readonly JsonWebTokenHandler _handler;
        private readonly ILogger<AuthenticationService> _logger;

        public AuthenticationService(
            JSONWebTokensSettings jwtSettings,
            IAccessDataBaseAoT db,
            JsonWebTokenHandler handler,
            ILogger<AuthenticationService> logger)
        {
            _jwtSettings = jwtSettings;
            _db = db;
            _handler = handler;
            _logger = logger;
        }

        public Task<User> AuthenticateAsyncAccess(User request)
        {
            _logger.LogInformation("AuthenticateAsyncAccess(User) started for userId={UserId}", request.Id);

            request.AccessToken = GenerateToken(request);

            _logger.LogInformation("AuthenticateAsyncAccess(User) generated token for userId={UserId}", request.Id);
            return Task.FromResult(request);
        }

        public async Task<User> AuthenticateAsyncRefresh(User request)
        {
            _logger.LogInformation("AuthenticateAsyncRefresh(User) started for userId={UserId}", request.Id);

            var randomNumber = new byte[64];
            using var rng = RandomNumberGenerator.Create();
            rng.GetBytes(randomNumber);

            var expired = request.RememberMe
                ? _jwtSettings.DurationInRefreshTokenLong
                : _jwtSettings.DurationInRefreshTokenShort;

            request.RefreshToken = new RefreshToken
            {
                UserId = request.Id.ToString(),
                Value = Convert.ToBase64String(randomNumber),
                ExpireDate = _db.TimeService.UtcNow().AddDays(expired).Ticks
            };

            _logger.LogInformation("AuthenticateAsyncRefresh(User) Expire date for token={expired}", expired);

            var deleteTime = _db.TimeService.UtcNow().AddHours(-1).Ticks;
            var deleteSql = $"DELETE FROM {nameof(RefreshToken)} WHERE {nameof(RefreshToken.ExpireDate)} < @Now";
            await _db.DbAsyncAoT.ExecuteAsync(deleteSql, param: new() { ["Now"] = deleteTime });

            var insertSql = $"INSERT INTO {nameof(RefreshToken)} ({nameof(RefreshToken.Value)}, {nameof(RefreshToken.ExpireDate)}, {nameof(RefreshToken.UserId)}) VALUES (@{nameof(RefreshToken.Value)}, @{nameof(RefreshToken.ExpireDate)}, @{nameof(RefreshToken.UserId)})";
            await _db.DbAsyncAoT.ExecuteAsync(insertSql, param: new()
            {
                [nameof(RefreshToken.Value)] = request.RefreshToken.Value,
                [nameof(RefreshToken.ExpireDate)] = request.RefreshToken.ExpireDate,
                [nameof(RefreshToken.UserId)] = request.RefreshToken.UserId
            });

            _logger.LogInformation("AuthenticateAsyncRefresh(User) generated token for userId={UserId}", request.Id);
            return request;
        }

        private string GenerateToken(User user)
        {
            _logger.LogInformation("GenerateToken started for userId={UserId}", user.Id);

            var claims = new List<Claim>
            {
                new(JwtRegisteredClaimNames.Sub, user.Name ?? string.Empty),
                new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
                new(JwtRegisteredClaimNames.Email, user.Email ?? string.Empty),
                new(JwtRegisteredClaimNames.PhoneNumber, user.PhoneNumber ?? string.Empty),
                new(JwtRegisteredClaimNames.NameId, user.Id.ToString()),
                new(ClaimTypes.Role, user.UserType.ToString()),
                new(JwtRegisteredClaimNames.EmailVerified, user.IsEmailConfirm.ToString()),
                new(nameof(User.CreatedTicks), user.CreatedTicks.ToString()),
                new(nameof(User.UpdatedTicks), user.UpdatedTicks.ToString()),
                new(nameof(User.UserUpdatedId), user.UserUpdatedId.ToString()),
                new(nameof(User.IsDelete), user.IsDelete.ToString()),
            };

            _logger.LogInformation("GenerateToken Issuer={Issuer}, Audience={Audience}", _jwtSettings.Issuer, _jwtSettings.Audience);

            var symmetricSecurityKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwtSettings.Key.Trim()));
            var signingCredentials = new SigningCredentials(symmetricSecurityKey, SecurityAlgorithms.HmacSha256);

            var now = _db.TimeService.UtcNow();
            var expires = now.AddMinutes(_jwtSettings.DurationInAccessToken);

            var tokenDescriptor = new SecurityTokenDescriptor
            {
                Subject = new ClaimsIdentity(claims),
                NotBefore = now,
                IssuedAt = now,
                Expires = expires,
                Issuer = _jwtSettings.Issuer,
                Audience = _jwtSettings.Audience,
                SigningCredentials = signingCredentials
            };

            return _handler.CreateToken(tokenDescriptor);
        }
    }
}
