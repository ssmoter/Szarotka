using SzarotkaNET10.Service;

namespace SzarotkaNET10
{
    public partial class App : Application
    {
        // This definition works even for views injected into App constructor.
        public static IServiceProvider Services => Shared.Service.AppServiceProvider.Current;
        public App()
        {
            var theme = (AppTheme)Preferences.Get("Theme", 0);
            UserAppTheme = theme;

            //MudBlazorTheme.SetCurrentTheme(theme);

            //RequestedThemeChanged += MudBlazorTheme.Current_RequestedThemeChanged;

            InitializeComponent();
            RoutingCollectionExtensions.AddRoutings();
        }

        protected override Window CreateWindow(IActivationState? activationState)
        {
            var window = new Window(new AppShell());

#if RELEASETEST
    window.Created += (s, e) =>
    {
        var testOverlay = new TestBannerOverlay(window, "RELEASETEST");
        window.AddOverlay(testOverlay);
    };

#elif DEBUG
            window.Created += (s, e) =>
            {
                var testOverlay = new TestBannerOverlay(window, "DEBUG");
                window.AddOverlay(testOverlay);
            };
#endif
            return window;
        }
    }











    public class TestBannerOverlay : WindowOverlay
    {
        public TestBannerOverlay(IWindow window, string text) : base(window)
        {
            // Dodajemy element rysujący do nakładki
            AddWindowElement(new TestLabelElement(text));
        }

        private class TestLabelElement : IWindowOverlayElement
        {
            public TestLabelElement(string text)
            {
                _text = text;
            }
            string _text = "TRYB TESTOWY";
            public void Draw(ICanvas canvas, RectF dirtyRect)
            {
                canvas.SaveState();

                // Ustawienia czcionki i koloru napisu
                canvas.FontColor = Colors.OrangeRed.WithAlpha(0.85f);
                canvas.FontSize = 14;
                canvas.Font = Microsoft.Maui.Graphics.Font.DefaultBold;

                // Rysujemy sam napis w obszarze całego okna (dirtyRect)
                // Margines od prawej (20) i od góry (45, aby ominąć pasek statusu/notcha)
                var textArea = new RectF(0, 45, dirtyRect.Width - 20, 30);

                canvas.DrawString(
                    _text,
                    textArea,
                    HorizontalAlignment.Right,
                    VerticalAlignment.Top);

                canvas.RestoreState();
            }

            // Zwracamy false, aby nakładka NIE blokowała kliknięć w przyciski pod napisem
            public bool Contains(Point point) => false;
        }
    }
}
