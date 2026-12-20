using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NEXORA;

public partial class MainWindow : Window
{
    private readonly List<BrowserTab> _tabs = [];
    private readonly string _settingsDirectory =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NEXORA");
    private CoreWebView2Environment? _environment;
    private BrowserTab? _activeTab;
    private BrowserSettings _settings = new();
    private bool _uiReady;
    private bool _isShuttingDown;

    private const string HomeHtml = """
<!doctype html>
<html lang="ru">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>NEXORA</title>
<style>
:root{color-scheme:dark;font-family:Segoe UI,Arial,sans-serif}
*{box-sizing:border-box}
body{margin:0;min-height:100vh;background:radial-gradient(ellipse at 50% 20%,#17283b 0%,#0d1420 48%,#090e16 100%);color:#eaf3ff;display:grid;place-items:center}
main{width:min(720px,90vw);text-align:center;margin-top:-5vh}
.logo{margin:auto auto 22px;width:72px;height:72px;border-radius:22px;background:#49d7f2;color:#06131a;display:grid;place-items:center;font-size:42px;font-weight:800;box-shadow:0 12px 50px #49d7f233}
h1{font-size:38px;letter-spacing:7px;margin:0;font-weight:750}
p{color:#8fa3ba;font-size:14px;margin:12px 0 28px}
form{height:58px;display:flex;align-items:center;padding:6px 8px 6px 18px;border:1px solid #2a4057;border-radius:16px;background:#162334;box-shadow:0 18px 60px #0005}
input{flex:1;min-width:0;background:transparent;border:0;outline:0;color:#eaf3ff;font-size:15px}
button{height:44px;padding:0 20px;border:0;border-radius:11px;background:#49d7f2;color:#06131a;font-weight:700;cursor:pointer}
.links{display:flex;justify-content:center;gap:12px;margin-top:24px;flex-wrap:wrap}
a{color:#9bb4cc;text-decoration:none;border:1px solid #26374d;background:#111c2a;padding:10px 15px;border-radius:10px;font-size:12px}
a:hover{border-color:#49d7f2;color:#eaf3ff}
small{display:block;color:#60758b;margin-top:54px;font-size:11px}
</style>
</head>
<body>
<main>
<div class="logo">N</div>
<h1>NEXORA</h1>
<p>Твой быстрый доступ к интернету</p>
<form onsubmit="event.preventDefault();const q=document.getElementById('q').value.trim();if(q)location.href='https://www.bing.com/search?q='+encodeURIComponent(q)">
<input id="q" autofocus autocomplete="off" placeholder="Поиск или адрес сайта">
<button type="submit">Найти</button>
</form>
<div class="links">
<a href="https://www.youtube.com">YouTube</a>
<a href="https://www.wikipedia.org">Wikipedia</a>
<a href="https://github.com">GitHub</a>
<a href="https://www.google.com">Google</a>
</div>
<small>NEBULA ENGINE • LIGHT DESKTOP BROWSER</small>
</main>
</body>
</html>
""";

    public MainWindow()
    {
        InitializeComponent();
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_settingsDirectory);
            LoadSettings();
            ThemeSelector.SelectedIndex = ThemeToIndex(_settings.Theme);
            GameModeToggle.IsChecked = _settings.GameMode;
            ApplyTheme(_settings.Theme);
            UpdateModeLabel();

            var userDataFolder = Path.Combine(_settingsDirectory, "Profile");
            Directory.CreateDirectory(userDataFolder);

            var environmentOptions = new CoreWebView2EnvironmentOptions();
            _environment = await CoreWebView2Environment.CreateAsync(
                browserExecutableFolder: null,
                userDataFolder: userDataFolder,
                options: environmentOptions);

            _uiReady = true;
            NewTab();
            SetStatus("NEXORA готова");
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "Не удалось запустить веб-движок WebView2.\n\nУстановите Microsoft Edge WebView2 Runtime и запустите NEXORA снова.\n\n" + ex.Message,
                "NEXORA — ошибка запуска",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Close();
        }
    }

    private void LoadSettings()
    {
        try
        {
            var path = Path.Combine(_settingsDirectory, "settings.json");
            if (File.Exists(path))
            {
                _settings = JsonSerializer.Deserialize<BrowserSettings>(File.ReadAllText(path)) ?? new BrowserSettings();
            }
        }
        catch
        {
            _settings = new BrowserSettings();
        }
    }

    private void SaveSettings()
    {
        try
        {
            Directory.CreateDirectory(_settingsDirectory);
            _settings.Theme = GetSelectedTheme();
            _settings.GameMode = GameModeToggle.IsChecked == true;
            var path = Path.Combine(_settingsDirectory, "settings.json");
            File.WriteAllText(path, JsonSerializer.Serialize(_settings, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // Settings are optional; a write failure must not prevent the browser from closing.
        }
    }

    private static int ThemeToIndex(string theme) => theme switch
    {
        "Inferno" => 1,
        "Violet" => 2,
        _ => 0
    };

    private string GetSelectedTheme()
    {
        if (ThemeSelector.SelectedItem is ComboBoxItem item && item.Content is string theme)
            return theme;
        return "Nebula";
    }

    private void ApplyTheme(string theme)
    {
        var palette = theme switch
        {
            "Inferno" => new ThemePalette("#120D12", "#1B1119", "#2B1922", "#FF5364", "#1B080D", "#FFF0F2", "#B99AA4", "#49303B", "#3A222D"),
            "Violet" => new ThemePalette("#100D1B", "#19142A", "#251D3B", "#B78BFF", "#190D2B", "#F5EEFF", "#A99BC4", "#3B3152", "#302541"),
            _ => new ThemePalette("#0B0F17", "#111827", "#192334", "#49D7F2", "#06131A", "#EAF3FF", "#8FA3BA", "#26374D", "#22344A")
        };

        Resources["WindowBrush"] = Brush(palette.Window);
        Resources["SurfaceBrush"] = Brush(palette.Surface);
        Resources["CardBrush"] = Brush(palette.Card);
        Resources["AccentBrush"] = Brush(palette.Accent);
        Resources["AccentTextBrush"] = Brush(palette.AccentText);
        Resources["TextBrush"] = Brush(palette.Text);
        Resources["MutedBrush"] = Brush(palette.Muted);
        Resources["StrokeBrush"] = Brush(palette.Stroke);
        Resources["HoverBrush"] = Brush(palette.Hover);
    }

    private static SolidColorBrush Brush(string color) =>
        new((Color)ColorConverter.ConvertFromString(color)!);

    private void NewTab(string? address = null)
    {
        var tab = new BrowserTab
        {
            InitialAddress = string.IsNullOrWhiteSpace(address) ? "nexora://home" : address,
            HeaderText = new TextBlock
            {
                Text = "Новая вкладка",
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 142,
                TextTrimming = TextTrimming.CharacterEllipsis,
                FontSize = 12
            }
        };

        var header = new StackPanel { Orientation = Orientation.Horizontal };
        header.Children.Add(tab.HeaderText);

        var close = new Button
        {
            Content = "×",
            Tag = tab,
            Style = (Style)FindResource("TabCloseButtonStyle"),
            ToolTip = "Закрыть вкладку"
        };
        close.Click += TabCloseButton_Click;
        header.Children.Add(close);

        tab.Item = new TabItem { Header = header, Tag = tab };
        _tabs.Add(tab);
        Tabs.Items.Add(tab.Item);
        Tabs.SelectedItem = tab.Item;
    }

    private async void Tabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_uiReady || _isShuttingDown || !ReferenceEquals(e.Source, Tabs))
            return;

        await ActivateSelectedTabAsync();
    }

    private async Task ActivateSelectedTabAsync()
    {
        if (Tabs.SelectedItem is not TabItem item || item.Tag is not BrowserTab tab || _environment is null)
            return;

        try
        {
            var previous = _activeTab;
            if (previous is not null && previous != tab && previous.View is not null)
            {
                BrowserHost.Content = null;
                previous.View.Visibility = Visibility.Collapsed;

                if (GameModeToggle.IsChecked == true && previous.View.CoreWebView2 is not null)
                {
                    try
                    {
                        await previous.View.CoreWebView2.TrySuspendAsync();
                    }
                    catch
                    {
                        // Suspension is best-effort; the tab remains usable.
                    }
                }
            }

            if (tab.View is null)
            {
                tab.View = new WebView2
                {
                    DefaultBackgroundColor = System.Drawing.Color.White,
                    Visibility = Visibility.Visible
                };

                BrowserHost.Content = tab.View;
                await tab.View.EnsureCoreWebView2Async(_environment);
                ConfigureWebView(tab);
                tab.IsInitialized = true;

                if (tab.InitialAddress == "nexora://home")
                {
                    tab.View.CoreWebView2.NavigateToString(HomeHtml);
                    tab.IsHome = true;
                    AddressBox.Text = string.Empty;
                }
                else
                {
                    tab.View.CoreWebView2.Navigate(tab.InitialAddress);
                }
            }
            else
            {
                tab.View.Visibility = Visibility.Visible;
                BrowserHost.Content = tab.View;
            }

            if (!ReferenceEquals(Tabs.SelectedItem, tab.Item))
                return;

            _activeTab = tab;
            if (tab.IsSuspended)
                tab.IsSuspended = false;

            if (tab.IsHome)
                AddressBox.Text = string.Empty;
            else if (tab.View.CoreWebView2 is not null)
                AddressBox.Text = tab.View.CoreWebView2.Source;

            UpdateNavigationButtons();
            UpdateModeLabel();
        }
        catch (Exception ex)
        {
            SetStatus("Не удалось открыть вкладку: " + ex.Message);
        }
    }

    private void ConfigureWebView(BrowserTab tab)
    {
        if (tab.View?.CoreWebView2 is not CoreWebView2 core)
            return;

        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsZoomControlEnabled = true;
        core.Settings.AreDefaultContextMenusEnabled = true;
        core.Settings.IsPasswordAutosaveEnabled = true;
        core.Settings.IsGeneralAutofillEnabled = true;

        core.NavigationStarting += (_, args) =>
        {
            tab.IsHome = false;
            if (ReferenceEquals(_activeTab, tab) || ReferenceEquals(Tabs.SelectedItem, tab.Item))
            {
                AddressBox.Text = args.Uri;
                SetStatus("Загрузка…");
            }
        };

        core.NavigationCompleted += (_, args) =>
        {
            if (ReferenceEquals(Tabs.SelectedItem, tab.Item))
            {
                if (!tab.IsHome)
                    AddressBox.Text = core.Source;
                UpdateNavigationButtons();
                SetStatus(args.IsSuccess ? "Готово" : "Не удалось загрузить страницу");
            }
        };

        core.DocumentTitleChanged += (_, _) => UpdateTabTitle(tab);

        core.NewWindowRequested += (_, args) =>
        {
            args.Handled = true;
            if (!string.IsNullOrWhiteSpace(args.Uri))
                Dispatcher.Invoke(() => NewTab(args.Uri));
        };

        core.ProcessFailed += (_, _) =>
        {
            if (ReferenceEquals(Tabs.SelectedItem, tab.Item))
                SetStatus("Веб-процесс завершился. Попробуйте обновить страницу.");
        };

        UpdateTabTitle(tab);
    }

    private void UpdateTabTitle(BrowserTab tab)
    {
        if (tab.View?.CoreWebView2 is null)
            return;

        var title = tab.View.CoreWebView2.DocumentTitle;
        if (string.IsNullOrWhiteSpace(title))
            title = tab.IsHome ? "Новая вкладка" : "Загрузка…";

        tab.HeaderText.Text = title;
        tab.Item.ToolTip = title;
    }

    private async void TabCloseButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: BrowserTab tab })
            await CloseTabAsync(tab);
    }

    private async Task CloseTabAsync(BrowserTab tab)
    {
        var wasActive = ReferenceEquals(Tabs.SelectedItem, tab.Item);
        if (wasActive)
        {
            BrowserHost.Content = null;
            _activeTab = null;
        }

        Tabs.Items.Remove(tab.Item);
        _tabs.Remove(tab);

        if (tab.View is not null)
        {
            try
            {
                tab.View.Dispose();
            }
            catch
            {
                // A failed native cleanup must not prevent closing the tab.
            }
            tab.View = null;
        }

        if (_tabs.Count == 0)
            NewTab();
        else if (wasActive)
            Tabs.SelectedItem = _tabs[^1].Item;

        await Task.CompletedTask;
        UpdateNavigationButtons();
    }

    private BrowserTab? CurrentTab =>
        Tabs.SelectedItem is TabItem item && item.Tag is BrowserTab tab ? tab : null;

    private CoreWebView2? CurrentCore => CurrentTab?.View?.CoreWebView2;

    private void NavigateFromAddress()
    {
        var tab = CurrentTab;
        var core = CurrentCore;
        var input = AddressBox.Text.Trim();

        if (tab is null || core is null || input.Length == 0)
            return;

        var destination = ResolveAddress(input);
        tab.IsHome = false;
        core.Navigate(destination);
        AddressBox.Text = destination;
        SetStatus("Переход…");
    }

    private static string ResolveAddress(string input)
    {
        if (Uri.TryCreate(input, UriKind.Absolute, out var absolute) &&
            (absolute.Scheme == Uri.UriSchemeHttp ||
             absolute.Scheme == Uri.UriSchemeHttps ||
             absolute.Scheme == Uri.UriSchemeFile))
        {
            return absolute.AbsoluteUri;
        }

        var looksLikeHost = !input.Contains(' ') &&
                            (input.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
                             input.Contains('.') ||
                             input.StartsWith("127.0.0.1", StringComparison.OrdinalIgnoreCase));

        if (looksLikeHost)
            return "https://" + input;

        return "https://www.bing.com/search?q=" + Uri.EscapeDataString(input);
    }

    private async void HomeButton_Click(object sender, RoutedEventArgs e)
    {
        var tab = CurrentTab;
        var core = CurrentCore;
        if (tab is null || core is null)
            return;

        tab.IsHome = true;
        AddressBox.Text = string.Empty;
        core.NavigateToString(HomeHtml);
        UpdateTabTitle(tab);
        await Task.CompletedTask;
    }

    private void BackButton_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentCore?.CanGoBack == true)
            CurrentCore.GoBack();
    }

    private void ForwardButton_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentCore?.CanGoForward == true)
            CurrentCore.GoForward();
    }

    private void ReloadButton_Click(object sender, RoutedEventArgs e)
    {
        CurrentCore?.Reload();
    }

    private void GoButton_Click(object sender, RoutedEventArgs e) => NavigateFromAddress();

    private void AddressBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            NavigateFromAddress();
            e.Handled = true;
        }
    }

    private void UpdateNavigationButtons()
    {
        BackButtonEnabled = CurrentCore?.CanGoBack == true;
        ForwardButton.IsEnabled = CurrentCore?.CanGoForward == true;
    }

    private bool BackButtonEnabled
    {
        set
        {
            if (FindName("BackButton") is Button button)
                button.IsEnabled = value;
        }
    }

    private void GameModeToggle_StateChanged(object sender, RoutedEventArgs e)
    {
        if (!_uiReady)
            return;

        UpdateModeLabel();
        SaveSettings();

        if (GameModeToggle.IsChecked == true)
            _ = SuspendInactiveTabsAsync();
    }

    private async Task SuspendInactiveTabsAsync()
    {
        foreach (var tab in _tabs)
        {
            if (ReferenceEquals(tab, _activeTab) || tab.View?.CoreWebView2 is null)
                continue;

            tab.View.Visibility = Visibility.Collapsed;
            try
            {
                tab.IsSuspended = await tab.View.CoreWebView2.TrySuspendAsync();
            }
            catch
            {
                tab.IsSuspended = false;
            }
        }

        SetStatus("Game Mode включён: фоновые вкладки приостановлены");
    }

    private void UpdateModeLabel()
    {
        var gameMode = GameModeToggle.IsChecked == true;
        ModeText.Text = gameMode
            ? "NEXORA • GAME MODE АКТИВЕН"
            : "NEXORA • Обычный режим";
    }

    private void ThemeSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_uiReady)
            return;

        var theme = GetSelectedTheme();
        ApplyTheme(theme);
        SaveSettings();
        SetStatus("Тема: " + theme);
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.T:
                    NewTab();
                    e.Handled = true;
                    return;
                case Key.W:
                    if (CurrentTab is not null)
                        _ = CloseTabAsync(CurrentTab);
                    e.Handled = true;
                    return;
                case Key.L:
                    AddressBox.Focus();
                    AddressBox.SelectAll();
                    e.Handled = true;
                    return;
            }
        }

        if (e.Key == Key.F5)
        {
            CurrentCore?.Reload();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            CurrentCore?.Stop();
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left)
            return;

        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }

        try
        {
            DragMove();
        }
        catch
        {
            // Ignore drag interruptions caused by window state changes.
        }
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;

    private void MaximizeButton_Click(object sender, RoutedEventArgs e) =>
        ToggleMaximize();

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;

        MaximizeButton.Content = WindowState == WindowState.Maximized ? "❐" : "□";
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void NewTabButton_Click(object sender, RoutedEventArgs e) => NewTab();

    private void SetStatus(string message) => StatusText.Text = message;

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        _isShuttingDown = true;
        SaveSettings();

        foreach (var tab in _tabs)
        {
            try
            {
                tab.View?.Dispose();
            }
            catch
            {
                // Continue shutting down even if one WebView fails to release.
            }
        }
    }

    private sealed class BrowserTab
    {
        public TabItem Item { get; set; } = null!;
        public TextBlock HeaderText { get; set; } = null!;
        public WebView2? View { get; set; }
        public string InitialAddress { get; set; } = "nexora://home";
        public bool IsInitialized { get; set; }
        public bool IsHome { get; set; }
        public bool IsSuspended { get; set; }
    }

    private sealed class BrowserSettings
    {
        public string Theme { get; set; } = "Nebula";
        public bool GameMode { get; set; }
    }

    private sealed record ThemePalette(
        string Window,
        string Surface,
        string Card,
        string Accent,
        string AccentText,
        string Text,
        string Muted,
        string Stroke,
        string Hover);
}
