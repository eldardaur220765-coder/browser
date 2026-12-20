using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using NEXORA.Models;
using NEXORA.Services;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace NEXORA;

public partial class MainWindow : Window
{
    private readonly List<BrowserTab> _tabs = [];
    private readonly ObservableCollection<DownloadEntry> _downloads = [];
    private readonly string _appDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NEXORA");
    private readonly string _downloadsDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "NEXORA");
    private readonly BrowserDataStore _dataStore;
    private readonly TrackerProtection _trackerProtection = new();
    private readonly DispatcherTimer _memoryTimer = new() { Interval = TimeSpan.FromSeconds(30) };

    private BrowserState _state = new();
    private CoreWebView2Environment? _environment;
    private BrowserTab? _activeTab;
    private Action? _panelAction;
    private TextBlock? _protectionCountText;
    private PanelKind _panelKind;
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
main{width:min(760px,90vw);text-align:center;margin:auto;padding:45px 0}
.logo{margin:auto auto 22px;width:72px;height:72px;border-radius:22px;background:#49d7f2;color:#06131a;display:grid;place-items:center;font-size:42px;font-weight:800;box-shadow:0 12px 50px #49d7f233}
h1{font-size:38px;letter-spacing:7px;margin:0;font-weight:750}
p{color:#8fa3ba;font-size:14px;margin:12px 0 28px}
form{height:58px;display:flex;align-items:center;padding:6px 8px 6px 18px;border:1px solid #2a4057;border-radius:16px;background:#162334;box-shadow:0 18px 60px #0005}
input{flex:1;min-width:0;background:transparent;border:0;outline:0;color:#eaf3ff;font-size:15px}
button{height:44px;padding:0 20px;border:0;border-radius:11px;background:#49d7f2;color:#06131a;font-weight:700;cursor:pointer}
.links{display:flex;justify-content:center;gap:12px;margin-top:24px;flex-wrap:wrap}
a{color:#9bb4cc;text-decoration:none;border:1px solid #26374d;background:#111c2a;padding:10px 15px;border-radius:10px;font-size:12px}
a:hover{border-color:#49d7f2;color:#eaf3ff}
small{display:block;color:#60758b;margin-top:54px;font-size:11px;letter-spacing:1px}
</style>
</head>
<body>
<main>
<div class="logo">N</div>
<h1>NEXORA</h1>
<p>Пространство для быстрого и спокойного веб-сёрфинга</p>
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
<small>PRIVATE BY DESIGN · MEMORY SAVER · TRACKER PROTECTION</small>
</main>
</body>
</html>
""";

    public MainWindow()
    {
        InitializeComponent();
        _dataStore = new BrowserDataStore(Path.Combine(_appDirectory, "browser-state.json"));
        _trackerProtection.CountChanged += count =>
        {
            _ = Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_protectionCountText is not null)
                    _protectionCountText.Text = $"{_trackerProtection.BlockedCount:N0} запросов к известным трекерам заблокировано за этот сеанс.";
            }));
        };
        _memoryTimer.Tick += MemoryTimer_Tick;
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_appDirectory);
            Directory.CreateDirectory(_downloadsDirectory);
            _state = _dataStore.Load();
            _state.Settings ??= new BrowserSettings();
            _state.Bookmarks ??= [];
            _state.History ??= [];
            _state.OpenTabs ??= [];
            MigrateLegacySettings();

            _trackerProtection.Enabled = _state.Settings.TrackerProtection;
            ThemeSelector.SelectedIndex = ThemeToIndex(_state.Settings.Theme);
            GameModeToggle.IsChecked = _state.Settings.GameMode;
            ApplyTheme(_state.Settings.Theme);
            UpdateModeLabel();

            var userDataFolder = Path.Combine(_appDirectory, "Profile");
            Directory.CreateDirectory(userDataFolder);
            var environmentOptions = new CoreWebView2EnvironmentOptions
            {
                EnableTrackingPrevention = true
            };
            _environment = await CoreWebView2Environment.CreateAsync(
                browserExecutableFolder: null,
                userDataFolder: userDataFolder,
                options: environmentOptions);

            _uiReady = true;
            if (_state.Settings.RestoreSession && _state.OpenTabs.Count > 0)
            {
                foreach (var url in _state.OpenTabs.Where(IsWebUrl).Take(12))
                    NewTab(url, select: false);
                if (Tabs.Items.Count > 0)
                    Tabs.SelectedItem = Tabs.Items[Tabs.Items.Count - 1];
            }

            if (_tabs.Count == 0)
                NewTab();

            _memoryTimer.Start();
            SetStatus("NEXORA готова");
            UpdateBookmarkButtonState();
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

    private void MigrateLegacySettings()
    {
        var legacyPath = Path.Combine(_appDirectory, "settings.json");
        if (File.Exists(Path.Combine(_appDirectory, "browser-state.json")) || !File.Exists(legacyPath))
            return;

        try
        {
            var legacy = JsonSerializer.Deserialize<BrowserSettings>(File.ReadAllText(legacyPath));
            if (legacy is not null)
                _state.Settings = legacy;
        }
        catch
        {
            // A damaged legacy settings file is ignored; the new defaults remain valid.
        }
    }

    private void SaveState()
    {
        if (!_uiReady)
            return;

        _state.Settings.Theme = GetSelectedTheme();
        _state.Settings.GameMode = GameModeToggle.IsChecked == true;
        _state.OpenTabs = _state.Settings.RestoreSession
            ? _tabs.Select(GetTabUrl).Where(IsWebUrl).Distinct(StringComparer.OrdinalIgnoreCase).Take(12).ToList()
            : [];

        try
        {
            _dataStore.Save(_state);
        }
        catch (Exception ex)
        {
            SetStatus("Не удалось сохранить данные браузера: " + ex.Message);
        }
    }

    private static bool IsWebUrl(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    private string GetTabUrl(BrowserTab tab)
    {
        var source = tab.View?.CoreWebView2?.Source;
        if (IsWebUrl(source))
            return source!;
        return IsWebUrl(tab.InitialAddress) ? tab.InitialAddress : "";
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

    private void NewTab(string? address = null, bool select = true)
    {
        var tab = new BrowserTab
        {
            InitialAddress = string.IsNullOrWhiteSpace(address) ? "nexora://home" : address,
            LastActiveUtc = DateTime.UtcNow,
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
        if (select)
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
                previous.LastActiveUtc = DateTime.UtcNow;
                BrowserHost.Content = null;
                previous.View.Visibility = Visibility.Collapsed;

                if (GameModeToggle.IsChecked == true)
                    await SuspendTabAsync(previous, force: true);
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
                    AddressBox.Text = "";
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
                if (tab.IsSleeping)
                {
                    tab.View.CoreWebView2?.Resume();
                    tab.IsSleeping = false;
                }
            }

            if (!ReferenceEquals(Tabs.SelectedItem, tab.Item))
                return;

            _activeTab = tab;
            tab.LastActiveUtc = DateTime.UtcNow;

            if (tab.IsHome)
                AddressBox.Text = "";
            else if (tab.View.CoreWebView2 is not null)
                AddressBox.Text = tab.View.CoreWebView2.Source;

            UpdateNavigationButtons();
            UpdateModeLabel();
            UpdateBookmarkButtonState();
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
        core.Profile.DefaultDownloadFolderPath = _downloadsDirectory;
        core.Profile.PreferredTrackingPreventionLevel = _state.Settings.TrackerProtection
            ? CoreWebView2TrackingPreventionLevel.Balanced
            : CoreWebView2TrackingPreventionLevel.None;

        _trackerProtection.Attach(core);
        core.DownloadStarting += (_, args) => HandleDownloadStarting(args);

        core.NavigationStarting += (_, args) =>
        {
            if (Uri.TryCreate(args.Uri, UriKind.Absolute, out var navigationUri))
            {
                if (navigationUri.Scheme is not ("http" or "https" or "file"))
                {
                    args.Cancel = true;
                    SetStatus("NEXORA остановила неподдерживаемый тип ссылки");
                    return;
                }
            }

            tab.IsHome = false;
            if (ReferenceEquals(_activeTab, tab) || ReferenceEquals(Tabs.SelectedItem, tab.Item))
            {
                AddressBox.Text = args.Uri;
                SetStatus("Загрузка…");
            }
        };

        core.NavigationCompleted += (_, args) =>
        {
            if (args.IsSuccess && IsWebUrl(core.Source))
                AddHistory(core.Source, core.DocumentTitle);

            if (ReferenceEquals(Tabs.SelectedItem, tab.Item))
            {
                if (!tab.IsHome)
                    AddressBox.Text = core.Source;
                UpdateNavigationButtons();
                UpdateBookmarkButtonState();
                SetStatus(args.IsSuccess ? "Готово" : "Не удалось загрузить страницу");
            }
        };

        core.DocumentTitleChanged += (_, _) => UpdateTabTitle(tab);

        core.NewWindowRequested += (_, args) =>
        {
            args.Handled = true;
            if (IsWebUrl(args.Uri))
                Dispatcher.Invoke(() => NewTab(args.Uri));
        };

        core.ProcessFailed += (_, _) =>
        {
            if (ReferenceEquals(Tabs.SelectedItem, tab.Item))
                SetStatus("Веб-процесс завершился. Попробуйте обновить страницу.");
        };

        UpdateTabTitle(tab);
    }

    private void AddHistory(string url, string? title)
    {
        if (!IsWebUrl(url))
            return;

        var now = DateTime.UtcNow;
        var last = _state.History.FirstOrDefault();
        if (last is not null &&
            last.Url.Equals(url, StringComparison.OrdinalIgnoreCase) &&
            now - last.VisitedAt < TimeSpan.FromSeconds(15))
            return;

        _state.History.RemoveAll(x => x.Url.Equals(url, StringComparison.OrdinalIgnoreCase));
        _state.History.Insert(0, new HistoryEntry
        {
            Url = url,
            Title = string.IsNullOrWhiteSpace(title) ? GetHost(url) : title,
            VisitedAt = now
        });

        if (_state.History.Count > 500)
            _state.History.RemoveRange(500, _state.History.Count - 500);

        SaveState();
        if (_panelKind == PanelKind.History)
            RenderHistoryPanel();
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
                // Continue closing other tabs even if a native view fails to dispose.
            }
            tab.View = null;
        }

        if (_tabs.Count == 0)
            NewTab();
        else if (wasActive)
            Tabs.SelectedItem = _tabs[^1].Item;

        SaveState();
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

        if (tab is null || input.Length == 0)
            return;

        var destination = ResolveAddress(input);
        tab.IsHome = false;

        if (core is null)
        {
            tab.InitialAddress = destination;
            _ = ActivateSelectedTabAsync();
            return;
        }

        core.Navigate(destination);
        AddressBox.Text = destination;
        SetStatus("Переход…");
    }

    private string ResolveAddress(string input)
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

        var encoded = Uri.EscapeDataString(input);
        return _state.Settings.SearchEngine switch
        {
            "Google" => "https://www.google.com/search?q=" + encoded,
            "DuckDuckGo" => "https://duckduckgo.com/?q=" + encoded,
            _ => "https://www.bing.com/search?q=" + encoded
        };
    }

    private void HomeButton_Click(object sender, RoutedEventArgs e)
    {
        var tab = CurrentTab;
        var core = CurrentCore;
        if (tab is null || core is null)
            return;

        tab.IsHome = true;
        AddressBox.Text = "";
        core.NavigateToString(HomeHtml);
        UpdateTabTitle(tab);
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

    private void ReloadButton_Click(object sender, RoutedEventArgs e) => CurrentCore?.Reload();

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
        BackButton.IsEnabled = CurrentCore?.CanGoBack == true;
        ForwardButton.IsEnabled = CurrentCore?.CanGoForward == true;
    }

    private void GameModeToggle_StateChanged(object sender, RoutedEventArgs e)
    {
        if (!_uiReady)
            return;

        _state.Settings.GameMode = GameModeToggle.IsChecked == true;
        UpdateModeLabel();
        SaveState();

        if (_state.Settings.GameMode)
            _ = SuspendInactiveTabsAsync(force: true);

        SetStatus(_state.Settings.GameMode
            ? "Game Mode: фоновые вкладки приостанавливаются"
            : "Обычный режим включён");
    }

    private async Task SuspendInactiveTabsAsync(bool force)
    {
        foreach (var tab in _tabs.ToList())
        {
            if (ReferenceEquals(tab, _activeTab) || tab.View?.CoreWebView2 is null || tab.IsSleeping)
                continue;

            await SuspendTabAsync(tab, force);
        }
    }

    private async Task SuspendTabAsync(BrowserTab tab, bool force)
    {
        if (ReferenceEquals(tab, _activeTab) || tab.View?.CoreWebView2 is null || tab.IsSleeping)
            return;

        try
        {
            if (!force)
            {
                var playingMedia = await tab.View.CoreWebView2.ExecuteScriptAsync(
                    "Array.from(document.querySelectorAll('audio,video')).some(x => !x.paused && !x.ended)");
                if (playingMedia == "true")
                    return;
                if (ReferenceEquals(tab, _activeTab))
                    return;
            }

            if (ReferenceEquals(tab, _activeTab))
                return;
            tab.View.Visibility = Visibility.Collapsed;
            tab.IsSleeping = await tab.View.CoreWebView2.TrySuspendAsync();
        }
        catch
        {
            tab.IsSleeping = false;
        }
    }

    private async void MemoryTimer_Tick(object? sender, EventArgs e)
    {
        if (!_uiReady || (!_state.Settings.MemorySaver && !_state.Settings.GameMode))
            return;

        foreach (var tab in _tabs.ToList())
        {
            if (ReferenceEquals(tab, _activeTab) || tab.View?.CoreWebView2 is null || tab.IsSleeping)
                continue;

            if (_state.Settings.GameMode ||
                DateTime.UtcNow - tab.LastActiveUtc >= TimeSpan.FromMinutes(2))
            {
                await SuspendTabAsync(tab, force: _state.Settings.GameMode);
            }
        }
    }

    private void UpdateModeLabel()
    {
        if (GameModeToggle.IsChecked == true)
            ModeText.Text = "NEXORA • GAME MODE";
        else if (_state.Settings.MemorySaver)
            ModeText.Text = "NEXORA • ЭКОНОМИЯ ПАМЯТИ";
        else
            ModeText.Text = "NEXORA • Обычный режим";
    }

    private void ThemeSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_uiReady)
            return;

        ApplyTheme(GetSelectedTheme());
        SaveState();
        SetStatus("Тема: " + GetSelectedTheme());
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
                case Key.D:
                    ToggleCurrentBookmark();
                    e.Handled = true;
                    return;
                case Key.H:
                    ShowPanel(PanelKind.History);
                    e.Handled = true;
                    return;
                case Key.J:
                    ShowPanel(PanelKind.Downloads);
                    e.Handled = true;
                    return;
                case Key.P:
                    CurrentCore?.ShowPrintUI();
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

    private void BookmarkButton_Click(object sender, RoutedEventArgs e) => ToggleCurrentBookmark();

    private void ToggleCurrentBookmark()
    {
        var url = CurrentCore?.Source;
        if (!IsWebUrl(url))
        {
            SetStatus("Сначала откройте страницу, которую хотите сохранить");
            return;
        }

        var existing = _state.Bookmarks.FirstOrDefault(x =>
            x.Url.Equals(url, StringComparison.OrdinalIgnoreCase));

        if (existing is not null)
        {
            _state.Bookmarks.Remove(existing);
            SetStatus("Закладка удалена");
        }
        else
        {
            var title = CurrentCore?.DocumentTitle;
            _state.Bookmarks.Insert(0, new BookmarkEntry
            {
                Title = string.IsNullOrWhiteSpace(title) ? GetHost(url!) : title,
                Url = url!,
                AddedAt = DateTime.UtcNow
            });
            SetStatus("Страница добавлена в закладки");
        }

        SaveState();
        UpdateBookmarkButtonState();
        if (_panelKind == PanelKind.Bookmarks)
            RenderBookmarksPanel();
    }

    private void UpdateBookmarkButtonState()
    {
        if (BookmarkButton is null)
            return;

        var url = CurrentCore?.Source;
        var saved = IsWebUrl(url) && _state.Bookmarks.Any(x =>
            x.Url.Equals(url, StringComparison.OrdinalIgnoreCase));
        BookmarkButton.Content = saved ? "★" : "☆";
        BookmarkButton.ToolTip = saved ? "Удалить из закладок (Ctrl+D)" : "Добавить в закладки (Ctrl+D)";
    }

    private void BookmarksButton_Click(object sender, RoutedEventArgs e) => ShowPanel(PanelKind.Bookmarks);
    private void HistoryButton_Click(object sender, RoutedEventArgs e) => ShowPanel(PanelKind.History);
    private void DownloadsButton_Click(object sender, RoutedEventArgs e) => ShowPanel(PanelKind.Downloads);
    private void PrivacyButton_Click(object sender, RoutedEventArgs e) => ShowPanel(PanelKind.Privacy);
    private void SettingsButton_Click(object sender, RoutedEventArgs e) => ShowPanel(PanelKind.Settings);

    private void ShowPanel(PanelKind kind)
    {
        _panelKind = kind;
        _protectionCountText = null;
        SidePanel.Visibility = Visibility.Visible;
        SidePanelColumn.Width = new GridLength(330);
        PanelContent.Children.Clear();
        PanelActionButton.Visibility = Visibility.Collapsed;
        _panelAction = null;

        switch (kind)
        {
            case PanelKind.Bookmarks:
                PanelTitle.Text = "Закладки";
                PanelActionButton.Content = "Добавить";
                PanelActionButton.Visibility = Visibility.Visible;
                _panelAction = ToggleCurrentBookmark;
                RenderBookmarksPanel();
                break;
            case PanelKind.History:
                PanelTitle.Text = "История";
                PanelActionButton.Content = "Очистить";
                PanelActionButton.Visibility = Visibility.Visible;
                _panelAction = ClearHistory;
                RenderHistoryPanel();
                break;
            case PanelKind.Downloads:
                PanelTitle.Text = "Загрузки";
                PanelActionButton.Content = "Папка";
                PanelActionButton.Visibility = Visibility.Visible;
                _panelAction = OpenDownloadsFolder;
                RenderDownloadsPanel();
                break;
            case PanelKind.Privacy:
                PanelTitle.Text = "Защита";
                RenderPrivacyPanel();
                break;
            case PanelKind.Settings:
                PanelTitle.Text = "NEXORA";
                RenderSettingsPanel();
                break;
        }
    }

    private void RenderBookmarksPanel()
    {
        PanelContent.Children.Clear();
        PanelFooter.Text = $"{_state.Bookmarks.Count} сохранённых страниц";

        if (_state.Bookmarks.Count == 0)
        {
            PanelContent.Children.Add(CreatePanelNote(
                "Здесь будут ваши закладки",
                "Нажмите ☆ на панели браузера или Ctrl+D, чтобы сохранить текущую страницу."));
            return;
        }

        foreach (var bookmark in _state.Bookmarks.ToList())
        {
            PanelContent.Children.Add(CreateLinkCard(
                bookmark.Title,
                bookmark.Url,
                () => NavigateTo(bookmark.Url),
                () =>
                {
                    _state.Bookmarks.Remove(bookmark);
                    SaveState();
                    RenderBookmarksPanel();
                    UpdateBookmarkButtonState();
                }));
        }
    }

    private void RenderHistoryPanel()
    {
        PanelContent.Children.Clear();
        PanelFooter.Text = $"Хранится до 500 последних посещений. Сейчас: {_state.History.Count}";

        if (_state.History.Count == 0)
        {
            PanelContent.Children.Add(CreatePanelNote("История пока пуста", "Посещённые сайты будут появляться здесь."));
            return;
        }

        foreach (var entry in _state.History.Take(100).ToList())
        {
            var subtitle = $"{GetHost(entry.Url)} · {entry.VisitedAt.ToLocalTime():dd.MM.yyyy HH:mm}";
            PanelContent.Children.Add(CreateLinkCard(
                entry.Title,
                subtitle,
                () => NavigateTo(entry.Url),
                () =>
                {
                    _state.History.Remove(entry);
                    SaveState();
                    RenderHistoryPanel();
                }));
        }
    }

    private void RenderDownloadsPanel()
    {
        PanelContent.Children.Clear();
        PanelFooter.Text = _downloadsDirectory;

        if (_downloads.Count == 0)
        {
            PanelContent.Children.Add(CreatePanelNote("Загрузок пока нет", "Файлы, которые вы скачаете, появятся в этом списке."));
            return;
        }

        foreach (var entry in _downloads)
        {
            var card = new Border
            {
                Background = (Brush)FindResource("CardBrush"),
                BorderBrush = (Brush)FindResource("StrokeBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(11),
                Margin = new Thickness(0, 0, 0, 9)
            };

            var stack = new StackPanel();
            var name = new TextBlock
            {
                Foreground = (Brush)FindResource("TextBrush"),
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap
            };
            name.SetBinding(TextBlock.TextProperty, new Binding(nameof(DownloadEntry.Name)) { Source = entry });
            stack.Children.Add(name);

            var status = new TextBlock
            {
                Foreground = (Brush)FindResource("MutedBrush"),
                FontSize = 10,
                Margin = new Thickness(0, 4, 0, 7)
            };
            status.SetBinding(TextBlock.TextProperty, new Binding(nameof(DownloadEntry.StatusText)) { Source = entry });
            stack.Children.Add(status);

            var progress = new ProgressBar
            {
                Minimum = 0,
                Maximum = 100,
                Height = 5,
                Margin = new Thickness(0, 0, 0, 9)
            };
            progress.SetBinding(ProgressBar.ValueProperty, new Binding(nameof(DownloadEntry.Progress)) { Source = entry });
            stack.Children.Add(progress);

            var actions = new WrapPanel();
            var pause = CreateSmallButton("Пауза", () => PauseDownload(entry));
            pause.SetBinding(IsEnabledProperty, new Binding(nameof(DownloadEntry.CanPause)) { Source = entry });
            actions.Children.Add(pause);

            var resume = CreateSmallButton("Продолжить", () => ResumeDownload(entry));
            resume.SetBinding(IsEnabledProperty, new Binding(nameof(DownloadEntry.CanResume)) { Source = entry });
            actions.Children.Add(resume);

            var open = CreateSmallButton("Открыть", () => OpenDownloadedFile(entry));
            open.SetBinding(IsEnabledProperty, new Binding(nameof(DownloadEntry.CanOpen)) { Source = entry });
            actions.Children.Add(open);

            var cancel = CreateSmallButton("Отменить", () => CancelDownload(entry));
            cancel.SetBinding(IsEnabledProperty, new Binding(nameof(DownloadEntry.CanCancel)) { Source = entry });
            actions.Children.Add(cancel);

            stack.Children.Add(actions);
            card.Child = stack;
            PanelContent.Children.Add(card);
        }
    }

    private void ApplyTrackerProtectionSetting()
    {
        _trackerProtection.Enabled = _state.Settings.TrackerProtection;
        var profile = _tabs.Select(x => x.View?.CoreWebView2?.Profile).FirstOrDefault(x => x is not null);
        if (profile is not null)
        {
            profile.PreferredTrackingPreventionLevel = _state.Settings.TrackerProtection
                ? CoreWebView2TrackingPreventionLevel.Balanced
                : CoreWebView2TrackingPreventionLevel.None;
        }
    }

    private void RenderPrivacyPanel()
    {
        PanelContent.Children.Clear();
        PanelFooter.Text = "Фильтр блокирует запросы к известным рекламным и аналитическим доменам. Это не заменяет антивирус.";

        var count = new TextBlock
        {
            Text = $"{_trackerProtection.BlockedCount:N0} запросов к известным трекерам заблокировано за этот сеанс.",
            Foreground = (Brush)FindResource("MutedBrush"),
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 5, 0, 0)
        };
        _protectionCountText = count;
        var protectionSummary = new StackPanel();
        protectionSummary.Children.Add(new TextBlock
        {
            Text = "NEXORA Shield",
            Foreground = (Brush)FindResource("TextBrush"),
            FontSize = 13,
            FontWeight = FontWeights.SemiBold
        });
        protectionSummary.Children.Add(count);
        PanelContent.Children.Add(CreatePanelCard(protectionSummary));

        var toggle = CreateSettingCheckBox(
            "Блокировать известные трекеры",
            _state.Settings.TrackerProtection,
            value =>
            {
                _state.Settings.TrackerProtection = value;
                ApplyTrackerProtectionSetting();
                SaveState();
                RenderPrivacyPanel();
            });
        PanelContent.Children.Add(toggle);

        PanelContent.Children.Add(CreatePanelNote(
            "Что фильтруется",
            "Известные адреса рекламных пикселей, счётчиков и аналитических скриптов. Фильтр действует на новые запросы страниц."));
        PanelContent.Children.Add(CreateActionButton("Очистить данные сайтов", ClearBrowsingDataAsync));
        PanelContent.Children.Add(CreateActionButton("Очистить только историю", ClearHistory));
    }

    private void RenderSettingsPanel()
    {
        PanelContent.Children.Clear();

        PanelContent.Children.Add(CreatePanelNote(
            "Производительность",
            GetMemorySummary()));
        PanelContent.Children.Add(CreateSettingCheckBox(
            "Автоматическая экономия памяти",
            _state.Settings.MemorySaver,
            value =>
            {
                _state.Settings.MemorySaver = value;
                UpdateModeLabel();
                SaveState();
                if (value)
                    _ = SuspendInactiveTabsAsync(force: false);
                RenderSettingsPanel();
            }));
        PanelContent.Children.Add(CreateSettingCheckBox(
            "Восстанавливать вкладки после запуска",
            _state.Settings.RestoreSession,
            value =>
            {
                _state.Settings.RestoreSession = value;
                SaveState();
            }));

        PanelContent.Children.Add(CreateSettingCheckBox(
            "Блокировать известные трекеры",
            _state.Settings.TrackerProtection,
            value =>
            {
                _state.Settings.TrackerProtection = value;
                ApplyTrackerProtectionSetting();
                SaveState();
            }));

        PanelContent.Children.Add(CreatePanelCaption("Поисковая система"));
        var search = new ComboBox
        {
            Height = 34,
            Margin = new Thickness(0, 2, 0, 12),
            Background = (Brush)FindResource("CardBrush"),
            Foreground = (Brush)FindResource("TextBrush"),
            BorderBrush = (Brush)FindResource("StrokeBrush"),
            Padding = new Thickness(7, 3, 7, 3)
        };
        foreach (var engine in new[] { "Bing", "Google", "DuckDuckGo" })
            search.Items.Add(engine);
        search.SelectedItem = _state.Settings.SearchEngine;
        search.SelectionChanged += (_, _) =>
        {
            if (search.SelectedItem is string engine)
            {
                _state.Settings.SearchEngine = engine;
                SaveState();
            }
        };
        PanelContent.Children.Add(search);

        PanelContent.Children.Add(CreatePanelCaption("Внешний вид"));
        var theme = new ComboBox
        {
            Height = 34,
            Margin = new Thickness(0, 2, 0, 12),
            Background = (Brush)FindResource("CardBrush"),
            Foreground = (Brush)FindResource("TextBrush"),
            BorderBrush = (Brush)FindResource("StrokeBrush"),
            Padding = new Thickness(7, 3, 7, 3)
        };
        foreach (var option in new[] { "Nebula", "Inferno", "Violet" })
            theme.Items.Add(option);
        theme.SelectedItem = GetSelectedTheme();
        theme.SelectionChanged += (_, _) =>
        {
            if (theme.SelectedItem is string selected)
            {
                ThemeSelector.SelectedIndex = ThemeToIndex(selected);
                ApplyTheme(selected);
                SaveState();
            }
        };
        PanelContent.Children.Add(theme);

        PanelContent.Children.Add(CreatePanelCaption("Сеанс"));
        PanelContent.Children.Add(CreateActionButton("Очистить данные сайтов", ClearBrowsingDataAsync));
        PanelContent.Children.Add(CreateActionButton("Открыть папку загрузок", OpenDownloadsFolder));
        PanelContent.Children.Add(CreateActionButton("Обновить показатели памяти", RenderSettingsPanel));

        PanelFooter.Text = $"NEXORA · WebView2 · {_downloads.Count} загрузок за сеанс";
    }

    private void RenderPerformancePanel()
    {
        RenderSettingsPanel();
    }

    private string GetMemorySummary()
    {
        long engineBytes = 0;
        var processCount = 0;

        try
        {
            if (_environment is not null)
            {
                var ids = _environment.GetProcessInfos()
                    .Select(x => x.ProcessId)
                    .Distinct()
                    .ToArray();

                foreach (var id in ids)
                {
                    try
                    {
                        using var process = Process.GetProcessById(id);
                        engineBytes += process.WorkingSet64;
                        processCount++;
                    }
                    catch
                    {
                        // A WebView process may exit while the snapshot is being collected.
                    }
                }
            }

            using var app = Process.GetCurrentProcess();
            return $"Приложение: {FormatBytes((ulong)Math.Max(0, app.WorkingSet64))}\n" +
                   $"Веб-процессы: {FormatBytes((ulong)Math.Max(0, engineBytes))} · {processCount} процессов\n" +
                   $"Вкладки: {_tabs.Count} · Спят: {_tabs.Count(x => x.IsSleeping)} · Активна: 1";
        }
        catch
        {
            return "Не удалось получить показатели памяти для этого сеанса.";
        }
    }

    private static string FormatBytes(ulong bytes)
    {
        string[] units = ["Б", "КБ", "МБ", "ГБ"];
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return $"{value:0.0} {units[unit]}";
    }

    private void NavigateTo(string url)
    {
        ClosePanel();
        if (!IsWebUrl(url))
            return;

        if (CurrentCore is null)
        {
            if (CurrentTab is not null)
            {
                CurrentTab.InitialAddress = url;
                CurrentTab.IsHome = false;
                _ = ActivateSelectedTabAsync();
            }
            else
            {
                NewTab(url);
            }
            return;
        }

        CurrentTab!.IsHome = false;
        CurrentCore.Navigate(url);
        AddressBox.Text = url;
    }

    private Border CreateLinkCard(string title, string subtitle, Action open, Action? remove = null)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var content = new StackPanel();
        content.Children.Add(new TextBlock
        {
            Text = title,
            Foreground = (Brush)FindResource("TextBrush"),
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap
        });
        content.Children.Add(new TextBlock
        {
            Text = subtitle,
            Foreground = (Brush)FindResource("MutedBrush"),
            FontSize = 10,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 4, 0, 0)
        });

        var openButton = new Button
        {
            Content = content,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Cursor = Cursors.Hand
        };
        openButton.Click += (_, _) => open();
        Grid.SetColumn(openButton, 0);
        grid.Children.Add(openButton);

        if (remove is not null)
        {
            var removeButton = CreateSmallButton("×", remove);
            removeButton.Width = 28;
            removeButton.Height = 28;
            removeButton.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(removeButton, 1);
            grid.Children.Add(removeButton);
        }

        return CreatePanelCard(grid);
    }

    private Border CreatePanelCard(UIElement child) => new()
    {
        Background = (Brush)FindResource("CardBrush"),
        BorderBrush = (Brush)FindResource("StrokeBrush"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(10),
        Padding = new Thickness(11),
        Margin = new Thickness(0, 0, 0, 9),
        Child = child
    };

    private UIElement CreatePanelNote(string title, string description)
    {
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = title,
            Foreground = (Brush)FindResource("TextBrush"),
            FontWeight = FontWeights.SemiBold,
            FontSize = 13
        });
        stack.Children.Add(new TextBlock
        {
            Text = description,
            Foreground = (Brush)FindResource("MutedBrush"),
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 5, 0, 0)
        });
        return CreatePanelCard(stack);
    }

    private TextBlock CreatePanelCaption(string text) => new()
    {
        Text = text,
        Foreground = (Brush)FindResource("MutedBrush"),
        FontSize = 10,
        FontWeight = FontWeights.SemiBold,
        Margin = new Thickness(2, 7, 0, 3)
    };

    private CheckBox CreateSettingCheckBox(string text, bool initial, Action<bool> changed)
    {
        var check = new CheckBox
        {
            Content = text,
            IsChecked = initial,
            Foreground = (Brush)FindResource("TextBrush"),
            FontSize = 12,
            Margin = new Thickness(2, 8, 2, 10),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        check.Checked += (_, _) => changed(true);
        check.Unchecked += (_, _) => changed(false);
        return check;
    }

    private Button CreateActionButton(string text, Action action)
    {
        var button = new Button
        {
            Content = text,
            Background = (Brush)FindResource("CardBrush"),
            Foreground = (Brush)FindResource("TextBrush"),
            BorderBrush = (Brush)FindResource("StrokeBrush"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(11, 9, 11, 9),
            Margin = new Thickness(0, 0, 0, 8),
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Cursor = Cursors.Hand
        };
        button.Click += (_, _) => action();
        return button;
    }

    private Button CreateSmallButton(string text, Action action)
    {
        var button = new Button
        {
            Content = text,
            Background = (Brush)FindResource("HoverBrush"),
            Foreground = (Brush)FindResource("TextBrush"),
            BorderBrush = (Brush)FindResource("StrokeBrush"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(7, 4, 7, 4),
            Margin = new Thickness(0, 0, 5, 0),
            FontSize = 10,
            Cursor = Cursors.Hand
        };
        button.Click += (_, _) => action();
        return button;
    }

    private void PanelActionButton_Click(object sender, RoutedEventArgs e) => _panelAction?.Invoke();
    private void ClosePanel_Click(object sender, RoutedEventArgs e) => ClosePanel();

    private void ClosePanel()
    {
        SidePanel.Visibility = Visibility.Collapsed;
        SidePanelColumn.Width = new GridLength(0);
        _panelAction = null;
    }

    private void ClearHistory()
    {
        if (MessageBox.Show("Удалить историю посещений NEXORA?", "Очистка истории",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        _state.History.Clear();
        SaveState();
        RenderHistoryPanel();
        SetStatus("История очищена");
    }

    private async void ClearBrowsingDataAsync()
    {
        var core = _tabs.Select(x => x.View?.CoreWebView2).FirstOrDefault(x => x is not null);
        if (core is null)
        {
            SetStatus("Нет активного профиля браузера");
            return;
        }

        if (MessageBox.Show(
                "Будут удалены cookies, кэш и данные сайтов. Некоторые сайты после этого попросят войти снова. Продолжить?",
                "Очистка данных сайтов",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        try
        {
            await core.Profile.ClearBrowsingDataAsync();
            _state.History.Clear();
            SaveState();
            SetStatus("Данные сайтов очищены");
            if (_panelKind == PanelKind.History)
                RenderHistoryPanel();
        }
        catch (Exception ex)
        {
            SetStatus("Не удалось очистить данные: " + ex.Message);
        }
    }

    private void HandleDownloadStarting(CoreWebView2DownloadStartingEventArgs args)
    {
        try
        {
            var operation = args.DownloadOperation;
            var suggested = Path.GetFileName(args.ResultFilePath);
            if (string.IsNullOrWhiteSpace(suggested))
                suggested = "download-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");

            args.ResultFilePath = GetUniqueDownloadPath(suggested);
            args.Handled = true;

            var entry = new DownloadEntry(operation, args.ResultFilePath);
            _downloads.Insert(0, entry);
            entry.Refresh();

            operation.BytesReceivedChanged += (_, _) =>
                Dispatcher.BeginInvoke(new Action(() => entry.Refresh()));
            operation.StateChanged += (_, _) =>
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    entry.Refresh();
                    SetStatus("Загрузка: " + entry.Name + " — " + entry.StatusText);
                }));

            SetStatus("Загрузка началась: " + entry.Name);
            if (_panelKind == PanelKind.Downloads)
                RenderDownloadsPanel();
        }
        catch (Exception ex)
        {
            args.Cancel = true;
            SetStatus("Не удалось начать загрузку: " + ex.Message);
        }
    }

    private string GetUniqueDownloadPath(string fileName)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(fileName.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray());
        if (string.IsNullOrWhiteSpace(safe))
            safe = "download";

        var name = Path.GetFileNameWithoutExtension(safe);
        var extension = Path.GetExtension(safe);
        var path = Path.Combine(_downloadsDirectory, safe);
        var index = 1;

        while (File.Exists(path))
        {
            path = Path.Combine(_downloadsDirectory, $"{name} ({index++}){extension}");
        }

        return path;
    }

    private static string GetHost(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : url;

    private void PauseDownload(DownloadEntry entry)
    {
        try { entry.Operation.Pause(); entry.Refresh(); }
        catch (Exception ex) { SetStatus("Не удалось приостановить загрузку: " + ex.Message); }
    }

    private void ResumeDownload(DownloadEntry entry)
    {
        try { entry.Operation.Resume(); entry.Refresh(); }
        catch (Exception ex) { SetStatus("Не удалось продолжить загрузку: " + ex.Message); }
    }

    private void CancelDownload(DownloadEntry entry)
    {
        try { entry.Operation.Cancel(); entry.Refresh(); }
        catch (Exception ex) { SetStatus("Не удалось отменить загрузку: " + ex.Message); }
    }

    private void OpenDownloadedFile(DownloadEntry entry)
    {
        try
        {
            if (File.Exists(entry.FilePath))
                Process.Start(new ProcessStartInfo { FileName = entry.FilePath, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            SetStatus("Не удалось открыть файл: " + ex.Message);
        }
    }

    private void OpenDownloadsFolder()
    {
        try
        {
            Directory.CreateDirectory(_downloadsDirectory);
            Process.Start(new ProcessStartInfo { FileName = _downloadsDirectory, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            SetStatus("Не удалось открыть папку: " + ex.Message);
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

        try { DragMove(); }
        catch { }
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void MaximizeButton_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        MaximizeButton.Content = WindowState == WindowState.Maximized ? "❐" : "□";
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
    private void NewTabButton_Click(object sender, RoutedEventArgs e) => NewTab();

    private void SetStatus(string message) => StatusText.Text = message;

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        _isShuttingDown = true;
        _memoryTimer.Stop();
        SaveState();

        foreach (var tab in _tabs)
        {
            try { tab.View?.Dispose(); }
            catch { }
        }
    }

    private enum PanelKind
    {
        None,
        Bookmarks,
        History,
        Downloads,
        Privacy,
        Settings
    }

    private sealed class BrowserTab
    {
        public TabItem Item { get; set; } = null!;
        public TextBlock HeaderText { get; set; } = null!;
        public WebView2? View { get; set; }
        public string InitialAddress { get; set; } = "nexora://home";
        public bool IsInitialized { get; set; }
        public bool IsHome { get; set; }
        public bool IsSleeping { get; set; }
        public DateTime LastActiveUtc { get; set; } = DateTime.UtcNow;
    }

    private sealed class DownloadEntry : INotifyPropertyChanged
    {
        private string _statusText = "Подготовка…";
        private string _progressText = "0%";
        private double _progress;

        public DownloadEntry(CoreWebView2DownloadOperation operation, string filePath)
        {
            Operation = operation;
            FilePath = filePath;
            Name = Path.GetFileName(filePath);
        }

        public CoreWebView2DownloadOperation Operation { get; }
        public string FilePath { get; }
        public string Name { get; }
        public string StatusText { get => _statusText; private set { _statusText = value; OnPropertyChanged(nameof(StatusText)); } }
        public string ProgressText { get => _progressText; private set { _progressText = value; OnPropertyChanged(nameof(ProgressText)); } }
        public double Progress { get => _progress; private set { _progress = value; OnPropertyChanged(nameof(Progress)); } }
        public bool CanPause => Operation.State.ToString() == "InProgress";
        public bool CanResume => Operation.State.ToString() == "Interrupted" && Operation.CanResume;
        public bool CanCancel => Operation.State.ToString() == "InProgress" || Operation.CanResume;
        public bool CanOpen => Operation.State.ToString() == "Completed" && File.Exists(FilePath);

        public event PropertyChangedEventHandler? PropertyChanged;

        public void Refresh()
        {
            var total = Operation.TotalBytesToReceive;
            var received = Operation.BytesReceived;
            if (total.HasValue && total.Value > 0)
            {
                Progress = Math.Clamp(received * 100d / total.Value, 0, 100);
                ProgressText = $"{FormatBytes(received)} / {FormatBytes(total.Value)}";
            }
            else
            {
                ProgressText = FormatBytes(received);
            }

            StatusText = Operation.State.ToString() switch
            {
                "Completed" => "Завершено",
                "Interrupted" => "Прервано: " + Operation.InterruptReason,
                _ => "Загрузка · " + ProgressText
            };

            OnPropertyChanged(nameof(CanPause));
            OnPropertyChanged(nameof(CanResume));
            OnPropertyChanged(nameof(CanCancel));
            OnPropertyChanged(nameof(CanOpen));
        }

        private static string FormatBytes(long value)
        {
            var number = (double)Math.Max(0, value);
            var unit = "Б";
            if (number >= 1024) { number /= 1024; unit = "КБ"; }
            if (number >= 1024) { number /= 1024; unit = "МБ"; }
            if (number >= 1024) { number /= 1024; unit = "ГБ"; }
            return $"{number:0.0} {unit}";
        }

        private void OnPropertyChanged(string name) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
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
