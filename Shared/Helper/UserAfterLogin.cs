using CommunityToolkit.Maui.Alerts;

using DataBase.Data;
using DataBase.Helper;
using DataBase.Model.EntitiesServer;
using DataBase.Model.SourceGenerator;

using Microsoft.IdentityModel.Tokens;

using Shared.Data;
using Shared.Data.ServerHttpClients;

using System.Net;
using System.Text.Json;

namespace Shared.Helper
{
    public interface IAuthService
    {
        Task SaveTokensAsync(string accessToken, RefreshToken refreshToken);
        Task<string> GetAccessTokenAsync();
        Task<RefreshToken> GetRefreshTokenAsync();
        void ClearTokens();
        void SaveTokens(string accessToken, RefreshToken refreshToken);
    }
    public class AuthService : IAuthService
    {
        public async Task SaveTokensAsync(string accessToken, RefreshToken refreshToken)
        {
            ClearTokens();
            var jsonRefreshToken = JsonSerializer.Serialize(refreshToken, SzarotkaJsonSerializerContext.Default.RefreshToken);
            if (!string.IsNullOrWhiteSpace(jsonRefreshToken))
            {
                await SecureStorage.Default.SetAsync("refresh_token", jsonRefreshToken);
            }
            if (!string.IsNullOrWhiteSpace(accessToken))
            {
                await SecureStorage.Default.SetAsync("access_token", accessToken);
            }
        }

        public void SaveTokens(string accessToken, RefreshToken refreshToken)
        {
            SaveTokensAsync(accessToken, refreshToken).Forget();
        }

        public async Task<string> GetAccessTokenAsync()
             => (await SecureStorage.Default.GetAsync("access_token")) ?? string.Empty;

        public async Task<RefreshToken> GetRefreshTokenAsync()
        {
            var json = await SecureStorage.Default.GetAsync("refresh_token");
            if (!string.IsNullOrEmpty(json))
            {
                var refreshToken = JsonSerializer.Deserialize<RefreshToken>(json, SzarotkaJsonSerializerContext.Default.RefreshToken);
                return refreshToken;
            }
            return new();
        }

        public void ClearTokens()
        {
            SecureStorage.Default.Remove("access_token");
            SecureStorage.Default.Remove("refresh_token");
        }
    }


    public static partial class UserAfterLogin
    {
        public static DateTime Expires { get; private set; } = new();
        public static bool IsLogin { get; private set; } = false;
        public static User User { get; private set; } = new();

        public static event Action<User, bool> OnLogin;

        private static IAccessDataBaseAoT _db;
        private static IAuthService _auth;
        private static ILoginHttp _loginHttp;

        static UserAfterLogin()
        {
            Init();

            OnLogin?.Invoke(new(), true);
        }

        private static void Init()
        {
            var db = Shared.Service.AppServiceProvider.GetService<IAccessDataBaseAoT>();
            var auth = Shared.Service.AppServiceProvider.GetService<IAuthService>();
            var loginHttp = Shared.Service.AppServiceProvider.GetService<ILoginHttp>();
            if (db is not null)
            {
                _db ??= db;
            }
            if (auth is not null)
            {
                _auth ??= auth;
            }
            if (loginHttp is not null)
            {
                _loginHttp ??= loginHttp;
            }
        }

        private static bool _tryToLogin = true;

        public static async Task SetLoginUser(User token)
        {
            try
            {
                Init();
                ArgumentNullException.ThrowIfNull(token);
                await _auth.SaveTokensAsync(token.AccessToken, token.RefreshToken);

                var (user, expires) = DataBase.Helper.ReadToken.GetUserFromTokenClient(token.AccessToken);
                if (expires < _db.TimeService.UtcNow())
                {
                    throw new SecurityTokenExpiredException($"Token wygasł (ValidTo: {expires:u}).");
                }
                User = user;
                Expires = expires;
                IsLogin = true;

                OnLogin?.Invoke(User, IsLogin);
                _tryToLogin = true;
            }
            catch (Microsoft.IdentityModel.Tokens.SecurityTokenException)
            {
                if (_tryToLogin)
                {
                    _tryToLogin = false;
                    var newToken = await _loginHttp.RefreshToken(User.RefreshToken);
                    await SetLoginUser(newToken);
                }
                else
                {
                    await RemoveLoginUser();
                }
            }
            catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
            {
            }
            catch (ArgumentException ex)
            {
                MainThread.BeginInvokeOnMainThread(async () =>
                {
                    await Toast.Make(ex.Message, CommunityToolkit.Maui.Core.ToastDuration.Long).Show();
                });
                _db.SaveLogExtension(ex);
            }
            catch (Exception ex)
            {
                MainThread.BeginInvokeOnMainThread(async () =>
                {
                    await Toast.Make(ex.Message, CommunityToolkit.Maui.Core.ToastDuration.Long).Show();
                });
                _db.SaveLogExtension(ex);
            }
        }

        public static async Task SetLoginUser()
        {
            try
            {
                Init();
                var refreshToken = await _auth.GetRefreshTokenAsync();
                var accessToken = await _auth.GetAccessTokenAsync();
                User user = new();
                if (!string.IsNullOrWhiteSpace(accessToken))
                {
                    (user, var expires) = DataBase.Helper.ReadToken.GetUserFromTokenClient(accessToken);
                }
                if (!string.IsNullOrWhiteSpace(refreshToken.Value))
                {
                    if (refreshToken.ExpireDate > _db.TimeService.UtcNow().Ticks)
                    {
                        user.RefreshToken = refreshToken;
                        await SetLoginUser(user);
                    }
                    else
                    {
                        user = await _loginHttp.RefreshToken(refreshToken);
                        await SetLoginUser(user);
                    }
                }
            }
            catch (Exception ex)
            {
                MainThread.BeginInvokeOnMainThread(async () =>
                {
                    await Toast.Make(ex.Message, CommunityToolkit.Maui.Core.ToastDuration.Long).Show();
                });
                _db.SaveLogExtension(ex);
            }
        }



        public static async Task RemoveLoginUser()
        {
            Init();
            var token = await _auth.GetRefreshTokenAsync();
            var result = await _loginHttp.Out(token);
            if (result.IsSuccessStatusCode)
            {
                Expires = new();
                IsLogin = false;
                User = new();
                _auth.ClearTokens();
                OnLogin?.Invoke(User, IsLogin);
            }
            else
            {
                MainThread.BeginInvokeOnMainThread(async () =>
                {
                    await Toast.Make("Nie udało się wylogować", CommunityToolkit.Maui.Core.ToastDuration.Long).Show();
                });
            }
        }
    }
}
