using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace BigoDAOIdleHub;

public partial class MainWindow : Window
{
    private const string DefaultGameUrl = "https://pokeafk.io";
    private const string BrowserBackgroundArgs =
        "--disable-background-timer-throttling " +
        "--disable-backgrounding-occluded-windows " +
        "--disable-renderer-backgrounding " +
        "--autoplay-policy=no-user-gesture-required";

    private readonly ObservableCollection<GameSession> _sessions = new();
    private readonly string _dataRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BigoDAOIdleHub");
    private string ConfigPath => Path.Combine(_dataRoot, "sessions-v03.json");

    private GameSession? _activeSession;
    private string _viewMode = "tabs";
    private double _zoomFactor = 1.0;
    private bool _ecoBackground = true;
    private bool _loading = true;
    private bool _rendering;
    private bool _updatingStats;

    private MetaWindow? _metaWindow;
    private readonly DispatcherTimer _monitor = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly DispatcherTimer _huntTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private DispatcherTimer? _noticeTimer;
    private int _huntSecondsRemaining;

    private readonly Process _process = Process.GetCurrentProcess();
    private readonly Dictionary<int, (TimeSpan Cpu, DateTime At)> _browserSamples = new();
    private readonly Dictionary<int, double> _browserCpu = new();
    private readonly Dictionary<int, long> _processRam = new();
    private readonly Dictionary<string, List<int>> _sessionPids = new();
    private readonly Dictionary<int, string> _pidOwner = new();
    private TimeSpan _lastCpu;
    private DateTime _lastSample = DateTime.UtcNow;

    public MainWindow()
    {
        InitializeComponent();
        Directory.CreateDirectory(Path.Combine(_dataRoot, "Profiles"));

        foreach (var (label, factor) in new[] { ("Zoom 75%", 0.75), ("Zoom 85%", 0.85), ("Zoom 90%", 0.90), ("Zoom 100%", 1.00), ("Zoom 110%", 1.10) })
            ZoomSelector.Items.Add(new ComboBoxItem { Content = label, Tag = factor });
        ZoomSelector.SelectedIndex = 3;

        LoadConfig();
        _activeSession = _sessions.FirstOrDefault();
        _loading = false;

        _lastCpu = _process.TotalProcessorTime;
        _monitor.Tick += (_, _) => UpdateStats();
        _monitor.Start();
        _huntTimer.Tick += HuntTimer_Tick;

        Loaded += async (_, _) =>
        {
            UpdateToolbarState();
            RenderAll();
            foreach (var session in _sessions.ToList())
            {
                if (!session.Paused) await InitializeBrowser(session);
            }
            RenderAll();
            UpdateStats();
        };
    }

    #region Memory & Performance Monitoring

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryCountersEx2
    {
        public uint Size, PageFaultCount;
        public UIntPtr PeakWorkingSet, WorkingSet, QuotaPeakPagedPool, QuotaPagedPool,
            QuotaPeakNonPagedPool, QuotaNonPagedPool, Pagefile, PeakPagefile,
            PrivateUsage, PrivateWorkingSet, SharedCommit;
    }

    [DllImport("psapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessMemoryInfo(IntPtr process, ref MemoryCountersEx2 counters, uint size);

    private static long ResidentPrivateBytes(Process process)
    {
        var size = (uint)Marshal.SizeOf<MemoryCountersEx2>();
        var counters = new MemoryCountersEx2 { Size = size };
        if (GetProcessMemoryInfo(process.Handle, ref counters, size))
            return (long)counters.PrivateWorkingSet.ToUInt64();
        return process.WorkingSet64;
    }

    private static void ApplyMemoryTarget(GameSession session, bool low)
    {
        try
        {
            var core = session.Browser.CoreWebView2;
            if (core == null || session.LastMemoryTarget == low) return;
            var property = core.GetType().GetProperty("MemoryUsageTargetLevel");
            if (property == null || !property.CanWrite) return;
            property.SetValue(core, Enum.Parse(property.PropertyType, low ? "Low" : "Normal"));
            session.LastMemoryTarget = low;
        }
        catch { /* Ignored if runtime doesn't expose MemoryUsageTargetLevel */ }
    }

    private void UpdateStats()
    {
        if (_updatingStats || !IsLoaded) return;
        _updatingStats = true;
        try
        {
            _process.Refresh();
            var now = DateTime.UtcNow;
            var cpu = _process.TotalProcessorTime;
            var elapsed = (now - _lastSample).TotalMilliseconds;
            var appCpu = elapsed > 0 ? Math.Max(0, (cpu - _lastCpu).TotalMilliseconds / elapsed / Environment.ProcessorCount * 100) : 0;
            _lastCpu = cpu;
            _lastSample = now;

            var activePids = new HashSet<int>();
            _sessionPids.Clear();
            _pidOwner.Clear();

            foreach (var session in _sessions)
            {
                var pids = new List<int>();
                if (!session.Paused && session.Environment != null)
                {
                    try
                    {
                        foreach (var info in session.Environment.GetProcessInfos())
                        {
                            int pid = (int)info.ProcessId;
                            if (pid <= 0 || pids.Contains(pid)) continue;
                            pids.Add(pid);
                            activePids.Add(pid);
                            if (!_pidOwner.ContainsKey(pid)) _pidOwner[pid] = session.Id;
                        }
                    }
                    catch { /* Environment shutting down */ }
                }
                _sessionPids[session.Id] = pids;
            }

            foreach (var pid in activePids)
            {
                try
                {
                    using var proc = Process.GetProcessById(pid);
                    proc.Refresh();
                    _processRam[pid] = ResidentPrivateBytes(proc);
                    var total = proc.TotalProcessorTime;
                    if (_browserSamples.TryGetValue(pid, out var old))
                    {
                        var delta = (now - old.At).TotalMilliseconds;
                        _browserCpu[pid] = delta > 0 ? Math.Max(0, (total - old.Cpu).TotalMilliseconds / delta / Environment.ProcessorCount * 100) : 0;
                    }
                    _browserSamples[pid] = (total, now);
                }
                catch { _browserCpu.Remove(pid); _browserSamples.Remove(pid); _processRam.Remove(pid); }
            }

            foreach (var pid in _browserSamples.Keys.Where(p => !activePids.Contains(p)).ToList())
            {
                _browserSamples.Remove(pid);
                _browserCpu.Remove(pid);
                _processRam.Remove(pid);
            }

            long totalWebRam = activePids.Sum(pid => _processRam.GetValueOrDefault(pid));
            double totalWebCpu = activePids.Sum(pid => _browserCpu.GetValueOrDefault(pid));
            int runningCount = _sessions.Count(s => !s.Paused);

            SessionStats.Text = $"{_sessions.Count} conta(s) ({runningCount} rodando em 2º plano)";
            ResourceStats.Text = $"RAM total: {(totalWebRam + _process.WorkingSet64) / 1048576.0:F0} MB  •  CPU: {totalWebCpu + appCpu:F1}%";
        }
        catch { ResourceStats.Text = "RAM / CPU indisponível"; }
        finally { _updatingStats = false; }
    }

    #endregion

    #region Persistence & WebView2 Initialization

    private void LoadConfig()
    {
        try
        {
            if (!File.Exists(ConfigPath)) return;
            var saved = JsonSerializer.Deserialize<SavedConfig>(File.ReadAllText(ConfigPath));
            if (saved is null) return;

            _zoomFactor = saved.ZoomFactor is >= 0.5 and <= 1.5 ? saved.ZoomFactor : 1.0;
            _ecoBackground = saved.EcoBackground;

            foreach (var entry in saved.Sessions)
            {
                if (!Guid.TryParse(entry.Id, out _) || !ValidUrl(entry.Url, out _)) continue;
                _sessions.Add(new GameSession(entry.Id, entry.Name, entry.Url)
                {
                    Paused = entry.Mode == "standby",
                    Muted = entry.Mode == "eco"
                });
            }
        }
        catch (Exception ex) { MessageBox.Show("Erro ao carregar contas salvas: " + ex.Message); }
    }

    private void SaveConfig()
    {
        try
        {
            Directory.CreateDirectory(_dataRoot);
            var config = new SavedConfig
            {
                ZoomFactor = _zoomFactor,
                EcoBackground = _ecoBackground,
                Sessions = _sessions.Select(s => new SavedSession
                {
                    Id = s.Id,
                    Name = s.Name,
                    Url = PersistentUrl(s.Url),
                    Mode = s.Paused ? "standby" : s.Muted ? "eco" : "normal"
                }).ToList()
            };
            var temp = ConfigPath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, ConfigPath, true);
        }
        catch { /* Ignore save errors on close */ }
    }

    private static bool ValidUrl(string input, out Uri? uri) =>
        Uri.TryCreate(input, UriKind.Absolute, out uri) && uri.Scheme == Uri.UriSchemeHttps && !string.IsNullOrEmpty(uri.Host) && string.IsNullOrEmpty(uri.UserInfo);

    private static string PersistentUrl(string url) =>
        ValidUrl(url, out var uri) ? uri!.GetLeftPart(UriPartial.Path) : DefaultGameUrl;

    private async Task InitializeBrowser(GameSession session)
    {
        try
        {
            var folder = Path.Combine(_dataRoot, "Profiles", session.Id);
            var options = new CoreWebView2EnvironmentOptions(BrowserBackgroundArgs);
            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: folder, options: options);
            session.Environment = environment;
            if (!_sessions.Contains(session)) return;

            await session.Browser.EnsureCoreWebView2Async(environment);
            session.Browser.ZoomFactor = _zoomFactor;
            session.LastMemoryTarget = null;

            var core = session.Browser.CoreWebView2;
            core.IsMuted = session.Muted;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsWebMessageEnabled = false;
            core.PermissionRequested += (_, args) => { args.State = CoreWebView2PermissionState.Deny; args.SavesInProfile = false; };
            core.DownloadStarting += (_, args) => { args.Cancel = true; args.Handled = true; ShowNotice("Download bloqueado."); };
            core.NewWindowRequested += (_, args) => { args.Handled = true; ShowNotice("Pop-up bloqueado."); };
            core.LaunchingExternalUriScheme += (_, args) => { args.Cancel = true; };
            core.NavigationStarting += (_, args) =>
            {
                if (!ValidUrl(args.Uri, out Uri? _) && args.Uri != "about:blank") args.Cancel = true;
            };

            ApplyMemoryTarget(session, _ecoBackground && session != _activeSession && _viewMode == "tabs");
            session.Browser.Source = new Uri(session.Url);
        }
        catch (Exception ex) { ShowNotice($"Erro ao abrir {session.Name}: {ex.Message}"); }
    }

    #endregion

    #region Tab & Grid Rendering

    private static void Detach(WebView2 browser)
    {
        if (browser.Parent is Panel panel) panel.Children.Remove(browser);
        else if (browser.Parent is ContentControl control) control.Content = null;
    }

    private void RenderAll()
    {
        if (_loading || _rendering) return;
        _rendering = true;
        try
        {
            RenderTabs();
            UpdateToolbarState();

            foreach (var session in _sessions) Detach(session.Browser);
            TabViewport.Children.Clear();
            Tiles.Children.Clear();

            bool empty = _sessions.Count == 0;
            EmptyState.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            TabViewport.Visibility = !empty && _viewMode == "tabs" ? Visibility.Visible : Visibility.Collapsed;
            GridScroll.Visibility = !empty && _viewMode == "grid" ? Visibility.Visible : Visibility.Collapsed;

            if (empty) return;
            _activeSession ??= _sessions[0];

            if (_viewMode == "tabs")
            {
                foreach (var session in _sessions)
                {
                    if (session.Paused) continue;
                    bool isActive = session == _activeSession;
                    session.Browser.IsHitTestVisible = isActive;
                    Panel.SetZIndex(session.Browser, isActive ? 10 : 0);
                    TabViewport.Children.Add(session.Browser);
                    ApplyMemoryTarget(session, _ecoBackground && !isActive);
                }

                if (_activeSession.Paused)
                {
                    TabViewport.Children.Add(BuildPausedPlaceholder(_activeSession));
                }
            }
            else
            {
                Tiles.Columns = _sessions.Count <= 1 ? 1 : _sessions.Count <= 4 ? 2 : 3;
                foreach (var session in _sessions)
                {
                    if (session.Paused)
                    {
                        Tiles.Children.Add(BuildPausedPlaceholder(session));
                        continue;
                    }

                    var card = new DockPanel
                    {
                        Margin = new Thickness(4),
                        Background = new SolidColorBrush(Color.FromRgb(19, 33, 25)),
                        Height = _sessions.Count <= 2 ? 520 : _sessions.Count <= 4 ? 380 : 300
                    };

                    var header = new DockPanel { Background = new SolidColorBrush(Color.FromRgb(27, 48, 36)), LastChildFill = true };
                    var openBtn = new Button { Content = "⛶ Abrir guia", Padding = new Thickness(8, 3, 8, 3), FontSize = 11, Margin = new Thickness(4, 3, 4, 3) };
                    openBtn.Click += (_, _) => { _activeSession = session; _viewMode = "tabs"; RenderAll(); };
                    DockPanel.SetDock(openBtn, Dock.Right);
                    header.Children.Add(openBtn);
                    header.Children.Add(new TextBlock
                    {
                        Text = $"{(session.Muted ? "🔇" : "🟢")} {session.Name}",
                        Foreground = Brushes.White,
                        FontWeight = FontWeights.SemiBold,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(10, 0, 0, 0)
                    });

                    DockPanel.SetDock(header, Dock.Top);
                    card.Children.Add(header);

                    session.Browser.IsHitTestVisible = true;
                    Panel.SetZIndex(session.Browser, 10);
                    card.Children.Add(session.Browser);
                    Tiles.Children.Add(card);
                    ApplyMemoryTarget(session, false);
                }
            }
        }
        finally { _rendering = false; }
    }

    private FrameworkElement BuildPausedPlaceholder(GameSession session)
    {
        var box = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(19, 33, 25)),
            Margin = new Thickness(8),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(24)
        };
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(new TextBlock { Text = $"⏸ {session.Name} está pausada", FontSize = 18, FontWeight = FontWeights.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 8) });
        stack.Children.Add(new TextBlock { Text = "A página foi descarregada para economizar 100% de RAM.", Foreground = new SolidColorBrush(Color.FromRgb(167, 191, 174)), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 14) });
        var resume = new Button { Content = "▶ Reabrir Conta", Background = new SolidColorBrush(Color.FromRgb(24, 172, 99)), BorderBrush = new SolidColorBrush(Color.FromRgb(62, 226, 124)), FontWeight = FontWeights.Bold, Padding = new Thickness(14, 8, 14, 8) };
        resume.Click += async (_, _) =>
        {
            session.Paused = false;
            _activeSession = session;
            SaveConfig();
            await InitializeBrowser(session);
            RenderAll();
        };
        stack.Children.Add(resume);
        box.Child = stack;
        return box;
    }

    private void RenderTabs()
    {
        TabStrip.Children.Clear();
        foreach (var session in _sessions)
        {
            bool active = session == _activeSession;
            var tabBg = active ? Color.FromRgb(27, 52, 38) : Color.FromRgb(18, 32, 24);
            var tabBorder = active ? Color.FromRgb(62, 226, 124) : Color.FromRgb(36, 62, 47);

            var border = new Border
            {
                Background = new SolidColorBrush(tabBg),
                BorderBrush = new SolidColorBrush(tabBorder),
                BorderThickness = new Thickness(1, 1, 1, active ? 2 : 0),
                CornerRadius = new CornerRadius(7, 7, 0, 0),
                Margin = new Thickness(0, 0, 4, 0),
                Padding = new Thickness(10, 6, 6, 6),
                Cursor = Cursors.Hand
            };

            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            string icon = session.Paused ? "⏸" : session.Muted ? "🔇" : "🟢";
            row.Children.Add(new TextBlock { Text = icon, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });

            var title = new TextBlock
            {
                Text = session.Name,
                Foreground = active ? Brushes.White : new SolidColorBrush(Color.FromRgb(185, 210, 194)),
                FontWeight = active ? FontWeights.Bold : FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 140,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 8, 0)
            };
            row.Children.Add(title);

            var closeBtn = new Button
            {
                Content = "×",
                Padding = new Thickness(5, 0, 5, 1),
                FontSize = 13,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = new SolidColorBrush(Color.FromRgb(167, 191, 174)),
                ToolTip = "Remover conta"
            };
            closeBtn.Click += async (s, e) =>
            {
                e.Handled = true;
                await RemoveSession(session);
            };
            row.Children.Add(closeBtn);

            border.Child = row;
            border.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ClickCount == 1)
                {
                    _activeSession = session;
                    _viewMode = "tabs";
                    RenderAll();
                }
            };

            TabStrip.Children.Add(border);
        }
    }

    private void UpdateToolbarState()
    {
        ViewTabsBtn.Background = new SolidColorBrush(_viewMode == "tabs" ? Color.FromRgb(24, 172, 99) : Color.FromRgb(27, 46, 36));
        ViewGridBtn.Background = new SolidColorBrush(_viewMode == "grid" ? Color.FromRgb(24, 172, 99) : Color.FromRgb(27, 46, 36));

        EcoBgBtn.Content = _ecoBackground ? "🌙 Economia 2º Plano: ON" : "🌙 Economia 2º Plano: OFF";
        EcoBgBtn.Foreground = new SolidColorBrush(_ecoBackground ? Color.FromRgb(62, 226, 124) : Color.FromRgb(180, 200, 188));

        bool hasActive = _activeSession != null;
        MuteTabBtn.IsEnabled = RenameTabBtn.IsEnabled = PauseTabBtn.IsEnabled = hasActive;
        if (_activeSession != null)
        {
            MuteTabBtn.Content = _activeSession.Muted ? "🔇 Sem som" : "🔊 Som";
            PauseTabBtn.Content = _activeSession.Paused ? "▶ Reabrir" : "⏸ Pausar";
        }
    }

    #endregion

    #region Account Actions

    private async void AddAccount_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Window
        {
            Owner = this,
            Title = "Nova Conta",
            Width = 380,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            Background = Background,
            Foreground = Foreground
        };

        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock { Text = "Nome da guia (ex: Principal, Farm 1):", Foreground = new SolidColorBrush(Color.FromRgb(167, 191, 174)), Margin = new Thickness(0, 0, 0, 4) });
        var nameBox = new TextBox { Text = NextAccountName("Conta"), Height = 32, Margin = new Thickness(0, 0, 0, 10) };
        panel.Children.Add(nameBox);

        panel.Children.Add(new TextBlock { Text = "Site do jogo (HTTPS):", Foreground = new SolidColorBrush(Color.FromRgb(167, 191, 174)), Margin = new Thickness(0, 0, 0, 4) });
        var urlBox = new TextBox { Text = DefaultGameUrl, Height = 32, Margin = new Thickness(0, 0, 0, 14) };
        panel.Children.Add(urlBox);

        var ok = new Button { Content = "+ Abrir Guia", IsDefault = true, Background = new SolidColorBrush(Color.FromRgb(24, 172, 99)), BorderBrush = new SolidColorBrush(Color.FromRgb(62, 226, 124)), FontWeight = FontWeights.Bold, Padding = new Thickness(10, 8, 10, 8) };
        ok.Click += (_, _) => dialog.DialogResult = true;
        panel.Children.Add(ok);
        var cancel = new Button { Content = "Cancelar", IsCancel = true, Margin = new Thickness(0, 6, 0, 0) };
        panel.Children.Add(cancel);

        dialog.Content = panel;
        nameBox.Focus();
        nameBox.SelectAll();

        if (dialog.ShowDialog() != true) return;
        var url = urlBox.Text.Trim();
        if (!ValidUrl(url, out _)) { MessageBox.Show("Informe uma URL HTTPS válida."); return; }

        var name = nameBox.Text.Trim();
        if (name.Length == 0) name = NextAccountName("Conta");

        var session = new GameSession(Guid.NewGuid().ToString("N"), name, url);
        _sessions.Add(session);
        _activeSession = session;
        _viewMode = "tabs";
        SaveConfig();
        RenderAll();
        await InitializeBrowser(session);
        RenderAll();
    }

    private async void BatchAdd_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Window
        {
            Owner = this,
            Title = "Criar várias contas",
            Width = 380,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            Background = Background,
            Foreground = Foreground
        };

        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock { Text = "Site do jogo (HTTPS):", Foreground = new SolidColorBrush(Color.FromRgb(167, 191, 174)), Margin = new Thickness(0, 0, 0, 4) });
        var urlBox = new TextBox { Text = DefaultGameUrl, Height = 32, Margin = new Thickness(0, 0, 0, 10) };
        panel.Children.Add(urlBox);

        panel.Children.Add(new TextBlock { Text = "Prefixo do nome (ex: Farm):", Foreground = new SolidColorBrush(Color.FromRgb(167, 191, 174)), Margin = new Thickness(0, 0, 0, 4) });
        var prefixBox = new TextBox { Text = "Conta", Height = 32, Margin = new Thickness(0, 0, 0, 10) };
        panel.Children.Add(prefixBox);

        panel.Children.Add(new TextBlock { Text = "Quantidade (1 a 10):", Foreground = new SolidColorBrush(Color.FromRgb(167, 191, 174)), Margin = new Thickness(0, 0, 0, 4) });
        var qtyBox = new TextBox { Text = "3", Height = 32, Margin = new Thickness(0, 0, 0, 14) };
        panel.Children.Add(qtyBox);

        var ok = new Button { Content = "+ Criar Guias", IsDefault = true, Background = new SolidColorBrush(Color.FromRgb(24, 172, 99)), BorderBrush = new SolidColorBrush(Color.FromRgb(62, 226, 124)), FontWeight = FontWeights.Bold, Padding = new Thickness(10, 8, 10, 8) };
        ok.Click += (_, _) => dialog.DialogResult = true;
        panel.Children.Add(ok);
        var cancel = new Button { Content = "Cancelar", IsCancel = true, Margin = new Thickness(0, 6, 0, 0) };
        panel.Children.Add(cancel);
        dialog.Content = panel;

        if (dialog.ShowDialog() != true) return;
        var url = urlBox.Text.Trim();
        if (!ValidUrl(url, out _)) { MessageBox.Show("Informe uma URL HTTPS válida."); return; }
        if (!int.TryParse(qtyBox.Text.Trim(), out int qty) || qty < 1 || qty > 10) { MessageBox.Show("Informe uma quantidade de 1 a 10."); return; }

        var prefix = prefixBox.Text.Trim();
        if (prefix.Length == 0) prefix = "Conta";

        var created = new List<GameSession>();
        for (int i = 0; i < qty; i++)
        {
            var session = new GameSession(Guid.NewGuid().ToString("N"), NextAccountName(prefix), url);
            _sessions.Add(session);
            created.Add(session);
        }

        _activeSession = created.FirstOrDefault();
        SaveConfig();
        RenderAll();
        foreach (var s in created) await InitializeBrowser(s);
        RenderAll();
    }

    private string NextAccountName(string prefix)
    {
        int n = 1;
        while (_sessions.Any(s => string.Equals(s.Name, $"{prefix} {n}", StringComparison.OrdinalIgnoreCase))) n++;
        return $"{prefix} {n}";
    }

    private void RenameAccount_Click(object sender, RoutedEventArgs e)
    {
        if (_activeSession == null) return;
        var dialog = new Window
        {
            Owner = this,
            Title = "Renomear Guia",
            Width = 340,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            Background = Background,
            Foreground = Foreground
        };
        var panel = new StackPanel { Margin = new Thickness(18) };
        var box = new TextBox { Text = _activeSession.Name, Height = 32, Margin = new Thickness(0, 0, 0, 12) };
        panel.Children.Add(box);
        var ok = new Button { Content = "Salvar", IsDefault = true, Background = new SolidColorBrush(Color.FromRgb(24, 172, 99)), BorderBrush = new SolidColorBrush(Color.FromRgb(62, 226, 124)), FontWeight = FontWeights.Bold };
        ok.Click += (_, _) => dialog.DialogResult = true;
        panel.Children.Add(ok);
        dialog.Content = panel;
        box.Focus();
        box.SelectAll();

        if (dialog.ShowDialog() != true) return;
        var next = box.Text.Trim();
        if (next.Length == 0) return;
        _activeSession.Name = next;
        SaveConfig();
        RenderAll();
    }

    private async Task RemoveSession(GameSession session)
    {
        var choice = MessageBox.Show(
            $"Remover a guia \"{session.Name}\"?\n\nSim: remover e apagar login/cookies salvos.\nNão: remover da lista mas manter login salvo.\nCancelar: não remover.",
            "Remover Conta", MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
        if (choice == MessageBoxResult.Cancel) return;

        bool erase = choice == MessageBoxResult.Yes;
        Detach(session.Browser);
        _sessions.Remove(session);
        session.Browser.Dispose();
        if (_activeSession == session) _activeSession = _sessions.FirstOrDefault();
        SaveConfig();
        RenderAll();

        if (!erase) return;
        try
        {
            var folder = Path.Combine(_dataRoot, "Profiles", session.Id);
            for (int attempt = 0; attempt < 10 && Directory.Exists(folder); attempt++)
            {
                try { Directory.Delete(folder, true); break; }
                catch { await Task.Delay(300); }
            }
        }
        catch { /* Ignore cleanup failure */ }
    }

    #endregion

    #region Toolbar Controls & Shortcuts

    private void ViewTabs_Click(object sender, RoutedEventArgs e) { _viewMode = "tabs"; RenderAll(); }
    private void ViewGrid_Click(object sender, RoutedEventArgs e) { _viewMode = "grid"; RenderAll(); }

    private void Reload_Click(object sender, RoutedEventArgs e)
    {
        if (_activeSession != null && !_activeSession.Paused) _activeSession.Browser.Reload();
    }

    private void ToggleMuteTab_Click(object sender, RoutedEventArgs e)
    {
        if (_activeSession == null) return;
        _activeSession.Muted = !_activeSession.Muted;
        if (_activeSession.Browser.CoreWebView2 != null) _activeSession.Browser.CoreWebView2.IsMuted = _activeSession.Muted;
        SaveConfig();
        RenderTabs();
        UpdateToolbarState();
    }

    private void MuteAll_Click(object sender, RoutedEventArgs e)
    {
        bool anyUnmuted = _sessions.Any(s => !s.Muted);
        foreach (var s in _sessions)
        {
            s.Muted = anyUnmuted;
            if (s.Browser.CoreWebView2 != null) s.Browser.CoreWebView2.IsMuted = anyUnmuted;
        }
        SaveConfig();
        RenderTabs();
        UpdateToolbarState();
    }

    private void ToggleEcoBackground_Click(object sender, RoutedEventArgs e)
    {
        _ecoBackground = !_ecoBackground;
        SaveConfig();
        RenderAll();
    }

    private async void TogglePauseTab_Click(object sender, RoutedEventArgs e)
    {
        if (_activeSession == null) return;
        if (_activeSession.Paused)
        {
            _activeSession.Paused = false;
            SaveConfig();
            await InitializeBrowser(_activeSession);
            RenderAll();
        }
        else
        {
            Detach(_activeSession.Browser);
            _activeSession.Browser.Dispose();
            _activeSession.Browser = new WebView2();
            _activeSession.Paused = true;
            SaveConfig();
            RenderAll();
        }
    }

    private void Zoom_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ZoomSelector.SelectedItem is not ComboBoxItem item || item.Tag is not double zoom) return;
        _zoomFactor = zoom;
        foreach (var s in _sessions)
        {
            if (!s.Paused && s.Browser.CoreWebView2 != null) s.Browser.ZoomFactor = _zoomFactor;
        }
        SaveConfig();
    }

    private void OpenMeta_Click(object sender, RoutedEventArgs e)
    {
        if (_metaWindow != null && _metaWindow.IsLoaded)
        {
            if (_metaWindow.WindowState == WindowState.Minimized) _metaWindow.WindowState = WindowState.Normal;
            _metaWindow.Activate();
            return;
        }
        _metaWindow = new MetaWindow(_dataRoot) { Owner = this };
        _metaWindow.Closed += (_, _) => _metaWindow = null;
        _metaWindow.Show();
    }

    private void Timer_Click(object sender, RoutedEventArgs e)
    {
        if (_huntTimer.IsEnabled)
        {
            _huntTimer.Stop();
            _huntSecondsRemaining = 0;
            TimerBtn.Content = "⏱ 15m";
            TimerBtn.Foreground = new SolidColorBrush(Color.FromRgb(234, 248, 238));
            return;
        }
        _huntSecondsRemaining = 15 * 60;
        TimerBtn.Foreground = new SolidColorBrush(Color.FromRgb(62, 226, 124));
        TimerBtn.Content = "⏱ 15:00";
        _huntTimer.Start();
    }

    private void HuntTimer_Tick(object? sender, EventArgs e)
    {
        if (_huntSecondsRemaining > 0) _huntSecondsRemaining--;
        TimerBtn.Content = $"⏱ {TimeSpan.FromSeconds(_huntSecondsRemaining):mm\\:ss}";
        if (_huntSecondsRemaining > 0) return;

        _huntTimer.Stop();
        TimerBtn.Content = "⏱ 15m";
        TimerBtn.Foreground = new SolidColorBrush(Color.FromRgb(234, 248, 238));
        System.Media.SystemSounds.Exclamation.Play();
        ShowNotice("⏱ 15 min: hora de checar evolução, Poke Center e Poke Market!");
        MessageBox.Show(this, "Lembrete de 15 minutos!\n\nConfira evolução do time, Poke Center e Poke Market.", "PokeToll — Lembrete", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void Checklist_Click(object sender, RoutedEventArgs e)
    {
        var path = Path.Combine(_dataRoot, "checklist.json");
        var defaults = new[]
        {
            "Checar evolução do Abra / time",
            "Fazer Missões Diárias de NPCs",
            "Desafiar Ginásios disponíveis",
            "Passar no Poke Center / verificar poções",
            "Checar Poke Market"
        };

        List<ChecklistItem> items;
        try
        {
            items = File.Exists(path)
                ? JsonSerializer.Deserialize<List<ChecklistItem>>(File.ReadAllText(path)) ?? new()
                : defaults.Select(t => new ChecklistItem { Text = t }).ToList();
        }
        catch { items = defaults.Select(t => new ChecklistItem { Text = t }).ToList(); }

        var dialog = new Window
        {
            Owner = this,
            Title = "PokeToll — Checklist",
            Width = 400,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            Background = Background,
            Foreground = Foreground
        };

        var root = new StackPanel { Margin = new Thickness(18) };
        root.Children.Add(new TextBlock { Text = "CHECKLIST DIÁRIO", Foreground = new SolidColorBrush(Color.FromRgb(62, 226, 124)), FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 10) });

        var listPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
        void RenderChecks()
        {
            listPanel.Children.Clear();
            foreach (var item in items)
            {
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
                var del = new Button { Content = "✕", Padding = new Thickness(6, 2, 6, 2), FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(255, 140, 140)) };
                del.Click += (_, _) => { items.Remove(item); RenderChecks(); };
                DockPanel.SetDock(del, Dock.Right);
                row.Children.Add(del);

                var cb = new CheckBox { Content = item.Text, IsChecked = item.Done, Foreground = Brushes.White, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
                cb.Checked += (_, _) => item.Done = true;
                cb.Unchecked += (_, _) => item.Done = false;
                row.Children.Add(cb);
                listPanel.Children.Add(row);
            }
        }
        RenderChecks();
        root.Children.Add(listPanel);

        var addRow = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var newBox = new TextBox { Height = 30, VerticalContentAlignment = VerticalAlignment.Center };
        var addBtn = new Button { Content = "+ Add", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(6, 0, 0, 0) };
        addBtn.Click += (_, _) =>
        {
            var txt = newBox.Text.Trim();
            if (txt.Length == 0) return;
            items.Add(new ChecklistItem { Text = txt });
            newBox.Clear();
            RenderChecks();
        };
        DockPanel.SetDock(addBtn, Dock.Right);
        addRow.Children.Add(addBtn);
        addRow.Children.Add(newBox);
        root.Children.Add(addRow);

        var btnBar = new UniformGrid { Columns = 2 };
        var resetBtn = new Button { Content = "Desmarcar tudo", Margin = new Thickness(0, 0, 4, 0) };
        resetBtn.Click += (_, _) => { foreach (var i in items) i.Done = false; RenderChecks(); };
        var closeBtn = new Button { Content = "Salvar e Fechar", Background = new SolidColorBrush(Color.FromRgb(24, 172, 99)), BorderBrush = new SolidColorBrush(Color.FromRgb(62, 226, 124)), FontWeight = FontWeights.Bold, Margin = new Thickness(4, 0, 0, 0) };
        closeBtn.Click += (_, _) => dialog.DialogResult = true;
        btnBar.Children.Add(resetBtn);
        btnBar.Children.Add(closeBtn);
        root.Children.Add(btnBar);

        dialog.Content = root;
        dialog.ShowDialog();
        try
        {
            Directory.CreateDirectory(_dataRoot);
            File.WriteAllText(path, JsonSerializer.Serialize(items, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* Ignore */ }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F5)
        {
            Reload_Click(sender, new RoutedEventArgs());
            e.Handled = true;
            return;
        }
        if ((Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.Control) return;

        if (e.Key == Key.M)
        {
            ToggleMuteTab_Click(sender, new RoutedEventArgs());
            e.Handled = true;
            return;
        }

        int idx = e.Key switch
        {
            Key.D1 or Key.NumPad1 => 0,
            Key.D2 or Key.NumPad2 => 1,
            Key.D3 or Key.NumPad3 => 2,
            Key.D4 or Key.NumPad4 => 3,
            Key.D5 or Key.NumPad5 => 4,
            Key.D6 or Key.NumPad6 => 5,
            Key.D7 or Key.NumPad7 => 6,
            Key.D8 or Key.NumPad8 => 7,
            Key.D9 or Key.NumPad9 => 8,
            _ => -1
        };
        if (idx >= 0 && idx < _sessions.Count)
        {
            _activeSession = _sessions[idx];
            _viewMode = "tabs";
            RenderAll();
            e.Handled = true;
        }
    }

    private void ShowNotice(string message)
    {
        StatusNotice.Text = message;
        _noticeTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _noticeTimer.Stop();
        _noticeTimer.Tick -= ClearNotice;
        _noticeTimer.Tick += ClearNotice;
        _noticeTimer.Start();
    }

    private void ClearNotice(object? sender, EventArgs e)
    {
        _noticeTimer?.Stop();
        StatusNotice.Text = "Atalhos: Ctrl+1..9 trocar guia  •  F5 recarregar  •  Ctrl+M mutar";
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        _monitor.Stop();
        _huntTimer.Stop();
        SaveConfig();
    }

    #endregion

    #region Models

    private sealed class GameSession
    {
        public string Id { get; }
        public string Name { get; set; }
        public string Url { get; set; }
        public WebView2 Browser { get; set; } = new();
        public CoreWebView2Environment? Environment { get; set; }
        public bool Muted { get; set; }
        public bool Paused { get; set; }
        public bool? LastMemoryTarget { get; set; }
        public GameSession(string id, string name, string url) { Id = id; Name = name; Url = url; }
    }

    private sealed class SavedConfig
    {
        public double ZoomFactor { get; set; } = 1.0;
        public bool EcoBackground { get; set; } = true;
        public List<SavedSession> Sessions { get; set; } = new();
    }

    private sealed class SavedSession
    {
        public string Id { get; set; } = "";
        public string Group { get; set; } = "";
        public string Name { get; set; } = "";
        public string Url { get; set; } = "";
        public string Mode { get; set; } = "normal";
    }

    private sealed class ChecklistItem
    {
        public string Text { get; set; } = "";
        public bool Done { get; set; }
    }

    #endregion
}
