using Microsoft.Extensions.Configuration;

using Shared.Data.ServerHttpClients;

namespace Shared.Service
{
    public static class SharedHttpClients
    {
        public static IServiceCollection AddMyServiceHttpClients(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddHttpClient(MyHttpClientsType.Szarotka, client =>
            {
                string urlSzarotka = "";

#if RELEASETEST
                urlSzarotka = configuration[$"HttpClients:{MyHttpClientsType.SzarotkaTest}"];
#else
                urlSzarotka = configuration[$"HttpClients:{MyHttpClientsType.Szarotka}"];
#endif

#if DEBUG
#if ANDROID
                urlSzarotka = configuration[$"HttpClients:{MyHttpClientsType.SzarotkaDebugAndorid}"];
#endif
#if WINDOWS
                urlSzarotka = configuration[$"HttpClients:{MyHttpClientsType.SzarotkaDebugWin}"];
#endif
#endif
                if (!urlSzarotka.Contains("serwer-aot"))
                {
                    // LOKALNIE: używamy bezpiecznego HTTP/1.1 (brak błędów o braku TLS)
                    client.DefaultRequestVersion = System.Net.HttpVersion.Version11;
                    client.DefaultVersionPolicy = HttpVersionPolicy.RequestVersionExact;
                }
                else
                {
                    // W CHMURZE (Google Cloud Run): Włączamy pełne, szybkie HTTP/2 end-to-end
                    client.DefaultRequestVersion = System.Net.HttpVersion.Version20;
                    client.DefaultVersionPolicy = HttpVersionPolicy.RequestVersionExact;
                }

                client.BaseAddress = new Uri(urlSzarotka);
                client.DefaultRequestHeaders.Add("Accept", "application/json");
            }).AddHttpMessageHandler<AuthHeaderHandler>();

            services.AddHttpClient(MyHttpClientsType.GoogleRoutes, client =>
            {
                string urlGoogleMaps = configuration[$"HttpClients:{MyHttpClientsType.GoogleRoutes}"];
                client.BaseAddress = new Uri(urlGoogleMaps);
                client.DefaultRequestHeaders.Add("Accept", "application/json");
            });
            services.AddHttpClient(MyHttpClientsType.GoogleApis, client =>
            {
                string urlGoogleMaps = configuration[$"HttpClients:{MyHttpClientsType.GoogleApis}"];
                client.BaseAddress = new Uri(urlGoogleMaps);
                client.DefaultRequestHeaders.Add("Accept", "application/json");
            });
            return services;
        }
    }

    public static class MyHttpClientsType
    {
        public static string Szarotka => "szarotka";
        public static string SzarotkaTest => "szarotkaTest";
        internal static string SzarotkaDebugWin => "szarotkaDebugWin";
        internal static string SzarotkaDebugAndorid => "szarotkaDebugAndorid";
        public static string GoogleRoutes => "googleRoutes";
        public static string GoogleApis => "googleApis";

    }
}
