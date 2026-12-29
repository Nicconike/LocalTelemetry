using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using LocalTelemetry.App.Services;
using LocalTelemetry.App.Win32;
using LocalTelemetry.Core.Models;
using LocalTelemetry.Core.Config;
using LocalTelemetry.Core.Diagnostics;
using LocalTelemetry.Core.Hardware;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using System.Reflection;

namespace LocalTelemetry.App.Settings;

[SupportedOSPlatform("windows")]
public sealed partial class SettingsShell : Window, IDisposable
{
    /// <summary>Fires after settings are saved from the UI.</summary>
    public event Action? SettingsApplied;

    internal static Action<string>? PostJsonActionOverride { get; set; }
    internal static Action<string>? UrlLauncherAction { get; set; }
    internal static Action<ProcessStartInfo>? UrlProcessLauncher { get; set; }
    internal static Action<string>? FolderLauncherAction { get; set; }
    internal static Action<ProcessStartInfo>? FolderProcessLauncher { get; set; }
    internal static Func<string, (bool? Result, string? SelectedPath)>? SaveFileDialogOverride { get; set; }
    internal static bool SkipWebView2InitForTesting { get; set; }
    internal static bool SkipInitializeComponentForTesting { get; set; }
    internal static bool SkipShowForTesting { get; set; }
    internal static bool SkipDragMoveForTesting { get; set; }
    internal static bool ThrowInUpdateCheckForTesting { get; set; }
    internal static bool ThrowInBuildDateForTesting { get; set; }
    internal static bool ThrowInWebMessageForTesting { get; set; }
    internal static bool ThrowInImportWindowsUsageForTesting { get; set; }
    internal static bool ThrowInSetWindowIconForTesting { get; set; }
    internal static Action<string, string>? MessageBoxAction { get; set; }
    internal static Func<string, string, MessageBoxResult>? MessageBoxFunc { get; set; }
    internal Task? LastImportTask { get; private set; }

    public new void Show()
    {
        if (SkipShowForTesting)
        {
            return;
        }

        base.Show();
    }

    public new bool Activate()
    {
        return SkipShowForTesting || base.Activate();
    }

    private const string SettingsHost = "localtelemetry.settings";
    private const string SettingsEntryPoint = "index.html";
    private const string PayloadProp = "payload";
    private const string NvidiaVendor = "NVIDIA";
    private const string EnabledStr = "enabled";
    private const string DisabledStr = "disabled";
    private const string OverlayLayoutPresetPath = "overlay.layoutpreset";
    private const string OverlayColumnsPath = "overlay.columns";
    private const string OverlayRow1Path = "overlay.row1";
    private const string OverlayMetricsPath = "overlay.metrics";

    private readonly AppSettings _cfg;
    private readonly string _wwwRoot;
    private readonly UpdateCheckService _updateChecker;
    private Action? _cancelUpdateDownload;
    private bool _webViewReady;

    internal static Func<ProcessStartInfo, Process?>? ProcessStarterOverride { get; set; }
    internal static Action? ShutdownAppOverride { get; set; }

    // NIC list caching and real-time updates
    private List<string>? _lastNics;
    private System.Threading.Timer? _nicDebounceTimer;

    // Traffic today push timer (5s interval)
    private System.Threading.Timer? _trafficTodayTimer;

    // App resource usage (CPU/RAM) on window title
    private System.Windows.Threading.DispatcherTimer? _appUsageTimer;
    private TimeSpan _lastProcessorTime;
    private DateTime _lastUsageCheckTime;
    private Process? _currentProcess;

    internal static Action<string>? ClipboardSetAction { get; set; }

    private static readonly JsonSerializerOptions JsonOut = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };

    private static readonly JsonSerializerOptions JsonIn = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    // Construction
    /// <summary>Optional provider for taskbar slot constrained status and width.</summary>
    public Func<(bool constrained, int availableWidth)>? TaskbarSlotStatusProvider { get; set; }

    public SettingsShell(AppSettings cfg, NetUsageLogger? _ = null)
    {
        if (!SkipInitializeComponentForTesting)
        {
            InitializeComponent();
        }
        _cfg = cfg;
        _updateChecker = new UpdateCheckService(cfg);
        _wwwRoot = Path.Combine(AppContext.BaseDirectory, "wwwroot");

        SetWindowIcon();

        Loaded += OnLoaded;
        StateChanged += (_, _) =>
        {
            if (WindowState != WindowState.Minimized && IsVisible)
            {
                SendTrafficToday();
                OnAppUsageTick(null, EventArgs.Empty);
            }
        };
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible && WindowState != WindowState.Minimized)
            {
                SendTrafficToday();
                OnAppUsageTick(null, EventArgs.Empty);
            }
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        nint handle = new WindowInteropHelper(this).Handle;
        if (handle != IntPtr.Zero)
        {
            int style = NativeMethods.GetWindowLong(handle, NativeMethods.GWL_STYLE);
            style |= NativeMethods.WS_CAPTION | NativeMethods.WS_SYSMENU | NativeMethods.WS_MINIMIZEBOX | NativeMethods.WS_MAXIMIZEBOX;
            int prevStyle = NativeMethods.SetWindowLong(handle, NativeMethods.GWL_STYLE, style);
            if (prevStyle == 0)
            {
                Log.Debug("SetWindowLong returned 0 in OnSourceInitialized");
            }
        }
    }

    private void SetWindowIcon()
    {
        try
        {
            if (ThrowInSetWindowIconForTesting)
            {
                throw new InvalidOperationException("Simulated window icon failure");
            }

            string? exePath = Environment.ProcessPath;
            if (exePath is not null)
            {
                using Icon? sysIcon = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
                if (sysIcon is not null)
                {
                    Icon = Imaging.CreateBitmapSourceFromHIcon(
                        sysIcon.Handle,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions());
                }
            }
        }
        catch (Exception ex) { Log.Error(ex, "Window icon extraction failed"); }
    }

    // Use Loaded event so the WPF visual tree is ready.
    // Guard with _webViewReady so re-showing the window doesn't re-init.
    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_appUsageTimer == null)
        {
            _currentProcess = Process.GetCurrentProcess();
            _lastProcessorTime = _currentProcess.TotalProcessorTime;
            _lastUsageCheckTime = DateTime.UtcNow;

            _appUsageTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(2)
            };
            _appUsageTimer.Tick += OnAppUsageTick;
            _appUsageTimer.Start();
        }

        if (_webViewReady)
        {
            return;
        }

        if (SkipWebView2InitForTesting)
        {
            SetupTimersAndSubscriptions();
            return;
        }
        await InitWebViewAsync();
    }

    private void SetupTimersAndSubscriptions()
    {
        // Subscribe to network change events for real-time NIC dropdown updates.
        _nicDebounceTimer = new System.Threading.Timer(
            _ => Dispatcher.Invoke(CheckAndSendNics));
        NetworkChange.NetworkAddressChanged += OnNetworkAddressChanged;

        // Start periodic push of today's traffic totals (every 5 seconds).
        _trafficTodayTimer = new System.Threading.Timer(
            _ => Dispatcher.Invoke(OnTrafficTodayTimerTick),
            null, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));

        TrafficHistoryStore.HistoryUpdated += OnHistoryUpdated;

        _webViewReady = true;
        SendTrafficToday();
        SendTrafficMonths();
    }

    // WebView2 init
    private async Task InitWebViewAsync()
    {
        try
        {
            string exeDir = AppContext.BaseDirectory;
            string markerFile = Path.Combine(exeDir, "app.mode");
            bool standardMode = File.Exists(markerFile);

            string dataDir = standardMode
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LocalTelemetry", "webview2_data")
                : Path.Combine(exeDir, "webview2_data");

            CoreWebView2EnvironmentOptions envOptions = new()
            {
                Language = "en-GB",
                AdditionalBrowserArguments = "--disable-features=CalculateNativeWinOcclusion,EyeDropper,Translate,OptimizationHints,MediaRouter --renderer-process-limit=1 --js-flags=\"--max-old-space-size=32 --optimize-for-size\" --disable-gpu-shader-disk-cache --disable-background-networking --aggressive-cache-discard --force-dark-mode",
            };
            CoreWebView2Environment env =
                await CoreWebView2Environment.CreateAsync(
                    browserExecutableFolder: null,
                    userDataFolder: dataDir,
                    options: envOptions);

            await WebView.EnsureCoreWebView2Async(env);
            WebView.NavigationCompleted += async (_, _) =>
            {
                _webViewReady = true;
                RefreshTrafficHistory();
                await Task.Delay(1000, CancellationToken.None);
                try
                {
                    NativeMethods.EmptyWorkingSet(Process.GetCurrentProcess().Handle);
                }
                catch (Exception ex)
                {
                    Log.Debug(ex, "Failed initial working set trimming after WebView2 navigation");
                }
            };
            WebView.CoreWebView2.Profile.PreferredColorScheme = CoreWebView2PreferredColorScheme.Dark;

            CoreWebView2Settings wv = WebView.CoreWebView2.Settings;
            wv.IsWebMessageEnabled = true;
#if DEBUG
            wv.AreDevToolsEnabled = true;
#else
            wv.AreDevToolsEnabled = false;
#endif
            wv.AreDefaultContextMenusEnabled = false;
            wv.IsStatusBarEnabled = false;

            WebView.CoreWebView2.WebMessageReceived += OnWebMessageReceived;
            WebView.CoreWebView2.DownloadStarting += (_, args) =>
            {
                args.Handled = true;
                args.Cancel = true;
            };

            WebView.CoreWebView2.SetVirtualHostNameToFolderMapping(
                hostName: SettingsHost,
                folderPath: _wwwRoot,
                accessKind: CoreWebView2HostResourceAccessKind.DenyCors);

            // Check wwwroot exists before navigating
            string indexPath = Path.Combine(_wwwRoot, SettingsEntryPoint);
            if (!File.Exists(indexPath))
            {
                Log.Error($"Settings UI entry point missing at: {indexPath}");
                WebView.CoreWebView2.NavigateToString(
                    "<html><body style='background:#1c1b19;color:#cdccca;font-family:Segoe UI;padding:2rem'>" +
                    "<h2>Settings UI unavailable</h2>" +
                    "<p>Some application files are missing or damaged. Please reinstall LocalTelemetry to repair the installation.</p>" +
                    "</body></html>");
            }
            else
            {
                WebView.Source = new Uri($"https://{SettingsHost}/{SettingsEntryPoint}");
            }

            SetupTimersAndSubscriptions();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Settings window failed to initialise WebView2");
            string safeMessage = SanitizedReportExporter.SanitizeForUi(ex.Message);
            if (MessageBoxAction is not null)
            {
                MessageBoxAction("LocalTelemetry - Settings Error", safeMessage);
            }
            else if (MessageBoxFunc is not null)
            {
                MessageBoxFunc(safeMessage, "LocalTelemetry - Settings Error");
            }
            else
            {
                System.Windows.MessageBox.Show(
                    $"Settings window failed to initialise WebView2:\n\n{safeMessage}\n\n" +
                    "Install the WebView2 Runtime from:\nhttps://developer.microsoft.com/en-us/microsoft-edge/webview2/",
                    "LocalTelemetry - Settings Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            Hide();
        }
    }

    private void OnTrafficTodayTimerTick()
    {
        if (!SkipShowForTesting && (!IsVisible || WindowState == WindowState.Minimized))
        {
            return;
        }

        SendTrafficToday();
    }

    internal void OnAppUsageTick(object? s, EventArgs ev)
    {
        if (_currentProcess == null)
        {
            return;
        }

        if (!SkipShowForTesting && (!IsVisible || WindowState == WindowState.Minimized))
        {
            try
            {
                NativeMethods.EmptyWorkingSet(_currentProcess.Handle);
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Failed to empty working set while hidden or minimized");
            }
            return;
        }
        try
        {
            _currentProcess.Refresh();
            TimeSpan cpuTime = _currentProcess.TotalProcessorTime;
            DateTime now = DateTime.UtcNow;
            TimeSpan timeDelta = now - _lastUsageCheckTime;
            TimeSpan cpuDelta = cpuTime - _lastProcessorTime;

            _lastProcessorTime = cpuTime;
            _lastUsageCheckTime = now;

            double cpuPct = 0;
            if (timeDelta.TotalMilliseconds > 0)
            {
                cpuPct = cpuDelta.TotalMilliseconds / timeDelta.TotalMilliseconds * 100.0 / Environment.ProcessorCount;
            }

            long privateWs = NativeMethods.GetPrivateWorkingSetBytes(_currentProcess.Handle);
            double ramMb = privateWs > 0
                ? privateWs / (1024.0 * 1024.0)
                : _currentProcess.WorkingSet64 / (1024.0 * 1024.0);
            string title = $"LocalTelemetry ({cpuPct:0.0}% CPU, {ramMb:0.0} MB RAM)";
            WindowTitleText.Text = title;
            Title = "LocalTelemetry Settings";
        }
        catch (Exception ex)
        {
            Log.Warn(ex, "App usage title update failed");
        }
    }

    internal static bool IsValidMessageSource(string? source)
    {
        return !string.IsNullOrWhiteSpace(source) &&
               source.StartsWith($"https://{SettingsHost}", StringComparison.OrdinalIgnoreCase);
    }

    // Inbound message handler
    internal void ProcessWebMessage(string? source, string json)
    {
        if (!IsValidMessageSource(source))
        {
            Log.Warn($"Rejected web message from untrusted source '{source}'");
            return;
        }

        HandleWebMessageJson(json);
    }

    private void OnWebMessageReceived(
        object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        ProcessWebMessage(e.Source, e.WebMessageAsJson);
    }

    internal void HandleWebMessageJson(string json)
    {
        try
        {
            if (ThrowInWebMessageForTesting)
            {
                throw new InvalidOperationException("Simulated web message error");
            }

            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;

            string type = root.TryGetProperty("type", out JsonElement t)
                ? t.GetString() ?? string.Empty
                : string.Empty;

            if (type is not ("getSettings" or "getNics" or "getSystemInfo" or "getDiscoveredGames" or "getRunningProcesses" or "getTrafficMonths" or "getTrafficHistoryAll" or "getHistoryMonths" or "getHistoryData" or "getTaskbarItems" or "checkTaskbarSpace"))
            {
                Log.Debug($"Received settings command '{type}'");
            }

            switch (type)
            {
                case "getSettings": SendSettings(); break;
                case "saveSettings":
                    if (root.TryGetProperty(PayloadProp, out JsonElement payload))
                    {
                        ApplySettings(payload);
                    }

                    break;
                case "getNics": SendNics(); break;
                case "getTrafficMonths": SendTrafficMonths(); break;
                case "getSystemInfo": SendSystemInfo(); break;
                case "getDiscoveredGames": SendDiscoveredGames(root); break;
                case "getRunningProcesses": SendRunningProcesses(); break;
                case "browseOsdExe": HandleBrowseOsdExe(root); break;
                case "browseOsdGameFolder": HandleBrowseOsdGameFolder(); break;
                case "getInstalledFonts": SendInstalledFonts(); break;
                case "browseOsdFont": HandleBrowseOsdFont(); break;
                case "applyOsdPreset": HandleApplyOsdPreset(root); break;
                case "copyDiagnosticReport": HandleCopyDiagnosticReport(); break;
                case "getTelemetrySnapshot": SendTelemetrySnapshot(); break;
                case "openUrl": HandleOpenUrl(root); break;
                case "openFolder": HandleOpenFolder(root); break;
                case "exportDatabase": HandleExportDatabase(root); break;
                case "getTrafficHistoryAll":
                    SendAllTrafficHistory();
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 10240))
                            {
                                await WindowsNetworkUsageProvider.RefreshTodayUsageAsync(TrafficHistoryStore.HistoryFile, CancellationToken.None);
                            }
                        }
                        catch (Exception ex)
                        {
                            Log.Debug(ex, "Background today traffic refresh failed");
                        }
                    }, CancellationToken.None);
                    break;
                case "importDat": HandleImportJson(json); break;
                case "importWindowsUsage": LastImportTask = HandleImportWindowsUsage(root); break;
                case "checkForUpdates": HandleCheckForUpdatesMsg(root); break;
                case "downloadAndInstallUpdate": HandleDownloadAndInstallUpdateMsg(root); break;
                case "cancelUpdateDownload": HandleCancelUpdateDownload(); break;
                case "getTaskbarItems": SendTaskbarItems(); break;
                case "setTaskbarItem": HandleSetTaskbarItem(root); break;
                case "checkTaskbarSpace": HandleCheckTaskbarSpace(); break;
                case "log": HandleFrontendLog(root); break;
                default: break;
            }
        }
        catch (JsonException ex) { Log.Error(ex, "Failed to parse incoming web message JSON"); }
        catch (Exception ex) { Log.Error(ex, "An error occurred while handling incoming web message"); }
    }

    private readonly TaskbarItemsService _taskbarItemsService = new();

    private void HandleCheckTaskbarSpace()
    {
        if (TaskbarSlotStatusProvider is null)
        {
            return;
        }

        (bool constrained, int availableWidth) = TaskbarSlotStatusProvider();
        NotifyTaskbarSlotChanged(constrained, availableWidth);
    }

    private void SendTaskbarItems()
    {
        TaskbarItemsState state = _taskbarItemsService.GetState();
        var envelope = new
        {
            type = "taskbarItems",
            payload = new
            {
                widgetsEnabled = state.WidgetsEnabled,
                taskViewEnabled = state.TaskViewEnabled,
                searchMode = state.SearchMode,
                combineButtonsAlways = state.CombineButtonsAlways,
                widgetsLocked = state.WidgetsLocked,
            }
        };
        PostJson(JsonSerializer.Serialize(envelope, JsonOut));
    }

    private void HandleSetTaskbarItem(JsonElement root)
    {
        if (!root.TryGetProperty(PayloadProp, out JsonElement payload))
        {
            return;
        }

        string item = payload.TryGetProperty("item", out JsonElement i) ? i.GetString() ?? string.Empty : string.Empty;
        if (!payload.TryGetProperty("value", out JsonElement v))
        {
            return;
        }

        int intVal = v.ValueKind switch
        {
            JsonValueKind.True => 1,
            JsonValueKind.False => 0,
            JsonValueKind.Number => v.GetInt32(),
            _ => -1,
        };

        if (intVal < 0)
        {
            return;
        }

        if (!_taskbarItemsService.SetItem(item, intVal))
        {
            Log.Warn($"Windows blocked changing taskbar {FormatTaskbarItemLabel(item)}; change it in Windows Taskbar Settings");
            SendTaskbarItems();
            return;
        }

        Log.Info($"Windows taskbar {FormatTaskbarItemAction(item, intVal)}");
        SendTaskbarItems();

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(350, CancellationToken.None);
                if (TaskbarSlotStatusProvider is not null)
                {
                    (bool constrained, int availableWidth) = TaskbarSlotStatusProvider();
                    _ = Dispatcher.BeginInvoke(() => NotifyTaskbarSlotChanged(constrained, availableWidth));
                }
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Failed to refresh taskbar slot status after taskbar item update");
            }
        }, CancellationToken.None);
    }

    private static string FormatTaskbarItemLabel(string item)
    {
        return item switch
        {
            "widgets" => "Widgets",
            "taskView" => "Task view",
            "searchMode" => "Search",
            "combineButtons" => "button combining",
            _ => item,
        };
    }

    private static string FormatTaskbarItemAction(string item, int value)
    {
        return item switch
        {
            "widgets" => value != 0 ? "Widgets shown" : "Widgets hidden",
            "taskView" => value != 0 ? "Task view shown" : "Task view hidden",
            "searchMode" => value switch
            {
                0 => "Search set to Hidden",
                1 => "Search set to Icon only",
                2 => "Search set to Search box",
                3 => "Search set to Icon and label",
                _ => "Search updated",
            },
            "combineButtons" => value != 0 ? "buttons set to Always combine" : "buttons set to Never combine",
            _ => "setting updated",
        };
    }

    private static void HandleFrontendLog(JsonElement root)
    {
        if (!root.TryGetProperty(PayloadProp, out JsonElement payload))
        {
            return;
        }

        string level = payload.TryGetProperty("level", out JsonElement l) ? l.GetString() ?? "error" : "error";
        string message = payload.TryGetProperty("message", out JsonElement m) ? m.GetString() ?? string.Empty : string.Empty;
        string? detail = payload.TryGetProperty("detail", out JsonElement d) ? d.GetString() : null;

        string fullMsg = string.IsNullOrWhiteSpace(detail) ? message : $"{message} | {detail}";

        if (level.Equals("warn", StringComparison.OrdinalIgnoreCase))
        {
            Log.Warn(fullMsg);
        }
        else
        {
            Log.Error(fullMsg);
        }
    }

    private static void HandleOpenUrl(JsonElement root)
    {
        if (!root.TryGetProperty(PayloadProp, out JsonElement urlPayload)
            || !urlPayload.TryGetProperty("url", out JsonElement urlEl))
        {
            return;
        }

        string url = urlEl.GetString() ?? string.Empty;
        if (Uri.TryCreate(url, UriKind.Absolute, out Uri? parsedUri) &&
           (parsedUri.Scheme == Uri.UriSchemeHttp || parsedUri.Scheme == Uri.UriSchemeHttps || parsedUri.Scheme == "ms-settings"))
        {
            Log.Info($"Opened external URI ({parsedUri.AbsoluteUri})");
            if (UrlLauncherAction is not null)
            {
                UrlLauncherAction(parsedUri.AbsoluteUri);
                return;
            }

            ProcessStartInfo psi = new() { FileName = parsedUri.AbsoluteUri, UseShellExecute = true };
            if (UrlProcessLauncher is not null)
            {
                UrlProcessLauncher(psi);
            }
            else if (!SkipShowForTesting && !SkipWebView2InitForTesting)
            {
                Process.Start(psi);
            }
        }
        else
        {
            Log.Error($"Rejecting invalid openUrl request '{url}'");
        }
    }

    private static void HandleOpenFolder(JsonElement root)
    {
        if (!root.TryGetProperty(PayloadProp, out JsonElement folderPayload))
        {
            return;
        }

        string? specificPath = folderPayload.TryGetProperty("path", out JsonElement pEl) ? pEl.GetString() : null;
        if (!string.IsNullOrWhiteSpace(specificPath) && (File.Exists(specificPath) || Directory.Exists(specificPath)))
        {
            OpenSpecificFolder(specificPath);
            return;
        }

        if (folderPayload.TryGetProperty("target", out JsonElement targetEl))
        {
            OpenTargetFolder(targetEl.GetString() ?? string.Empty);
        }
    }

    private static void OpenSpecificFolder(string specificPath)
    {
        Log.Info($"Opened folder in Windows Explorer for '{specificPath}'");
        if (FolderLauncherAction is not null)
        {
            FolderLauncherAction(specificPath);
            return;
        }

        string explorerPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        ProcessStartInfo psi = new()
        {
            FileName = explorerPath,
            Arguments = File.Exists(specificPath) ? $"/select,\"{specificPath}\"" : $"\"{specificPath}\"",
            UseShellExecute = true
        };
        LaunchFolderProcess(psi);
    }

    private static void OpenTargetFolder(string target)
    {
        string dirToOpen;
        string folderLabel;

        if (target.Equals("app", StringComparison.OrdinalIgnoreCase))
        {
            dirToOpen = AppSettings.ExeDir;
            folderLabel = "application";
        }
        else if (target.Equals("logs", StringComparison.OrdinalIgnoreCase))
        {
            dirToOpen = AppSettings.LogsDir;
            folderLabel = "logs";
        }
        else
        {
            dirToOpen = AppSettings.DataDir;
            folderLabel = "data";
        }

        if (string.IsNullOrEmpty(dirToOpen) || !Directory.Exists(dirToOpen))
        {
            return;
        }

        Log.Info($"Opened {folderLabel} folder in Windows Explorer ({dirToOpen})");
        if (FolderLauncherAction is not null)
        {
            FolderLauncherAction(dirToOpen);
            return;
        }

        string explorerPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        ProcessStartInfo psi = new()
        {
            FileName = explorerPath,
            Arguments = $"\"{dirToOpen}\"",
            UseShellExecute = true
        };
        LaunchFolderProcess(psi);
    }

    private static void LaunchFolderProcess(ProcessStartInfo psi)
    {
        if (FolderProcessLauncher is not null)
        {
            FolderProcessLauncher(psi);
        }
        else if (!SkipShowForTesting && !SkipWebView2InitForTesting)
        {
            Process.Start(psi);
        }
    }

    internal void HandleExportDatabase(JsonElement root)
    {
        if (!root.TryGetProperty(PayloadProp, out JsonElement payload))
        {
            return;
        }

        string content = payload.TryGetProperty("content", out JsonElement c) ? c.GetString() ?? string.Empty : string.Empty;
        string defaultFileName = payload.TryGetProperty("defaultFileName", out JsonElement f) ? f.GetString() ?? "internet_usage.jsonl" : "internet_usage.jsonl";

        try
        {
            bool? dialogResult;
            string? selectedPath;

            if (SaveFileDialogOverride is not null)
            {
                (dialogResult, selectedPath) = SaveFileDialogOverride(defaultFileName);
            }
            else
            {
                Microsoft.Win32.SaveFileDialog sfd = new()
                {
                    Title = "Export Traffic Database",
                    Filter = "JSON Lines (*.jsonl)|*.jsonl|All files (*.*)|*.*",
                    FileName = defaultFileName,
                    DefaultExt = ".jsonl"
                };
                dialogResult = sfd.ShowDialog(this);
                selectedPath = sfd.FileName;
            }

            if (dialogResult == true && !string.IsNullOrWhiteSpace(selectedPath))
            {
                File.WriteAllText(selectedPath, content, Encoding.UTF8);
                Log.Info($"Exported traffic database to '{selectedPath}'");
                PostJson(JsonSerializer.Serialize(new
                {
                    type = "exportDatabaseResult",
                    payload = new
                    {
                        success = true,
                        filePath = selectedPath,
                        fileName = Path.GetFileName(selectedPath)
                    }
                }, JsonOut));
            }
            else
            {
                PostJson(JsonSerializer.Serialize(new
                {
                    type = "exportDatabaseResult",
                    payload = new
                    {
                        cancelled = true
                    }
                }, JsonOut));
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to export traffic database");
            PostJson(JsonSerializer.Serialize(new
            {
                type = "exportDatabaseResult",
                payload = new
                {
                    success = false,
                    error = SanitizedReportExporter.SanitizeForUi(ex.Message)
                }
            }, JsonOut));
        }
    }

    private void HandleCheckForUpdatesMsg(JsonElement root)
    {
        bool force = root.TryGetProperty(PayloadProp, out JsonElement forcePayload)
            && forcePayload.TryGetProperty("force", out JsonElement forceEl)
            && forceEl.GetBoolean();
        _ = HandleCheckForUpdatesAsync(force);
    }

    // Outbound messages
    private void PostJson(string json)
    {
        if (PostJsonActionOverride is not null)
        {
            PostJsonActionOverride(json);
            return;
        }
        WebView2? wv = WebView;
        if (!_webViewReady || wv is null || wv.CoreWebView2 is null)
        {
            return;
        }

        wv.CoreWebView2.PostWebMessageAsJson(json);
    }

    public void SendUpdatedSettings()
    {
        SendSettings();
    }

    /// <summary>Pushes fresh traffic history records and today's usage totals to the frontend.</summary>
    public void RefreshTrafficHistory()
    {
        if (!_webViewReady)
        {
            return;
        }

        TrafficHistoryStore.HistoryFile.ReloadIfChangedOnDisk();
        SendAllTrafficHistory();
        SendTrafficToday();
        SendTrafficMonths();
    }

    /// <summary>
    /// Notifies the settings UI that the taskbar space constraint state or available slot width has changed.
    /// </summary>
    /// <param name="constrained">Whether the taskbar slot is narrower than the overlay width.</param>
    /// <param name="availableWidth">The measured width in pixels available for the overlay.</param>
    public void NotifyTaskbarSlotChanged(bool constrained, int availableWidth)
    {
        var envelope = new
        {
            type = "taskbarSlotChanged",
            payload = new
            {
                taskbarSpaceConstrained = constrained,
                availableSlotWidth = availableWidth
            }
        };
        PostJson(JsonSerializer.Serialize(envelope, JsonOut));
        Log.Debug($"Dispatched taskbar slot constraint update to settings UI (constrained: {constrained}, availableWidth: {availableWidth})");
    }

    private void SendSettings()
    {
        (bool constrained, int availableWidth) = TaskbarSlotStatusProvider?.Invoke() ?? (false, 0);
        SettingsDto dto = SettingsDtoMapping.ToDto(_cfg, constrained, availableWidth);
        string json = JsonSerializer.Serialize(new { type = "settings", payload = dto }, JsonOut);
        Log.Debug($"Dispatched configuration to settings UI (overlay visible: {dto.Overlay.Visible}, constrained: {constrained})");
        PostJson(json);
        SendCustomFontDataIfPresent();
    }

    private void SendNics()
    {
        List<string> nics = GetActiveNics();
        _lastNics = nics;
        var envelope = new { type = "nics", payload = nics };
        PostJson(JsonSerializer.Serialize(envelope, JsonOut));
        Log.Debug($"Dispatched network adapters to settings UI ({nics.Count} found)");
    }

    /// <summary>
    /// Returns the list of active physical network adapters (up + default gateway).
    /// Excludes loopback, tunnel, PPP and slip interfaces.
    /// </summary>
    private static List<string> GetActiveNics()
    {
        return [.. NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up
                     && (n.NetworkInterfaceType == NetworkInterfaceType.Ethernet
                      || n.NetworkInterfaceType == (NetworkInterfaceType)62
                      || n.NetworkInterfaceType == (NetworkInterfaceType)69
                      || n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211
                      || n.NetworkInterfaceType == (NetworkInterfaceType)117))
            .Select(n => (nic: n, gw: SafeGetGateways(n)))
            .Where(x => x.gw.Count > 0)
            .Select(x => $"{x.nic.Name} ({x.nic.Description})")];
    }

    /// <summary>
    /// Safely retrieves the default gateway addresses for a network interface,
    /// filtering out null and zero-address entries.
    /// </summary>
    private static List<System.Net.IPAddress> SafeGetGateways(NetworkInterface nic)
    {
        try
        {
            GatewayIPAddressInformationCollection? gw = nic.GetIPProperties()?.GatewayAddresses;
            return gw is null || gw.Count == 0
                ? []
                : [.. gw
                .Where(g => g.Address is not null && !g.Address.ToString().StartsWith("0.", StringComparison.Ordinal))
                .Select(g => g.Address)];
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to get gateway addresses for network interface");
            return [];
        }
    }

    /// <summary>Debounced handler for <see cref="NetworkChange.NetworkAddressChanged"/>.</summary>
    private void OnNetworkAddressChanged(object? sender, EventArgs e)
    {
        if (!SkipShowForTesting && !Dispatcher.CheckAccess())
        {
            if (!Dispatcher.HasShutdownStarted && !Dispatcher.HasShutdownFinished)
            {
                _ = Dispatcher.BeginInvoke(() => OnNetworkAddressChanged(sender, e));
            }
            return;
        }

        if (!SkipShowForTesting && (!IsVisible || WindowState == WindowState.Minimized))
        {
            return;
        }

        _nicDebounceTimer?.Change(1000, Timeout.Infinite);
    }

    /// <summary>Checks if the active NIC list changed and sends an update to the frontend.</summary>
    private void CheckAndSendNics()
    {
        if (!_webViewReady)
        {
            return;
        }

        List<string> current = GetActiveNics();
        if (_lastNics is null || !_lastNics.SequenceEqual(current))
        {
            _lastNics = current;
            var envelope = new { type = "nics", payload = current };
            PostJson(JsonSerializer.Serialize(envelope, JsonOut));
            Log.Info($"Active network adapter list changed ({current.Count} adapter{(current.Count == 1 ? "" : "s")} available)");
        }
    }

    // Traffic history
    private void SendAllTrafficHistory()
    {
        TrafficHistoryStore.HistoryFile.ReloadIfChangedOnDisk();
        List<DailyRecord> allRecords = TrafficHistoryStore.GetAll();
        var mapped = allRecords.Select(r => new
        {
            date = $"{r.Day:D2}-{r.Month:D2}-{r.Year:D4}",
            downBytes = r.DownBytes,
            upBytes = r.UpBytes,
            interfaceName = r.Interface,
            source = r.Source,
        }).ToList();

        (long td, long tu) = TrafficHistoryStore.GetToday();
        Dictionary<string, object?> payload = new()
        {
            ["records"] = mapped,
            ["todayDown"] = td,
            ["todayUp"] = tu,
        };

        var envelope = new { type = "trafficHistoryAll", payload };
        PostJson(JsonSerializer.Serialize(envelope, JsonOut));
    }

    /// <summary>Sends a live update of today's network traffic to the frontend. Called every 5 seconds by the timer.</summary>
    private void SendTrafficToday()
    {
        if (!_webViewReady)
        {
            return;
        }

        TrafficHistoryStore.HistoryFile.ReloadIfChangedOnDisk();
        (long td, long tu) = TrafficHistoryStore.GetToday();
        var payload = new { downBytes = td, upBytes = tu };
        var envelope = new { type = "trafficToday", payload };
        PostJson(JsonSerializer.Serialize(envelope, JsonOut));
    }

    private void OnHistoryUpdated()
    {
        Dispatcher.Invoke(() =>
        {
            if (_webViewReady)
            {
                SendAllTrafficHistory();
                SendTrafficToday();
                SendTrafficMonths();
            }
        });
    }

    private void SendTrafficMonths()
    {
        List<string> months = TrafficHistoryStore.GetAvailableMonths();
        months = [.. months.OrderByDescending(m => m)];
        var envelope = new { type = "trafficMonths", payload = months };
        PostJson(JsonSerializer.Serialize(envelope, JsonOut));
    }

    internal const int MaxImportContentLength = 10 * 1024 * 1024; // 10 MB

    internal void HandleImportJson(string json)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;
            string content = "";
            if (root.TryGetProperty("payload", out JsonElement p) && p.TryGetProperty("content", out JsonElement c))
            {
                content = c.GetString() ?? "";
            }

            if (string.IsNullOrEmpty(content))
            {
                PostImportError("Empty file content");
                return;
            }

            if (content.Length > MaxImportContentLength)
            {
                PostImportError("File exceeds maximum allowed size (10 MB)");
                return;
            }

            int days;
            string trimmed = content.TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
            days = trimmed.StartsWith('{') || trimmed.StartsWith('[') ? JsonlTrafficImporter.Import(trimmed) : DatImporter.Import(trimmed);

            TrafficHistoryStore.Save();
            if (days > 0)
            {
                SignalDaemonTrafficUpdated();
            }
            Log.Info($"User imported network usage database ({days} day{(days == 1 ? "" : "s")} recorded)");

            var envelope = new { type = "importDatResult", payload = new { daysImported = days } };
            PostJson(JsonSerializer.Serialize(envelope, JsonOut));
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to import network usage database content");
            PostImportError(SanitizedReportExporter.SanitizeForUi(ex.Message));
        }
    }

    private void PostImportError(string message)
    {
        var envelope = new { type = "importDatResult", payload = new { daysImported = 0, error = message } };
        PostJson(JsonSerializer.Serialize(envelope, JsonOut));
    }

    private async Task HandleImportWindowsUsage(JsonElement root)
    {
        try
        {
            if (ThrowInImportWindowsUsageForTesting)
            {
                throw new InvalidOperationException("Simulated import windows usage error");
            }

            if (!root.TryGetProperty(PayloadProp, out JsonElement payload)
                || !payload.TryGetProperty("startDate", out JsonElement startEl)
                || !payload.TryGetProperty("endDate", out JsonElement endEl))
            {
                PostWindowsImportResult(false, 0, 0, 0, "Missing start or end date.");
                return;
            }

            string startStr = startEl.GetString() ?? string.Empty;
            string endStr = endEl.GetString() ?? string.Empty;

            string[] dateFormats = ["dd-MM-yyyy", "yyyy-MM-dd", "d-M-yyyy", "dd/MM/yyyy"];
            if (!DateTime.TryParseExact(startStr, dateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime start) &&
                !DateTime.TryParse(startStr, CultureInfo.InvariantCulture, DateTimeStyles.None, out start))
            {
                PostWindowsImportResult(false, 0, 0, 0, "Invalid start date format (expected DD-MM-YYYY).");
                return;
            }

            if (!DateTime.TryParseExact(endStr, dateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime end) &&
                !DateTime.TryParse(endStr, CultureInfo.InvariantCulture, DateTimeStyles.None, out end))
            {
                PostWindowsImportResult(false, 0, 0, 0, "Invalid end date format (expected DD-MM-YYYY).");
                return;
            }

            TrafficHistoryFile historyFile;
            try
            {
                historyFile = TrafficHistoryStore.HistoryFile;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Traffic history file access failed during import");
                PostWindowsImportResult(false, 0, 0, 0, $"Traffic history not initialized: {SanitizedReportExporter.SanitizeForUi(ex.Message)}");
                return;
            }

            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 10240))
            {
                PostWindowsImportResult(false, 0, 0, 0, "Windows 10 or later is required for SRUM import.");
                return;
            }

            Log.Info($"Manual Windows usage import requested ({start:dd-MM-yyyy} to {end:dd-MM-yyyy})");
            WindowsUsageImportResult result = await WindowsNetworkUsageProvider.ImportDateRangeAsync(historyFile, start, end, CancellationToken.None);
            PostWindowsImportResult(
                result.Success,
                result.DaysImported,
                result.DownBytes,
                result.UpBytes,
                SanitizedReportExporter.SanitizeForUi(result.Message ?? result.ErrorMessage));

            if (result.Success && result.DaysImported > 0)
            {
                SendAllTrafficHistory();
                SendTrafficMonths();
                SignalDaemonTrafficUpdated();
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to handle importWindowsUsage message");
            PostWindowsImportResult(false, 0, 0, 0, SanitizedReportExporter.SanitizeForUi(ex.Message));
        }
    }

    private static void SignalDaemonTrafficUpdated()
    {
        try
        {
            if (EventWaitHandle.TryOpenExisting(App.DaemonTrafficUpdatedEventName, out EventWaitHandle? ev))
            {
                using (ev)
                {
                    ev.Set();
                }
            }
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to signal daemon traffic update event");
        }
    }

    private void PostWindowsImportResult(bool success, int daysImported, long downBytes, long upBytes, string? message)
    {
        var envelope = new
        {
            type = "windowsUsageImportResult",
            payload = new
            {
                success,
                daysImported,
                downBytes,
                upBytes,
                message = message ?? string.Empty,
            }
        };
        PostJson(JsonSerializer.Serialize(envelope, JsonOut));
    }

    private async Task HandleCheckForUpdatesAsync(bool force)
    {
        try
        {
            if (ThrowInUpdateCheckForTesting)
            {
                throw new InvalidOperationException("Simulated update check error");
            }

            Log.Debug($"Dispatching software update check (Forced: {force})");
            UpdateCheckResult result = await _updateChecker.CheckForUpdatesAsync(force).ConfigureAwait(false);
            string resJson = JsonSerializer.Serialize(new
            {
                type = "updateCheckResult",
                payload = result
            }, JsonOut);
            await Dispatcher.InvokeAsync(() => PostJson(resJson));
            Log.Debug($"Software update check result sent to frontend (Update Available: {result.IsUpdateAvailable})");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to dispatch software update check to frontend");
            UpdateCheckResult errResult = new()
            {
                IsUpdateAvailable = false,
                CurrentVersion = UpdateCheckService.GetCurrentVersionString(),
                ErrorMessage = SanitizedReportExporter.SanitizeForUi(ex.Message)
            };
            string resJson = JsonSerializer.Serialize(new { type = "updateCheckResult", payload = errResult }, JsonOut);
            await Dispatcher.InvokeAsync(() => PostJson(resJson));
        }
    }

    private void HandleDownloadAndInstallUpdateMsg(JsonElement root)
    {
        if (!root.TryGetProperty(PayloadProp, out JsonElement payload))
        {
            SendUpdateDownloadProgress(new UpdateDownloadProgress("error", 0, null, 0, "Missing update download payload."));
            return;
        }

        string installerUrl = payload.TryGetProperty("installerUrl", out JsonElement instEl) ? instEl.GetString() ?? string.Empty : string.Empty;
        string portableZipUrl = payload.TryGetProperty("portableZipUrl", out JsonElement zipEl) ? zipEl.GetString() ?? string.Empty : string.Empty;
        string checksumsUrl = payload.TryGetProperty("checksumsUrl", out JsonElement chkEl) ? chkEl.GetString() ?? string.Empty : string.Empty;

        _ = HandleDownloadAndInstallUpdateAsync(installerUrl, portableZipUrl, checksumsUrl);
    }

    private void HandleCancelUpdateDownload()
    {
        _cancelUpdateDownload?.Invoke();
    }

    private async Task HandleDownloadAndInstallUpdateAsync(
        string installerUrl,
        string portableZipUrl,
        string checksumsUrl)
    {
        _cancelUpdateDownload?.Invoke();
        using CancellationTokenSource cts = new();
        _cancelUpdateDownload = () =>
        {
            try { _ = cts.CancelAsync(); }
            catch (ObjectDisposedException ex) { Log.Debug(ex, "Update download token already disposed"); }
        };
        CancellationToken ct = cts.Token;

        try
        {
            bool useInnoInstaller = UpdateCheckService.IsInstalledViaInnoSetup()
                ? !string.IsNullOrWhiteSpace(installerUrl)
                : string.IsNullOrWhiteSpace(portableZipUrl) && !string.IsNullOrWhiteSpace(installerUrl);

            string downloadUrl = useInnoInstaller ? installerUrl : portableZipUrl;
            string assetFileName = useInnoInstaller ? "LocalTelemetrySetup.exe" : "LocalTelemetry-win-x64.zip";

            if (string.IsNullOrWhiteSpace(downloadUrl))
            {
                SendUpdateDownloadProgress(new UpdateDownloadProgress("error", 0, null, 0, "No downloadable release asset was found."));
                return;
            }

            Progress<UpdateDownloadProgress> progress = new(SendUpdateDownloadProgress);
            string localAssetPath = await _updateChecker
                .DownloadAndVerifyUpdateAsync(downloadUrl, checksumsUrl, assetFileName, progress, cancellationToken: ct)
                .ConfigureAwait(false);

            SendUpdateDownloadProgress(new UpdateDownloadProgress("installing", 0, null, 100));

            ProcessStartInfo startInfo = useInnoInstaller
                ? UpdateCheckService.BuildInstallerStartInfo(localAssetPath)
                : UpdateCheckService.BuildPortableUpdaterStartInfo(localAssetPath, AppContext.BaseDirectory, Environment.ProcessId);

            if (ProcessStarterOverride is not null)
            {
                ProcessStarterOverride(startInfo);
            }
            else
            {
                Process.Start(startInfo);
            }

            await Dispatcher.InvokeAsync(() =>
            {
                if (ShutdownAppOverride is not null)
                {
                    ShutdownAppOverride();
                }
                else
                {
                    System.Windows.Application.Current?.Shutdown();
                }
            });
        }
        catch (OperationCanceledException)
        {
            Log.Info("In-app update download cancelled by user.");
            SendUpdateDownloadProgress(new UpdateDownloadProgress("cancelled", 0, null, 0));
        }
        catch (Exception ex)
        {
            Log.Error(ex, "In-app update download or installation failed");
            SendUpdateDownloadProgress(new UpdateDownloadProgress("error", 0, null, 0, SanitizedReportExporter.SanitizeForUi(ex.Message)));
        }
        finally
        {
            _cancelUpdateDownload = null;
        }
    }

    private void SendUpdateDownloadProgress(UpdateDownloadProgress progress)
    {
        string json = JsonSerializer.Serialize(new
        {
            type = "updateDownloadProgress",
            payload = progress
        }, JsonOut);
        if (Dispatcher.CheckAccess())
        {
            PostJson(json);
        }
        else
        {
            _ = Dispatcher.InvokeAsync(() => PostJson(json));
        }
    }

    // System info
    private void SendRunningProcesses()
    {
        _ = Task.Run(() =>
        {
            List<string> procs = [.. Process.GetProcesses()
                .Where(p =>
                {
                    try { return p.MainWindowHandle != IntPtr.Zero; }
                    catch (Exception) { return false; }
                })
                .Select(p =>
                {
                    string name = p.ProcessName;
                    p.Dispose();
                    return name;
                })
                .Where(static n => !string.IsNullOrWhiteSpace(n))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(static n => n, StringComparer.OrdinalIgnoreCase)];

            Dispatcher.InvokeAsync(() =>
            {
                if (!IsLoaded)
                {
                    return;
                }
                PostJson(JsonSerializer.Serialize(new { type = "runningProcesses", payload = procs }, JsonOut));
            });
        }, CancellationToken.None);
    }

    private void HandleBrowseOsdExe(JsonElement root)
    {
        string target = root.TryGetProperty("payload", out JsonElement p) && p.TryGetProperty("target", out JsonElement t)
            ? t.GetString() ?? "include"
            : "include";

        Microsoft.Win32.OpenFileDialog dlg = new()
        {
            Title = "Select Game or Application Executable",
            Filter = "Executable files (*.exe)|*.exe",
            CheckFileExists = true,
        };

        if (dlg.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dlg.FileName))
        {
            string procName = Path.GetFileNameWithoutExtension(dlg.FileName);
            PostJson(JsonSerializer.Serialize(new { type = "browsedOsdExe", payload = new { processName = procName, target } }, JsonOut));
        }
    }

    private void HandleBrowseOsdGameFolder()
    {
        Microsoft.Win32.OpenFolderDialog dlg = new()
        {
            Title = "Select Game Library Folder",
        };

        if (dlg.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dlg.FolderName))
        {
            PostJson(JsonSerializer.Serialize(new { type = "browsedOsdGameFolder", payload = new { folderPath = dlg.FolderName } }, JsonOut));
        }
    }

    private void SendInstalledFonts()
    {
        try
        {
            using System.Drawing.Text.InstalledFontCollection fonts = new();
            List<string> names = [.. fonts.Families
                .Select(static f => f.Name)
                .Where(static n => !string.IsNullOrWhiteSpace(n))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(static n => n, StringComparer.OrdinalIgnoreCase)];
            PostJson(JsonSerializer.Serialize(new { type = "installedFonts", payload = names }, JsonOut));
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to enumerate installed Windows fonts");
            PostJson(JsonSerializer.Serialize(new { type = "installedFonts", payload = Array.Empty<string>() }, JsonOut));
        }
    }

    private void HandleBrowseOsdFont()
    {
        Microsoft.Win32.OpenFileDialog dlg = new()
        {
            Title = "Select Custom OSD Font (.ttf / .otf)",
            Filter = "Font files (*.ttf;*.otf)|*.ttf;*.otf",
            CheckFileExists = true,
        };

        if (dlg.ShowDialog(this) != true || string.IsNullOrWhiteSpace(dlg.FileName))
        {
            return;
        }

        try
        {
            using System.Drawing.Text.PrivateFontCollection pfc = new();
            pfc.AddFontFile(dlg.FileName);
            if (pfc.Families.Length == 0)
            {
                Log.Warn($"Selected file '{dlg.FileName}' did not contain a valid font family");
                return;
            }

            string familyName = pfc.Families[0].Name;
            Directory.CreateDirectory(AppSettings.FontsDir);
            string destPath = Path.Combine(AppSettings.FontsDir, Path.GetFileName(dlg.FileName));
            if (!string.Equals(Path.GetFullPath(dlg.FileName), Path.GetFullPath(destPath), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(dlg.FileName, destPath, overwrite: true);
            }

            byte[] bytes = File.ReadAllBytes(destPath);
            string base64 = bytes.Length <= 8 * 1024 * 1024 ? Convert.ToBase64String(bytes) : string.Empty;
            PostJson(JsonSerializer.Serialize(new
            {
                type = "osdFontImported",
                payload = new { fontFamily = familyName, customFontPath = destPath, fontDataBase64 = base64 },
            }, JsonOut));
        }
        catch (Exception ex)
        {
            Log.Warn($"Failed to import custom OSD font '{dlg.FileName}': {ex.Message}");
        }
    }

    private void SendCustomFontDataIfPresent()
    {
        string path = _cfg.GamingOsd.CustomFontPath;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return;
        }

        try
        {
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length > 8 * 1024 * 1024)
            {
                return;
            }
            PostJson(JsonSerializer.Serialize(new
            {
                type = "osdCustomFontData",
                payload = new
                {
                    fontFamily = _cfg.GamingOsd.FontFamily,
                    customFontPath = path,
                    fontDataBase64 = Convert.ToBase64String(bytes),
                },
            }, JsonOut));
        }
        catch (Exception ex)
        {
            Log.Debug(ex, $"Failed to read custom OSD font '{path}' for preview");
        }
    }

    private void HandleApplyOsdPreset(JsonElement root)
    {
        if (!root.TryGetProperty("payload", out JsonElement p) || !p.TryGetProperty("preset", out JsonElement presetEl))
        {
            return;
        }

        string preset = presetEl.GetString() ?? "compact";
        GamingOsdConfig copy = _cfg.GamingOsd.Clone();
        if (p.TryGetProperty("savedPresets", out JsonElement savedEl) && savedEl.ValueKind == JsonValueKind.Object)
        {
            Dictionary<string, GamingOsdPresetProfile>? savedMap = JsonSerializer.Deserialize<Dictionary<string, GamingOsdPresetProfile>>(savedEl.GetRawText(), JsonIn);
            if (savedMap is not null)
            {
                copy.SavedPresets = new Dictionary<string, GamingOsdPresetProfile>(savedMap, StringComparer.OrdinalIgnoreCase);
            }
        }
        else
        {
            copy.SavedPresets = new Dictionary<string, GamingOsdPresetProfile>(_cfg.GamingOsd.SavedPresets, StringComparer.OrdinalIgnoreCase);
        }

        LocalTelemetry.App.Overlay.GamingOsdManager.ApplyPreset(copy, preset);
        AppSettings temp = new() { GamingOsd = copy };
        GamingOsdDto dto = SettingsDtoMapping.ToDto(temp, false, 0).GamingOsd;
        PostJson(JsonSerializer.Serialize(new { type = "osdPresetApplied", payload = dto }, JsonOut));
    }

    private void SendDiscoveredGames(JsonElement root)
    {
        List<string> customFolders = [.. _cfg.GamingOsd.CustomGameFolders];
        if (root.TryGetProperty("payload", out JsonElement payload) &&
            payload.TryGetProperty("customGameFolders", out JsonElement foldersEl) &&
            foldersEl.ValueKind == JsonValueKind.Array)
        {
            customFolders = [.. foldersEl.EnumerateArray()
                .Select(static e => e.GetString())
                .Where(static s => !string.IsNullOrWhiteSpace(s))
                .Select(static s => s!)];
        }

        _ = Task.Run(() =>
        {
            IReadOnlyList<DiscoveredGameInfo> games = GameDiscovery.DiscoverInstalledGames(customFolders);
            Dispatcher.InvokeAsync(() =>
            {
                if (!IsLoaded)
                {
                    return;
                }
                PostJson(JsonSerializer.Serialize(new { type = "discoveredGames", payload = games }, JsonOut));
            });
        }, CancellationToken.None);
    }

    // System info
    private void SendSystemInfo()
    {
        (string? version, string? buildDate) = GetAppVersionInfo();
        string exeDir = AppContext.BaseDirectory;
        bool standardMode = File.Exists(Path.Combine(exeDir, "app.mode"));
        string deploymentMode = standardMode ? "Standard" : "Portable";
        string targetRuntime = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription;

        _ = Services.LiveTelemetryIpc.TryRead(out _, out _, out int? ipcCpuTdp, out int? ipcCpuPl2, out float? ipcGpuTdp, out float? ipcGpuMaxTdp);
        HardwareState? cachedState = HardwareInventory.ReadPreviousState(AppSettings.HardwareStatePath);
        int? cpuTdpWatts = HardwareMonitor.CachedTdpWatts ?? ipcCpuTdp ?? cachedState?.CpuTdpWatts;
        int? cpuPl2Watts = HardwareMonitor.CachedPl2Watts ?? ipcCpuPl2 ?? cachedState?.CpuPl2Watts;

        List<GpuInfoDto> gpuList = ResolveGpuList(cachedState, ipcGpuTdp ?? cachedState?.GpuTdpWatts, ipcGpuMaxTdp ?? cachedState?.GpuMaxTdpWatts);
        if (cpuTdpWatts > 0 || cpuPl2Watts > 0 || gpuList.Any(static g => !string.IsNullOrEmpty(g.TdpW)))
        {
            float? nvTdp = NvGpuMonitor.LatestData?.TdpW > 0 ? NvGpuMonitor.LatestData.Value.TdpW : ipcGpuTdp;
            float? nvMaxTdp = NvGpuMonitor.LatestData?.MaxTdpW > 0 ? NvGpuMonitor.LatestData.Value.MaxTdpW : ipcGpuMaxTdp;
            HardwareInventory.SaveCachedPowerLimitsIfMissing(AppSettings.HardwareStatePath, cpuTdpWatts, cpuPl2Watts, nvTdp, nvMaxTdp);
            HardwareInventory.SaveCachedGpuDetailsIfMissing(
                AppSettings.HardwareStatePath,
                [.. gpuList.Select(static g => new CachedGpuSpec(g.Name, g.Vendor, g.Dedicated, g.VramGb, g.Driver, g.TdpW))]);
        }

        List<string> nics = cachedState?.Nics is { Count: > 0 } cachedNics
            ? cachedNics
            : [.. SystemInfo.GetNics().Select(static n => n.Name)];
        string systemType = !string.IsNullOrEmpty(cachedState?.FormFactor) ? cachedState.FormFactor : SystemInfo.GetSystemTypeLabel();

        long totalRamBytes = cachedState?.RamTotalBytes is > 0 ? cachedState.RamTotalBytes.Value : SystemInfo.GetTotalRamBytes();
        string? ramGbStr = totalRamBytes > 0
            ? $"{totalRamBytes / (1024.0 * 1024.0 * 1024.0):F1}" : null;
        List<DiskInfo> allDisks = SystemInfo.GetAllDisks();
        string? primaryDiskModel = cachedState?.StaticDisks?.FirstOrDefault()?.Model;

        Dictionary<string, object?> payload = new()
        {
            ["version"] = version,
            ["buildDate"] = buildDate,
            ["deploymentMode"] = deploymentMode,
            ["targetRuntime"] = targetRuntime,
            ["deviceName"] = Environment.MachineName,
            ["os"] = !string.IsNullOrEmpty(cachedState?.OsVersion) ? cachedState.OsVersion : SystemInfo.GetOsDisplayVersion(),
            ["cpu"] = !string.IsNullOrEmpty(cachedState?.CpuName) ? cachedState.CpuName : SystemInfo.GetCpuName(),
            ["cpuVendor"] = !string.IsNullOrEmpty(cachedState?.CpuVendor) ? cachedState.CpuVendor : SystemInfo.GetCpuVendor(),
            ["cpuCores"] = cachedState?.CpuCores is > 0 ? cachedState.CpuCores.Value : SystemInfo.GetCpuCoreCount(),
            ["cpuThreads"] = cachedState?.CpuThreads is > 0 ? cachedState.CpuThreads.Value : SystemInfo.GetCpuThreadCount(),
            ["cpuBaseSpeedMhz"] = cachedState?.CpuBaseSpeedMhz is > 0 ? cachedState.CpuBaseSpeedMhz.Value : SystemInfo.GetCpuBaseSpeedMhz(),
            ["cpuMaxSpeedMhz"] = cachedState?.CpuMaxSpeedMhz is > 0 ? cachedState.CpuMaxSpeedMhz.Value : SystemInfo.GetCpuMaxSpeedMhz(),
            ["cpuSocket"] = !string.IsNullOrEmpty(cachedState?.CpuSocket) ? cachedState.CpuSocket : SystemInfo.GetCpuSocket(),
            ["cpuTdpWatts"] = cpuTdpWatts,
            ["cpuPl2Watts"] = cpuPl2Watts,
            ["gpus"] = gpuList,
            ["installedRamGb"] = cachedState?.InstalledRamGb is > 0 ? cachedState.InstalledRamGb.Value : SystemInfo.GetInstalledRamGb(),
            ["ramGb"] = ramGbStr,
            ["ramMfr"] = !string.IsNullOrEmpty(cachedState?.RamMfr) ? cachedState.RamMfr : SystemInfo.GetRamManufacturer(),
            ["ramSpeed"] = !string.IsNullOrEmpty(cachedState?.RamSpeed) ? cachedState.RamSpeed : SystemInfo.GetRamSpeed(),
            ["ramSlots"] = cachedState?.RamSlots is > 0 ? cachedState.RamSlots.Value : SystemInfo.GetRamModuleCount(),
            ["ramModules"] = cachedState?.RamModules is { Count: > 0 } cachedModules ? cachedModules : SystemInfo.GetRamModules(),
            ["disk"] = !string.IsNullOrEmpty(primaryDiskModel) ? primaryDiskModel : SystemInfo.GetDiskModel(),
            ["disks"] = allDisks.Select(d => new
            {
                model = d.Model,
                vendor = d.Vendor,
                busType = d.BusType,
                mediaType = d.MediaType,
                displayType = d.DisplayType,
                formattedSize = d.FormattedSize,
                sizeGb = d.SizeBytes.HasValue ? $"{d.SizeBytes.Value / (1024.0 * 1024.0 * 1024.0):F1}" : null,
                diskIndex = d.DiskIndex,
                boot = d.IsBootDrive,
                health = d.HealthStatus,
                temperatureC = d.TemperatureC,
                remainingLifePercent = d.RemainingLifePercent,
                totalWrittenTb = d.TotalWrittenTb.HasValue ? $"{d.TotalWrittenTb.Value:F1}" : null,
                totalReadTb = d.TotalReadTb.HasValue ? $"{d.TotalReadTb.Value:F1}" : null,
            }).ToList(),
            ["motherboardMfr"] = !string.IsNullOrEmpty(cachedState?.MotherboardMfr) ? cachedState.MotherboardMfr : SystemInfo.GetMotherboardManufacturer(),
            ["motherboardModel"] = !string.IsNullOrEmpty(cachedState?.MotherboardModel) ? cachedState.MotherboardModel : SystemInfo.GetMotherboardProductName(),
            ["motherboardVersion"] = !string.IsNullOrEmpty(cachedState?.MotherboardVersion) ? cachedState.MotherboardVersion : SystemInfo.GetMotherboardVersion(),
            ["motherboardSerial"] = !string.IsNullOrEmpty(cachedState?.MotherboardSerial) ? cachedState.MotherboardSerial : SystemInfo.GetMotherboardSerial(),
            ["bios"] = !string.IsNullOrEmpty(cachedState?.BiosVersion) ? cachedState.BiosVersion : SystemInfo.GetBiosVersion(),
            ["biosUefi"] = cachedState?.BiosUefi ?? SystemInfo.GetBiosIsUefi(),
            ["systemModel"] = !string.IsNullOrEmpty(cachedState?.SystemModelName) ? cachedState.SystemModelName : SystemInfo.GetSystemModel(),
            ["ramType"] = !string.IsNullOrEmpty(cachedState?.RamType) ? cachedState.RamType : SystemInfo.GetRamType(),
            ["nics"] = nics,
            ["systemType"] = systemType,
            ["exeDir"] = AppSettings.ExeDir,
            ["dataDir"] = AppSettings.DataDir,
            ["logsDir"] = AppSettings.LogsDir,
            ["isStandardMode"] = AppSettings.IsStandardMode,
            ["compatibility"] = BuildCompatibilityReport().Capabilities.Select(c => new
            {
                name = c.Name,
                category = c.Category,
                state = c.State.ToString(),
                provider = c.Provider,
                reason = c.Reason,
            }).ToList(),
        };

        AppendPowerInfo(payload, systemType == "Laptop");

        var envelope = new
        {
            type = "systemInfo",
            payload,
        };
        PostJson(JsonSerializer.Serialize(envelope, JsonOut));
    }

    private void SendTelemetrySnapshot()
    {
        if (!_webViewReady)
        {
            return;
        }

        TelemetrySnapshot snap = HardwareMonitor.LatestSnapshot ?? TelemetrySnapshot.Empty;
        if (HardwareMonitor.LatestSnapshot is null &&
            Services.LiveTelemetryIpc.TryRead(out TelemetrySnapshot? ipcSnap, out _) &&
            ipcSnap is not null)
        {
            snap = ipcSnap;
        }

        var envelope = new
        {
            type = "telemetrySnapshot",
            payload = snap,
        };
        PostJson(JsonSerializer.Serialize(envelope, JsonOut));
    }

    private static ISystemInfo ActiveSystemInfo =>
        App.IsDemoMode ? DemoTelemetryProvider.SystemInfo : new SystemInfoWrapper();

    private static CompatibilityReport BuildCompatibilityReport()
    {
        TelemetryProbeSnapshot? probes = HardwareMonitor.CachedProbeSnapshot;
        if (probes is null && Services.LiveTelemetryIpc.TryRead(out _, out TelemetryProbeSnapshot? ipcProbes))
        {
            probes = ipcProbes;
        }

        return TelemetryCompatibilityEvaluator.Evaluate(ActiveSystemInfo, probes ?? CreateFallbackProbeSnapshot());
    }

    private static TelemetryProbeSnapshot CreateFallbackProbeSnapshot()
    {
        bool isElevated = false;
        try
        {
            using System.Security.Principal.WindowsIdentity identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            System.Security.Principal.WindowsPrincipal principal = new(identity);
            isElevated = principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed checking process elevation in SettingsShell");
        }

        string pawnIoPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PawnIO", "PawnIO.sys");
        string srumPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "sru", "SRUDB.dat");
        return new TelemetryProbeSnapshot(
            IsElevated: isElevated,
            PawnIoInstalled: File.Exists(pawnIoPath),
            PawnIoConnected: false,
            NvmlActive: false,
            AdlActive: false,
            IgclActive: false,
            WddmActive: false,
            IntelPowerGadgetActive: false,
            SrumAvailable: isElevated && File.Exists(srumPath));
    }

    private void HandleCopyDiagnosticReport()
    {
        try
        {
            (string version, _) = GetAppVersionInfo();
            CompatibilityReport compat = BuildCompatibilityReport();
            (bool constrained, int availableWidth) = TaskbarSlotStatusProvider?.Invoke() ?? (false, 0);
            HardwareState? hwState = HardwareInventory.ReadPreviousState(AppSettings.HardwareStatePath);
            string? primaryGpuTdp = hwState?.GpuDetails?.FirstOrDefault(static g => g.Dedicated && !string.IsNullOrEmpty(g.TdpW))?.TdpW;
            DiagnosticReportContext diagCtx = new(
                TargetRuntime: System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
                DeploymentMode: AppSettings.IsStandardMode ? "Standard" : "Portable",
                CpuTdpWatts: HardwareMonitor.CachedTdpWatts ?? hwState?.CpuTdpWatts,
                CpuPl2Watts: HardwareMonitor.CachedPl2Watts ?? hwState?.CpuPl2Watts,
                PrimaryGpuTdp: primaryGpuTdp,
                TaskbarSpaceConstrained: constrained,
                AvailableSlotWidth: availableWidth,
                RecentLogErrors: ReadRecentLogWarningsAndErrors(25));

            string markdown = SanitizedReportExporter.ExportMarkdown(ActiveSystemInfo, compat, _cfg, version, diagCtx);

            if (ClipboardSetAction is not null)
            {
                ClipboardSetAction(markdown);
            }
            else if (!SkipWebView2InitForTesting)
            {
                System.Windows.Clipboard.SetText(markdown);
            }

            PostJson(JsonSerializer.Serialize(new
            {
                type = "diagnosticReportResult",
                payload = new { success = true, markdown },
            }, JsonOut));
        }
        catch (Exception ex)
        {
            Log.Warn(ex, "Failed to export sanitized diagnostic report");
            PostJson(JsonSerializer.Serialize(new
            {
                type = "diagnosticReportResult",
                payload = new { success = false, error = SanitizedReportExporter.SanitizeForUi(ex.Message) },
            }, JsonOut));
        }
    }

    private static List<string> ReadRecentLogWarningsAndErrors(int maxLines)
    {
        List<string> lines = [];
        try
        {
            if (!Directory.Exists(AppSettings.LogsDir))
            {
                return lines;
            }

            string? latestLog = Directory.GetFiles(AppSettings.LogsDir, "lt_system*.log")
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
            if (string.IsNullOrEmpty(latestLog))
            {
                return lines;
            }

            using FileStream fs = new(latestLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using StreamReader reader = new(fs);
            Queue<string> tail = new(maxLines);
            while (reader.ReadLine() is { } line)
            {
                if (!line.Contains("[ERR]", StringComparison.Ordinal) && !line.Contains("[WRN]", StringComparison.Ordinal))
                {
                    continue;
                }

                if (tail.Count >= maxLines)
                {
                    tail.Dequeue();
                }

                tail.Enqueue(line);
            }

            lines.AddRange(tail);
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to read recent warning/error log lines for diagnostic report");
        }

        return lines;
    }

    private static (string version, string buildDate) GetAppVersionInfo()
    {
        Assembly asm = typeof(SettingsShell).Assembly;
        AssemblyInformationalVersionAttribute? infoVerAttr = asm.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>()
            .FirstOrDefault();

        string version = infoVerAttr?.InformationalVersion ?? asm.GetName()?.Version?.ToString() ?? "0.0.0";
        if (version.Contains('+'))
        {
            version = version.Split('+')[0];
        }

        string buildDate = string.Empty;
        try
        {
            if (ThrowInBuildDateForTesting)
            {
                throw new InvalidOperationException("Simulated build date failure");
            }

            string assemblyPath = Path.Combine(AppContext.BaseDirectory, $"{asm.GetName().Name}.dll");
            if (!File.Exists(assemblyPath))
            {
                assemblyPath = Environment.ProcessPath ?? assemblyPath;
            }

            if (File.Exists(assemblyPath))
            {
                buildDate = File.GetLastWriteTime(assemblyPath).ToString("dd-MM-yyyy, hh:mm tt", CultureInfo.InvariantCulture);
            }
        }
        catch (Exception ex) { Log.Error(ex, "Failed to determine application build timestamp"); }

        return (version, buildDate);
    }

    private static void AppendPowerInfo(Dictionary<string, object?> payload, bool isLaptop)
    {
        if (isLaptop)
        {
            AppendBatteryInfo(payload);
        }
        else
        {
            AppendDesktopPsuInfo(payload);
        }
    }

    private static void AppendBatteryInfo(Dictionary<string, object?> payload)
    {
        string bm = SystemInfo.GetBatteryManufacturer();
        if (!string.IsNullOrEmpty(bm))
        {
            payload["batteryManufacturer"] = bm;
        }

        string bn = SystemInfo.GetBatteryDeviceName();
        if (!string.IsNullOrEmpty(bn))
        {
            payload["batteryDeviceName"] = bn;
        }

        string dc = SystemInfo.GetBatteryDesignCapacity();
        if (!string.IsNullOrEmpty(dc))
        {
            payload["batteryDesignCapacity"] = dc;
        }

        string fc = SystemInfo.GetBatteryFullChargedCapacity();
        if (!string.IsNullOrEmpty(fc))
        {
            payload["batteryFullChargedCapacity"] = fc;
        }

        double health = SystemInfo.GetBatteryHealthPct();
        if (health > 0)
        {
            payload["batteryHealthPct"] = health;
        }

        double wear = SystemInfo.GetBatteryWearLevelPct();
        if (health > 0)
        {
            payload["batteryWearLevelPct"] = wear;
        }

        int cycles = SystemInfo.GetBatteryCycleCount();
        if (cycles > 0)
        {
            payload["batteryCycleCount"] = cycles;
        }
    }

    private static void AppendDesktopPsuInfo(Dictionary<string, object?> payload)
    {
        string psuName = SystemInfo.GetPsuName();
        if (!string.IsNullOrEmpty(psuName))
        {
            payload["psu"] = psuName;
        }

        string psuCap = SystemInfo.GetPsuMaxCapacity();
        if (!string.IsNullOrEmpty(psuCap))
        {
            payload["psuCapacity"] = psuCap;
        }
    }

    internal sealed record GpuInfoDto(string Name, string Vendor, bool Dedicated, string? VramGb, string? Driver, string? TdpW);

    internal static List<GpuInfoDto> ResolveGpuList(HardwareState? cachedState, float? ipcGpuTdp, float? ipcGpuMaxTdp)
    {
        if (cachedState?.GpuDetails is { Count: > 0 } cachedGpus)
        {
            bool allDedicatedHaveTdp = cachedGpus
                .Where(static g => g.Dedicated)
                .All(static g => !string.IsNullOrEmpty(g.TdpW));
            bool allHaveDriver = cachedGpus.All(static g => !string.IsNullOrEmpty(g.Driver));
            if (allDedicatedHaveTdp && allHaveDriver)
            {
                return [.. cachedGpus.Select(static g => new GpuInfoDto(
                    g.Name,
                    g.Vendor,
                    g.Dedicated,
                    g.VramGb,
                    g.Vendor == NvidiaVendor ? SystemInfo.FormatNvidiaWddmDriverVersion(g.Driver) : g.Driver,
                    g.TdpW))];
            }
        }

        return BuildGpuListWithIpc(ipcGpuTdp, ipcGpuMaxTdp);
    }

    internal static List<GpuInfoDto> BuildGpuList()
    {
        return BuildGpuListWithIpc(null, null);
    }

    private static List<GpuInfoDto> BuildGpuListWithIpc(float? ipcGpuTdp, float? ipcGpuMaxTdp)
    {
        (string Name, string Vendor, bool IsDedicated, long? VramBytes, string? DriverVersion)[] gpus = SystemInfo.GetGpus();
        if (gpus.Any(g => g.Vendor == NvidiaVendor) && (!NvGpuMonitor.LatestData.HasValue || NvGpuMonitor.LatestData.Value.TdpW <= 0 || NvGpuMonitor.LatestData.Value.MaxTdpW <= 0) && !(ipcGpuTdp > 0 && ipcGpuMaxTdp > 0))
        {
            using NvGpuMonitor nvml = new();
            if (nvml.IsAvailable)
            {
                nvml.Query();
            }
        }

        using AmdGpuMonitor? amdMon = gpus.Any(g => g.Vendor == "AMD" && g.IsDedicated) ? new AmdGpuMonitor() : null;
        (float amdDefaultW, float amdMaxW) = amdMon?.IsAvailable == true ? amdMon.GetPowerLimitsW() : (0f, 0f);

        using IntelGpuMonitor? intelMon = gpus.Any(g => g.Vendor == "Intel") ? new IntelGpuMonitor() : null;
        (float intelBaseW, float intelMaxW) = intelMon?.IsAvailable == true ? intelMon.GetPowerLimitsW() : (0f, 0f);

        return [.. gpus.Select(g =>
        {
            string? vramGb = FormatGpuVramGb(g);
            string? driver = g.DriverVersion;
            string? tdpW = FormatGpuTdpWWithIpc(g, amdDefaultW, amdMaxW, intelBaseW, intelMaxW, ipcGpuTdp, ipcGpuMaxTdp);

            return new GpuInfoDto(g.Name, g.Vendor, g.IsDedicated, vramGb, driver, tdpW);
        })];
    }

    private static string? FormatGpuVramGb((string Name, string Vendor, bool IsDedicated, long? VramBytes, string? DriverVersion) g)
    {
        return (g.Vendor == NvidiaVendor && NvGpuMonitor.LatestData.HasValue, g.VramBytes) switch
        {
            (true, _) => $"{NvGpuMonitor.LatestData!.Value.VramTotalMb / 1024f:F1}",
            (false, long vram) => $"{vram / (1024.0 * 1024.0 * 1024.0):F1}",
            _ => null,
        };
    }

    internal static string? FormatGpuTdpW((string Name, string Vendor, bool IsDedicated, long? VramBytes, string? DriverVersion) g, float? amdTdpW)
    {
        return FormatGpuTdpWWithIpc(g, 0f, amdTdpW ?? 0f, 0f, 0f, null, null);
    }

    private static string? FormatGpuTdpWWithIpc(
        (string Name, string Vendor, bool IsDedicated, long? VramBytes, string? DriverVersion) g,
        float amdDefaultW,
        float amdMaxW,
        float intelBaseW,
        float intelMaxW,
        float? ipcGpuTdp,
        float? ipcGpuMaxTdp)
    {
        float nvTdp = NvGpuMonitor.LatestData?.TdpW ?? 0f;
        if (nvTdp <= 0 && ipcGpuTdp > 0)
        {
            nvTdp = ipcGpuTdp.Value;
        }

        float nvMaxTdp = NvGpuMonitor.LatestData?.MaxTdpW ?? 0f;
        if (nvMaxTdp <= 0 && ipcGpuMaxTdp > 0)
        {
            nvMaxTdp = ipcGpuMaxTdp.Value;
        }

        return g.Vendor switch
        {
            NvidiaVendor => FormatDualPowerLimit(nvTdp, nvMaxTdp),
            "AMD" => FormatDualPowerLimit(amdDefaultW, amdMaxW),
            "Intel" => FormatDualPowerLimit(intelBaseW, intelMaxW),
            _ => null,
        };
    }

    private static string? FormatDualPowerLimit(float baseW, float maxW)
    {
        return (baseW > 0, maxW > baseW, maxW > 0) switch
        {
            (true, true, _) => $"{baseW:F0} W ({maxW:F0} W Max)",
            (true, false, _) => $"{baseW:F0} W",
            (false, _, true) => $"{maxW:F0} W",
            _ => null,
        };
    }

    // Settings application
    private void ApplySettings(JsonElement payload)
    {
        try
        {
            SettingsDto? dto = JsonSerializer.Deserialize<SettingsDto>(payload.GetRawText(), JsonIn);
            if (dto is null)
            {
                Log.Error("Failed to apply settings due to invalid payload data");
                PostJson("{\"type\":\"saved\",\"error\":\"invalid payload\"}");
                return;
            }

            bool beforeStartup = _cfg.RunAtStartup;
            string before = JsonSerializer.Serialize(_cfg, JsonOut);
            SettingsDtoMapping.ApplyTo(_cfg, dto);
            string after = JsonSerializer.Serialize(_cfg, JsonOut);

            if (before != after)
            {
                List<string> diffs = ComputeSettingsDiff(before, after);
                foreach (string? diff in diffs.Where(d => !string.IsNullOrWhiteSpace(d)))
                {
                    Log.Info(diff);
                }
                if (beforeStartup != _cfg.RunAtStartup)
                {
                    WindowHelpers.SetStartup(_cfg.RunAtStartup);
                }
                _cfg.Save();
            }

            PostJson("{\"type\":\"saved\"}");
            SettingsApplied?.Invoke();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Failed to apply configuration settings");
            PostJson(JsonSerializer.Serialize(new { type = "saved", error = SanitizedReportExporter.SanitizeForUi(ex.Message) }));
        }
    }

    private static List<string> ComputeSettingsDiff(string beforeJson, string afterJson)
    {
        List<(string Path, string OldVal, string NewVal)> rawChanges = [];
        try
        {
            using JsonDocument docBefore = JsonDocument.Parse(beforeJson);
            using JsonDocument docAfter = JsonDocument.Parse(afterJson);
            CompareElements(docBefore.RootElement, docAfter.RootElement, "", rawChanges);
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Failed to compute settings diff");
            return [];
        }

        const string groupColorsPrefix = "overlay.groupcolors.";
        const string metricColorsPrefix = "overlay.metriccolors.";

        List<(string Path, string OldVal, string NewVal)> alertChanges = [.. rawChanges.Where(c => c.Path.StartsWith("alerts.", StringComparison.OrdinalIgnoreCase))];
        List<(string Path, string OldVal, string NewVal)> colorChanges = [.. rawChanges.Where(c => c.Path.StartsWith(groupColorsPrefix, StringComparison.OrdinalIgnoreCase)
                                              || c.Path.StartsWith(metricColorsPrefix, StringComparison.OrdinalIgnoreCase))];
        List<(string Path, string OldVal, string NewVal)> layoutChanges = [.. rawChanges.Where(c => c.Path.Equals(OverlayLayoutPresetPath, StringComparison.OrdinalIgnoreCase)
                                               || c.Path.Equals(OverlayColumnsPath, StringComparison.OrdinalIgnoreCase)
                                               || c.Path.Equals(OverlayRow1Path, StringComparison.OrdinalIgnoreCase)
                                               || c.Path.Equals(OverlayMetricsPath, StringComparison.OrdinalIgnoreCase))];

        bool osdPresetChanged = rawChanges.Any(c =>
            c.Path.Equals("gamingosd.preset", StringComparison.OrdinalIgnoreCase) &&
            !c.NewVal.Trim('"').Trim().Equals("custom", StringComparison.OrdinalIgnoreCase));

        List<string> result = [.. rawChanges
            .Where(c => !c.Path.StartsWith("alerts.", StringComparison.OrdinalIgnoreCase)
                     && !c.Path.StartsWith(groupColorsPrefix, StringComparison.OrdinalIgnoreCase)
                     && !c.Path.StartsWith(metricColorsPrefix, StringComparison.OrdinalIgnoreCase)
                     && !c.Path.Equals(OverlayLayoutPresetPath, StringComparison.OrdinalIgnoreCase)
                     && !c.Path.Equals(OverlayColumnsPath, StringComparison.OrdinalIgnoreCase)
                     && !c.Path.Equals(OverlayRow1Path, StringComparison.OrdinalIgnoreCase)
                     && !c.Path.Equals(OverlayMetricsPath, StringComparison.OrdinalIgnoreCase)
                     && !(osdPresetChanged && IsOsdPresetControlledPath(c.Path)))
            .Select(c => FormatHumanReadableChange(c.Path, c.OldVal, c.NewVal))
            .Where(s => !string.IsNullOrWhiteSpace(s))];

        if (layoutChanges.Count > 0)
        {
            result.AddRange(ConsolidateLayoutDiff(layoutChanges));
        }

        if (alertChanges.Count > 0)
        {
            result.Add(ConsolidateAlertsDiff(alertChanges));
        }

        if (colorChanges.Count > 0)
        {
            result.AddRange(ConsolidateColorDiffs(colorChanges));
        }

        return result;
    }

    private static readonly (string ToggleKey, string ThreshKey, string Label, string Unit, bool IsLow)[] AlertMetricPairs =
    [
        ("alerts.alertcputemp", "alerts.cputempmaxc", "CPU temp", "°C", false),
        ("alerts.alertgputemp", "alerts.gputempmaxc", "GPU temp", "°C", false),
        ("alerts.alertramusage", "alerts.ramusagemaxpct", "RAM usage", "%", false),
        ("alerts.alertcpuusage", "alerts.cpuusagemaxpct", "CPU usage", "%", false),
        ("alerts.alertgpuusage", "alerts.gpuusagemaxpct", "GPU usage", "%", false),
        ("alerts.alertgpuvram", "alerts.gpuvrammaxmb", "GPU VRAM", " MB", false),
        ("alerts.alertbatterylow", "alerts.batterylowpct", "Low battery", "%", true),
        ("alerts.alertcpufreq", "alerts.cpufreqminmhz", "CPU throttle", " MHz", true),
        ("alerts.alertcpupower", "alerts.cpupowermaxw", "CPU power", " W", false),
        ("alerts.alertgpufreq", "alerts.gpufreqminmhz", "GPU throttle", " MHz", true),
        ("alerts.alertgpupower", "alerts.gpupowermaxw", "GPU power", " W", false),
        ("alerts.alertnetdaily", "alerts.netdailymaxgb", "Daily network limit", " GB", false),
        ("alerts.alertnetmonthly", "alerts.netmonthlymaxgb", "Monthly network limit", " GB", false),
    ];

    private static string FormatMasterAlertToggle(
        Dictionary<string, (string OldVal, string NewVal)> map,
        (string OldVal, string NewVal) masterToggle)
    {
        if (masterToggle.NewVal.Equals("false", StringComparison.OrdinalIgnoreCase))
        {
            return "Alerts disabled";
        }

        List<string> enabledSummaries = [];
        foreach ((string? toggleKey, string? threshKey, string? label, string? unit, bool isLow) in AlertMetricPairs)
        {
            if (!map.TryGetValue(toggleKey, out (string OldVal, string NewVal) toggle) ||
                !toggle.NewVal.Equals("true", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string prefix = isLow ? "≤ " : "";
            if (map.TryGetValue(threshKey, out (string OldVal, string NewVal) thresh))
            {
                enabledSummaries.Add($"{label} ({prefix}{thresh.NewVal}{unit})");
            }
            else
            {
                enabledSummaries.Add(label);
            }
        }

        return enabledSummaries.Count > 0
            ? $"Alerts enabled: {string.Join(", ", enabledSummaries)}"
            : "Alerts enabled";
    }

    private static string? FormatMetricPairAlert(
        Dictionary<string, (string OldVal, string NewVal)> map,
        (string ToggleKey, string ThreshKey, string Label, string Unit, bool IsLow) pair,
        HashSet<string> handledKeys)
    {
        (string? toggleKey, string? threshKey, string? label, string? unit, bool isLow) = pair;
        bool hasToggle = map.TryGetValue(toggleKey, out (string OldVal, string NewVal) toggle);
        bool hasThresh = map.TryGetValue(threshKey, out (string OldVal, string NewVal) thresh);

        if (!hasToggle && !hasThresh)
        {
            return null;
        }

        string prefix = isLow ? "≤ " : "";
        if (hasToggle && hasThresh)
        {
            handledKeys.Add(toggleKey);
            handledKeys.Add(threshKey);
            return toggle.NewVal.Equals("true", StringComparison.OrdinalIgnoreCase)
                ? $"{label} alert enabled ({prefix}{thresh.NewVal}{unit})"
                : $"{label} alert disabled";
        }

        if (hasToggle)
        {
            handledKeys.Add(toggleKey);
            return $"{label} alert {ToggleStr(toggle.NewVal)}";
        }

        handledKeys.Add(threshKey);
        return $"{label} threshold set to {prefix}{thresh.NewVal}{unit}";
    }

    private static string ConsolidateAlertsDiff(List<(string Path, string OldVal, string NewVal)> alertChanges)
    {
        Dictionary<string, (string OldVal, string NewVal)> map = alertChanges.ToDictionary(
            c => c.Path.ToLowerInvariant(),
            c => (OldVal: c.OldVal.Trim('"').Trim(), NewVal: c.NewVal.Trim('"').Trim()));

        if (map.TryGetValue("alerts.enabled", out (string OldVal, string NewVal) masterToggle))
        {
            return FormatMasterAlertToggle(map, masterToggle);
        }

        List<string> formattedItems = [];
        HashSet<string> handledKeys = [with(StringComparer.OrdinalIgnoreCase)];

        foreach ((string ToggleKey, string ThreshKey, string Label, string Unit, bool IsLow) pair in AlertMetricPairs)
        {
            string? item = FormatMetricPairAlert(map, pair, handledKeys);
            if (item is not null)
            {
                formattedItems.Add(item);
            }
        }

        foreach ((string Path, string OldVal, string NewVal) change in alertChanges)
        {
            string key = change.Path.ToLowerInvariant();
            if (handledKeys.Contains(key))
            {
                continue;
            }

            string? formatted = FormatAppearanceAlertsOrUpdatesChange(key, change.NewVal.Trim('"').Trim());
            if (!string.IsNullOrWhiteSpace(formatted))
            {
                formattedItems.Add(formatted);
            }
        }

        return formattedItems.Count switch
        {
            0 => "Alerts configuration updated",
            1 => formattedItems[0],
            _ => $"Alerts updated: {string.Join(", ", formattedItems)}"
        };
    }

    private static readonly Dictionary<string, string> MetricGroupMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["cpu_pct"] = "cpu",
        ["cpu_temp"] = "cpu",
        ["cpu_freq"] = "cpu",
        ["cpu_power"] = "cpu",
        ["cpu_fan"] = "cpu",
        ["ram_pct"] = "ram",
        ["ram_used"] = "ram",
        ["gpu_pct"] = "gpu",
        ["gpu_temp"] = "gpu",
        ["gpu_vram"] = "gpu",
        ["gpu_freq"] = "gpu",
        ["gpu_power"] = "gpu",
        ["gpu_fan"] = "gpu",
        ["net_down"] = "net",
        ["net_up"] = "net",
        ["net_total"] = "net",
        ["battery_pct"] = "battery",
        ["battery_rate"] = "battery",
    };

    private static List<string> ConsolidateColorDiffs(List<(string Path, string OldVal, string NewVal)> colorChanges)
    {
        List<string> result = [];
        Dictionary<string, (string OldVal, string NewVal)> groupMap = [with(StringComparer.OrdinalIgnoreCase)];
        List<(string MetricId, string OldVal, string NewVal)> metricChanges = [];

        foreach ((string? path, string? oldVal, string? newVal) in colorChanges)
        {
            string cleanOld = oldVal.Trim('"').Trim();
            string cleanNew = newVal.Trim('"').Trim();
            if (path.StartsWith("overlay.groupcolors.", StringComparison.OrdinalIgnoreCase))
            {
                string group = path[20..];
                groupMap[group] = (cleanOld, cleanNew);
            }
            else if (path.StartsWith("overlay.metriccolors.", StringComparison.OrdinalIgnoreCase))
            {
                string metricId = path[21..];
                metricChanges.Add((metricId, cleanOld, cleanNew));
            }
        }

        HashSet<string> handledMetrics = [with(StringComparer.OrdinalIgnoreCase)];

        foreach ((string? group, (string? oldVal, string? newVal)) in groupMap)
        {
            string groupName = CapitalizeGroupName(group);
            List<string> matchingMetrics = [.. metricChanges
                .Where(m => (MetricGroupMap.TryGetValue(m.MetricId, out string? g) && g.Equals(group, StringComparison.OrdinalIgnoreCase))
                         || (group.Equals("disk", StringComparison.OrdinalIgnoreCase) && m.MetricId.StartsWith("disk_", StringComparison.OrdinalIgnoreCase)))
                .Where(m => string.Equals(m.NewVal, newVal, StringComparison.OrdinalIgnoreCase))
                .Select(m => GetMetricName(m.MetricId))];

            if (matchingMetrics.Count > 0)
            {
                result.Add($"{groupName} group color changed to {newVal} (applied to {string.Join(", ", matchingMetrics)})");
                foreach ((string MetricId, _, _) in metricChanges.Where(m => (MetricGroupMap.TryGetValue(m.MetricId, out string? g) && g.Equals(group, StringComparison.OrdinalIgnoreCase))
                         || (group.Equals("disk", StringComparison.OrdinalIgnoreCase) && m.MetricId.StartsWith("disk_", StringComparison.OrdinalIgnoreCase)))
                         .Where(m => string.Equals(m.NewVal, newVal, StringComparison.OrdinalIgnoreCase)))
                {
                    handledMetrics.Add(MetricId);
                }
            }
            else
            {
                result.Add($"{groupName} group color changed from {oldVal} to {newVal}");
            }
        }

        foreach ((string? metricId, string? oldVal, string? newVal) in metricChanges)
        {
            if (handledMetrics.Contains(metricId))
            {
                continue;
            }

            result.Add($"Metric '{GetMetricName(metricId)}' color changed from {oldVal} to {newVal}");
        }

        return result;
    }

    private static bool IsOsdPresetControlledPath(string path)
    {
        string norm = path.ToLowerInvariant();
        return norm is "gamingosd.layout" or "gamingosd.graphheightpx"
            || norm.StartsWith("gamingosd.show", StringComparison.Ordinal);
    }

    private static string CapitalizeGroupName(string group)
    {
        return group.ToLowerInvariant() switch
        {
            "cpu" => "CPU",
            "gpu" => "GPU",
            "ram" => "RAM",
            "net" => "Network",
            "disk" => "Disk",
            "battery" => "Battery",
            _ => char.ToUpperInvariant(group[0]) + group[1..]
        };
    }

    private static void CompareElements(JsonElement e1, JsonElement e2, string path, List<(string Path, string OldVal, string NewVal)> changes)
    {
        if (e1.ValueKind != e2.ValueKind)
        {
            changes.Add((path, e1.GetRawText(), e2.GetRawText()));
            return;
        }

        if (e1.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty prop in e2.EnumerateObject())
            {
                string propPath = string.IsNullOrEmpty(path) ? prop.Name : $"{path}.{prop.Name}";
                if (e1.TryGetProperty(prop.Name, out JsonElement v1))
                {
                    CompareElements(v1, prop.Value, propPath, changes);
                }
                else
                {
                    changes.Add((propPath, "", prop.Value.GetRawText()));
                }
            }
        }
        else
        {
            if (e1.GetRawText() != e2.GetRawText())
            {
                changes.Add((path, e1.GetRawText(), e2.GetRawText()));
            }
        }
    }

    private static string FormatHumanReadableChange(string path, string oldVal, string newVal)
    {
        static string Clean(string val)
        {
            return val.Trim('"').Trim();
        }

        oldVal = Clean(oldVal);
        newVal = Clean(newVal);

        string normPath = path.ToLowerInvariant();

        string? categoryMsg = FormatGeneralOrLoggingChange(normPath, newVal)
            ?? FormatMonitoringChange(normPath, newVal)
            ?? FormatNetworkChange(normPath, newVal)
            ?? FormatOverlayChange(normPath, path, oldVal, newVal)
            ?? FormatAppearanceAlertsOrUpdatesChange(normPath, newVal);

        return categoryMsg ?? $"{path} changed from {oldVal} to {newVal}";
    }

    private static string? FormatGeneralOrLoggingChange(string normPath, string newVal)
    {
        return normPath switch
        {
            "showsystemtrayicon" => newVal.Equals("true", StringComparison.OrdinalIgnoreCase)
                ? "System tray icon shown" : "System tray icon hidden",
            "runatstartup" => $"Run at startup {ToggleStr(newVal)}",
            "startminimized" => $"Start minimized {ToggleStr(newVal)}",
            "minimizetotrayonclose" => $"Minimize to tray on close {ToggleStr(newVal)}",
            "datadirectory" => $"Data directory set to '{newVal}'",
            "enablefilelogging" => $"Metrics logging {ToggleStr(newVal)}",
            "systemloglevel" => $"System log level set to {newVal}",
            _ => null
        };
    }

    private static string? FormatMonitoringChange(string normPath, string newVal)
    {
        return normPath switch
        {
            "monitoring.pollintervalms" => $"Polling interval changed to {newVal} ms",
            "monitoring.enablecpu" => $"CPU tracking {ToggleStr(newVal)}",
            "monitoring.enablegpu" => $"GPU tracking {ToggleStr(newVal)}",
            "monitoring.enableram" => $"RAM tracking {ToggleStr(newVal)}",
            "monitoring.enabledisk" => $"Disk tracking {ToggleStr(newVal)}",
            "monitoring.enablenet" => $"Network tracking {ToggleStr(newVal)}",
            "monitoring.enablebattery" => $"Battery tracking {ToggleStr(newVal)}",
            "monitoring.cpuusagemode" => $"CPU usage source changed to {newVal.ToUpperInvariant()}",
            "monitoring.usefahrenheit" => $"Temperature unit changed to {(newVal.Equals("true", StringComparison.OrdinalIgnoreCase) ? "Fahrenheit" : "Celsius")}",
            "monitoring.usenetbits" => $"Network speed unit changed to {(newVal.Equals("true", StringComparison.OrdinalIgnoreCase) ? "Bits/s" : "Bytes/s")}",
            "monitoring.cpufreqmode" => $"CPU clock mode changed to {newVal.ToUpperInvariant()}",
            "monitoring.gpuusagesource" => $"GPU usage source changed to {newVal.ToUpperInvariant()}",
            "monitoring.diskactivitysource" => $"Disk activity source changed to {newVal}",
            "monitoring.logcpumode" => $"CPU logging level set to {FormatLogMode(newVal)}",
            "monitoring.loggpumode" => $"GPU logging level set to {FormatLogMode(newVal)}",
            "monitoring.logrammode" => $"RAM logging level set to {FormatLogMode(newVal)}",
            "monitoring.lognetmode" => $"Network logging level set to {FormatLogMode(newVal)}",
            "monitoring.logbatterymode" => $"Battery logging level set to {FormatLogMode(newVal)}",
            "monitoring.logdiskmode" => $"Disk logging level set to {FormatLogMode(newVal)}",
            "monitoring.preferrednic" => string.Equals(newVal, "auto", StringComparison.OrdinalIgnoreCase)
                ? "Preferred network interface set to Auto"
                : $"Preferred network interface set to '{newVal}'",
            _ => null
        };
    }

    private static string FormatLogMode(string modeVal)
    {
        return modeVal switch
        {
            "0" => "Off",
            "1" => "Errors Only",
            "2" => "Full (All Metrics)",
            _ => modeVal
        };
    }

    private static string? FormatNetworkChange(string normPath, string newVal)
    {
        return normPath switch
        {
            "network.selectedinterface" => string.IsNullOrEmpty(newVal) ? "Network adapter set to All Adapters" : $"Network adapter set to '{newVal}'",
            "network.unitformat" => $"Network unit format set to {newVal}",
            "network.speedunit" => $"Network speed unit set to {newVal}",
            "network.autoresetmonthly" => $"Monthly network auto-reset {ToggleStr(newVal)}",
            _ => null
        };
    }

    private static string? FormatOverlayChange(string normPath, string path, string oldVal, string newVal)
    {
        return normPath switch
        {
            "gamingosd.enabled" => $"On-Screen Display (OSD) {ToggleStr(newVal)}",
            "gamingosd.autoshowingames" => $"OSD auto-show in games {ToggleStr(newVal)}",
            "gamingosd.previewondesktop" => $"OSD desktop preview {ToggleStr(newVal)}",
            "gamingosd.preset" => $"OSD preset changed to '{newVal}'",
            "gamingosd.refreshintervalms" => $"OSD refresh rate set to {newVal} ms",
            "gamingosd.targetprocessname" => $"OSD target process set to {(string.IsNullOrWhiteSpace(newVal) ? "Auto (Foreground)" : newVal)}",
            "gamingosd.corner" => $"OSD corner changed to {newVal}",
            "gamingosd.layout" => $"OSD layout changed to {newVal}",
            "gamingosd.togglehotkey" => $"OSD toggle hotkey set to {newVal}",
            "gamingosd.cyclepresethotkey" => $"OSD preset hotkey set to {newVal}",
            "gamingosd.resetstatshotkey" => $"OSD reset hotkey set to {newVal}",
            "gamingosd.togglebenchmarkhotkey" => $"OSD benchmark CSV hotkey set to {newVal}",
            "gamingosd.usethresholdcolors" => $"OSD dynamic threshold colors {ToggleStr(newVal)}",
            "gamingosd.showinlinebars" => $"OSD inline utilization bars {ToggleStr(newVal)}",
            "gamingosd.autodetectinstalledgames" => $"OSD auto-detect installed games {ToggleStr(newVal)}",
            "gamingosd.detectfullscreen3dapps" => $"OSD fullscreen 3D fallback {ToggleStr(newVal)}",
            "gamingosd.offsetx" => $"OSD horizontal margin set to {newVal} px",
            "gamingosd.offsety" => $"OSD vertical margin set to {newVal} px",
            "gamingosd.scale" => $"OSD scale set to {newVal}",
            "gamingosd.paddingpx" => $"OSD padding set to {newVal} px",
            "gamingosd.cornerradiuspx" => $"OSD corner radius set to {newVal} px",
            "gamingosd.fontfamily" => $"OSD font family set to '{newVal}'",
            "gamingosd.customfontpath" => string.IsNullOrWhiteSpace(newVal)
                ? "OSD custom font file cleared"
                : $"OSD custom font file set to '{Path.GetFileName(newVal)}'",
            "gamingosd.fontsizept" => $"OSD font size set to {newVal} pt",
            "gamingosd.fontbold" => $"OSD bold text {ToggleStr(newVal)}",
            "gamingosd.textshadow" => $"OSD text outline/shadow {ToggleStr(newVal)}",
            "gamingosd.backgroundcolor" => $"OSD background color set to {newVal}",
            "gamingosd.backgroundopacity" => $"OSD background opacity set to {newVal}",
            "gamingosd.borderopacity" => $"OSD border opacity set to {newVal}",
            "gamingosd.labelcolor" => $"OSD label color set to {newVal}",
            "gamingosd.valuecolor" => $"OSD value color set to {newVal}",
            "gamingosd.showfps" => $"OSD FPS metric {ToggleStr(newVal)}",
            "gamingosd.showonepercentlow" => $"OSD 1% Low metric {ToggleStr(newVal)}",
            "gamingosd.showzeropointonepercentlow" => $"OSD 0.1% Low metric {ToggleStr(newVal)}",
            "gamingosd.showminfps" => $"OSD Min FPS metric {ToggleStr(newVal)}",
            "gamingosd.showavgfps" => $"OSD Avg FPS metric {ToggleStr(newVal)}",
            "gamingosd.showmaxfps" => $"OSD Max FPS metric {ToggleStr(newVal)}",
            "gamingosd.showpresentmode" => $"OSD graphics API / present mode {ToggleStr(newVal)}",
            "gamingosd.showframetimems" => $"OSD frame time metric {ToggleStr(newVal)}",
            "gamingosd.showframetimegraph" => $"OSD frame-time sparkline {ToggleStr(newVal)}",
            "gamingosd.graphheightpx" => $"OSD sparkline height set to {newVal} px",
            "gamingosd.showgraphbackground" => $"OSD sparkline background {ToggleStr(newVal)}",
            "gamingosd.graphcolor" => $"OSD sparkline color set to {newVal}",
            "gamingosd.graphbackgroundcolor" => $"OSD sparkline background color set to {newVal}",
            "gamingosd.showgpuusage" => $"OSD GPU usage metric {ToggleStr(newVal)}",
            "gamingosd.showgputemp" => $"OSD GPU temperature metric {ToggleStr(newVal)}",
            "gamingosd.showgpuclock" => $"OSD GPU clock metric {ToggleStr(newVal)}",
            "gamingosd.showgpumemclock" => $"OSD GPU memory clock metric {ToggleStr(newVal)}",
            "gamingosd.showgpupower" => $"OSD GPU power metric {ToggleStr(newVal)}",
            "gamingosd.showvram" => $"OSD VRAM metric {ToggleStr(newVal)}",
            "gamingosd.showvrampct" => $"OSD VRAM percentage metric {ToggleStr(newVal)}",
            "gamingosd.showgpufan" => $"OSD GPU fan speed metric {ToggleStr(newVal)}",
            "gamingosd.showgpufanpct" => $"OSD GPU fan percentage metric {ToggleStr(newVal)}",
            "gamingosd.showcpuusage" => $"OSD CPU usage metric {ToggleStr(newVal)}",
            "gamingosd.showcputemp" => $"OSD CPU temperature metric {ToggleStr(newVal)}",
            "gamingosd.showcpuclock" => $"OSD CPU clock metric {ToggleStr(newVal)}",
            "gamingosd.showcpupower" => $"OSD CPU power metric {ToggleStr(newVal)}",
            "gamingosd.showcpufan" => $"OSD CPU fan speed metric {ToggleStr(newVal)}",
            "gamingosd.showramused" => $"OSD RAM used metric {ToggleStr(newVal)}",
            "gamingosd.showrampct" => $"OSD RAM percentage metric {ToggleStr(newVal)}",
            "gamingosd.showcommitused" => $"OSD commit charge metric {ToggleStr(newVal)}",
            "gamingosd.showdiskio" => $"OSD disk I/O metric {ToggleStr(newVal)}",
            "gamingosd.showdisktemp" => $"OSD disk temperature metric {ToggleStr(newVal)}",
            "gamingosd.shownetdown" => $"OSD network download metric {ToggleStr(newVal)}",
            "gamingosd.shownetup" => $"OSD network upload metric {ToggleStr(newVal)}",
            "gamingosd.showbatterypct" => $"OSD battery level metric {ToggleStr(newVal)}",
            "gamingosd.showbatterypower" => $"OSD battery power metric {ToggleStr(newVal)}",
            "gamingosd.showsystemclock" => $"OSD system clock {ToggleStr(newVal)}",
            "gamingosd.clockformat" => $"OSD clock format set to {newVal switch { "24h" => "24-hour", "12h" => "12-hour", _ => "Windows default" }}",
            "gamingosd.showhardwarenames" => $"OSD hardware short names {ToggleStr(newVal)}",
            "gamingosd.showlimitindicators" => $"OSD throttle/limit indicators {ToggleStr(newVal)}",
            "gamingosd.showtargetprocess" => $"OSD active process name metric {ToggleStr(newVal)}",
            "gamingosd.fpswarningthreshold" => $"OSD low FPS warning threshold set to {newVal} FPS",
            "gamingosd.fpscriticalthreshold" => $"OSD critical FPS threshold set to {newVal} FPS",
            "gamingosd.thresholdgoodcolor" => $"OSD healthy threshold color set to {newVal}",
            "gamingosd.thresholdwarningcolor" => $"OSD warning threshold color set to {newVal}",
            "gamingosd.thresholdcriticalcolor" => $"OSD critical threshold color set to {newVal}",
            _ when normPath.StartsWith("gamingosd.groupcolors.", StringComparison.Ordinal) =>
                $"OSD {CapitalizeGroupName(path[22..])} metric color changed from {oldVal} to {newVal}",
            "gamingosd.enableexclusivefullscreenhook" => $"OSD Exclusive Fullscreen hook {ToggleStr(newVal)}",
            "gamingosd.hidefromscreenshots" => $"OSD hide from screenshots & capture {ToggleStr(newVal)}",
            "gamingosd.savedpresets" => "OSD saved custom presets updated",
            "gamingosd.pergamepresets" => "OSD per-game preset overrides updated",
            "gamingosd.hotkeycyclepresets" => "OSD hotkey preset cycle order updated",
            _ when normPath.StartsWith("gamingosd.customgamefolders", StringComparison.Ordinal) => "OSD custom game folders updated",
            _ when normPath.StartsWith("gamingosd.includedprocesses", StringComparison.Ordinal) => "OSD included process rules updated",
            _ when normPath.StartsWith("gamingosd.excludedprocesses", StringComparison.Ordinal) => "OSD excluded process rules updated",
            "overlay.visible" => newVal.Equals("true", StringComparison.OrdinalIgnoreCase)
                ? "Taskbar overlay turned on" : "Taskbar overlay turned off",
            "overlay.placement" => $"Position changed to {newVal}",
            "overlay.placementoffset" => $"Offset changed to {newVal} px",
            "overlay.opacity" => $"Opacity changed to {newVal}%",
            "overlay.scalepct" => $"Scale changed to {newVal}%",
            "overlay.fontsizepx" => $"Font size changed to {newVal} px",
            "overlay.fontbold" => $"Bold font {ToggleStr(newVal)}",
            "overlay.labelcolor" => $"Label color changed to {newVal}",
            "overlay.valuecolor" => $"Value color changed to {newVal}",
            "overlay.bgcolor" => $"Background color changed to {newVal}",
            "overlay.showtoastnotif" => $"Toast notifications {ToggleStr(newVal)}",
            "overlay.flashoverlay" => $"Flashing alerts {ToggleStr(newVal)}",
            "overlay.showlabels" => newVal.Equals("true", StringComparison.OrdinalIgnoreCase)
                ? "Labels shown" : "Labels hidden",
            "overlay.doubleclickaction" => newVal.ToLowerInvariant() switch
            {
                "taskmanager" => "Double-click action set to Task Manager",
                "none" => "Double-click action set to None",
                _ => "Double-click action set to Open Settings",
            },
            "overlay.followwindowstheme" => $"Follow Windows theme {ToggleStr(newVal)}",
            "overlay.displaymode" => newVal.ToLowerInvariant() switch
            {
                "primary" => "Overlay display mode set to Primary Display",
                "secondary" => "Overlay display mode set to Secondary Displays",
                "all" => "Overlay display mode set to All Displays",
                "custom" => "Overlay display mode set to Custom Displays",
                _ => $"Overlay display mode set to {newVal}",
            },
            "overlay.enableddisplays" => FormatEnabledDisplaysChange(newVal),
            "overlay.taskbarspaceconstrained" or "overlay.availableslotwidth" => "",
            OverlayLayoutPresetPath => $"Layout preset updated to '{GetPresetDisplayName(newVal)}'",
            OverlayColumnsPath or OverlayRow1Path or OverlayMetricsPath => FormatOverlayLayoutChange(oldVal, newVal),
            _ when normPath.StartsWith("overlay.metriccolors.", StringComparison.Ordinal) =>
                $"Metric '{GetMetricName(path[21..])}' color changed from {oldVal} to {newVal}",
            _ when normPath.StartsWith("overlay.groupcolors.", StringComparison.Ordinal) =>
                $"{char.ToUpperInvariant(path[20]) + path[21..]} group color changed from {oldVal} to {newVal}",
            _ when normPath.StartsWith("overlay.usercustomized", StringComparison.Ordinal) =>
                "", // Internal tracking array; avoid redundant logging
            _ => null
        };
    }

    private static string FormatEnabledDisplaysChange(string rawValue)
    {
        try
        {
            string[]? ids = JsonSerializer.Deserialize<string[]>(rawValue);
            if (ids is { Length: > 0 })
            {
                IEnumerable<string> labels = ids.Select(id =>
                    string.Equals(id, "primary", StringComparison.OrdinalIgnoreCase)
                        ? "Primary Display"
                        : id.Replace(@"\\.\", string.Empty, StringComparison.Ordinal));
                return $"Enabled displays set to {string.Join(", ", labels)}";
            }
        }
        catch (JsonException ex)
        {
            Log.Debug(ex, "Enabled displays value is not a JSON array; falling back to raw value");
        }

        return $"Enabled displays set to {rawValue}";
    }

    private static string? FormatAppearanceAlertsOrUpdatesChange(string normPath, string newVal)
    {
        return normPath switch
        {
            "windowtheme" => $"Window theme changed to {newVal}",
            "alerts.enabled" => $"Alerts {ToggleStr(newVal)}",
            "alerts.alertcputemp" => $"CPU temperature alert {ToggleStr(newVal)}",
            "alerts.alertgputemp" => $"GPU temperature alert {ToggleStr(newVal)}",
            "alerts.alertcpuusage" => $"CPU usage alert {ToggleStr(newVal)}",
            "alerts.alertramusage" => $"RAM usage alert {ToggleStr(newVal)}",
            "alerts.alertgpuusage" => $"GPU usage alert {ToggleStr(newVal)}",
            "alerts.alertgpuvram" => $"GPU VRAM alert {ToggleStr(newVal)}",
            "alerts.alertbatterylow" => $"Battery low alert {ToggleStr(newVal)}",
            "alerts.alertcpufreq" => $"CPU frequency alert {ToggleStr(newVal)}",
            "alerts.alertcpupower" => $"CPU power alert {ToggleStr(newVal)}",
            "alerts.alertgpufreq" => $"GPU frequency alert {ToggleStr(newVal)}",
            "alerts.alertgpupower" => $"GPU power alert {ToggleStr(newVal)}",
            "alerts.alertgpuawakeonbattery" => $"dGPU awake on battery alert {ToggleStr(newVal)}",
            "alerts.alertnetdaily" => $"Daily network limit alert {ToggleStr(newVal)}",
            "alerts.alertnetmonthly" => $"Monthly network limit alert {ToggleStr(newVal)}",
            "alerts.fireoncepersession" => $"Fire alerts only once per session {ToggleStr(newVal)}",
            "alerts.cputempmaxc" => $"CPU temp threshold set to {newVal}°C",
            "alerts.gputempmaxc" => $"GPU temp threshold set to {newVal}°C",
            "alerts.cpuusagemaxpct" => $"CPU usage threshold set to {newVal}%",
            "alerts.ramusagemaxpct" => $"RAM usage threshold set to {newVal}%",
            "alerts.gpuusagemaxpct" => $"GPU usage threshold set to {newVal}%",
            "alerts.gpuvrammaxmb" => $"GPU VRAM threshold set to {newVal} MB",
            "alerts.batterylowpct" => $"Low battery threshold set to {newVal}%",
            "alerts.cpufreqminmhz" => $"CPU frequency threshold set to {newVal} MHz",
            "alerts.cpupowermaxw" => $"CPU power threshold set to {newVal} W",
            "alerts.gpufreqminmhz" => $"GPU frequency threshold set to {newVal} MHz",
            "alerts.gpupowermaxw" => $"GPU power threshold set to {newVal} W",
            "alerts.netdailymaxgb" => $"Daily network limit set to {newVal} GB",
            "alerts.netmonthlymaxgb" => $"Monthly network limit set to {newVal} GB",
            "alerts.sustainedsecs" => $"Alert sustained duration set to {newVal}s",
            "alerts.cooldownsecs" => $"Alert cooldown set to {newVal}s",
            "alerts.showtoastnotif" => $"Alert toast notifications {ToggleStr(newVal)}",
            "alerts.flashoverlay" => $"Alert overlay flashing {ToggleStr(newVal)}",
            "netusage.enabled" => $"Network usage tracking {ToggleStr(newVal)}",
            "updates.includeprereleases" => $"Include pre-release builds {ToggleStr(newVal)}",
            "updates.checkfrequency" => newVal.Length > 0 ? $"Update check frequency set to {char.ToUpperInvariant(newVal[0]) + newVal[1..]}" : "Update check frequency changed",
            "updates.userexplicitlysetincludeprereleases" => "",
            _ => null
        };
    }

    private static string ToggleStr(string newVal)
    {
        return newVal.Equals("true", StringComparison.OrdinalIgnoreCase) ? EnabledStr : DisabledStr;
    }

    private static string GetPresetDisplayName(string presetId)
    {
        return presetId.Trim('"').Trim().ToLowerInvariant() switch
        {
            "default" => "Default",
            "gaming" => "Gaming",
            "compact" => "Compact",
            "full" => "Full Telemetry",
            "custom" => "Custom",
            _ when presetId.Trim('"').Trim().Length > 0 => char.ToUpperInvariant(presetId.Trim('"').Trim()[0]) + presetId.Trim('"').Trim()[1..],
            _ => "Custom"
        };
    }

    private static List<string> ConsolidateLayoutDiff(List<(string Path, string OldVal, string NewVal)> layoutChanges)
    {
        List<string> result = [];
        (string Path, string OldVal, string NewVal) presetChange = layoutChanges.FirstOrDefault(c => c.Path.Equals(OverlayLayoutPresetPath, StringComparison.OrdinalIgnoreCase));
        (string Path, string OldVal, string NewVal) rowChange = layoutChanges.FirstOrDefault(c => c.Path.Equals(OverlayColumnsPath, StringComparison.OrdinalIgnoreCase)
                                                       || c.Path.Equals(OverlayRow1Path, StringComparison.OrdinalIgnoreCase)
                                                       || c.Path.Equals(OverlayMetricsPath, StringComparison.OrdinalIgnoreCase));

        bool hasPreset = !string.IsNullOrEmpty(presetChange.Path);
        bool hasRow = !string.IsNullOrEmpty(rowChange.Path);

        if (hasPreset)
        {
            string cleanNewPreset = presetChange.NewVal.Trim('"').Trim();

            if (!cleanNewPreset.Equals("custom", StringComparison.OrdinalIgnoreCase))
            {
                result.Add($"Layout preset updated to '{GetPresetDisplayName(cleanNewPreset)}'");
                return result;
            }

            if (hasRow)
            {
                string rowDetails = FormatCustomLayoutDetails(rowChange.OldVal, rowChange.NewVal);
                if (!string.IsNullOrWhiteSpace(rowDetails))
                {
                    result.Add($"Layout preset updated to 'Custom' ({rowDetails})");
                    return result;
                }
            }

            result.Add("Layout preset updated to 'Custom'");
            return result;
        }

        if (hasRow)
        {
            string rowMsg = FormatOverlayLayoutChange(rowChange.OldVal, rowChange.NewVal);
            if (!string.IsNullOrWhiteSpace(rowMsg))
            {
                result.Add(rowMsg);
            }
        }

        return result;
    }

    private static string FormatCustomLayoutDetails(string oldVal, string newVal)
    {
        List<string> newIds = ParseMetricIds(newVal);
        List<string> oldIds = ParseMetricIds(oldVal);

        if (newIds.Count == 0)
        {
            return "cleared";
        }

        List<string> added = [.. newIds.Except(oldIds).Select(GetMetricName)];
        List<string> removed = [.. oldIds.Except(newIds).Select(GetMetricName)];

        return (added.Count, removed.Count) switch
        {
            ( > 0, 0) => $"Added {string.Join(", ", added)}",
            ( > 0, > 0) => $"Added {string.Join(", ", added)}, Removed {string.Join(", ", removed)}",
            (0, > 0) => $"Removed {string.Join(", ", removed)}",
            _ => !oldIds.SequenceEqual(newIds) ? "Metrics layout reordered" : string.Empty,
        };
    }

    private static string GetMetricName(string metricId)
    {
        return metricId.ToLowerInvariant() switch
        {
            "cpu_pct" => "CPU Usage",
            "cpu_temp" => "CPU Temperature",
            "cpu_freq" => "CPU Frequency",
            "cpu_power" => "CPU Power",
            "cpu_fan" => "CPU Fan",
            "ram_pct" => "RAM Usage %",
            "ram_used" => "RAM Used",
            "gpu_pct" => "GPU Usage",
            "gpu_temp" => "GPU Temperature",
            "gpu_vram" => "GPU VRAM",
            "gpu_freq" => "GPU Frequency",
            "gpu_power" => "GPU Power",
            "gpu_fan" => "GPU Fan",
            "net_down" => "Download Speed",
            "net_up" => "Upload Speed",
            "net_total" => "Total Network Usage",
            "battery_pct" => "Battery %",
            "battery_rate" => "Battery Rate",
            _ when metricId.StartsWith("disk_", StringComparison.OrdinalIgnoreCase) => GetDiskMetricName(metricId),
            _ when Metrics.AllMetricsById.TryGetValue(metricId, out MetricDescriptor? desc) && !string.IsNullOrWhiteSpace(desc.FullLabel) => desc.FullLabel,
            _ => metricId
        };
    }

    private static string GetDiskMetricName(string metricId)
    {
        int last = metricId.LastIndexOf('_');
        if (last <= 5)
        {
            return metricId;
        }

        string diskPart = metricId[5..last];
        string aspectRaw = metricId[(last + 1)..];
        string aspect = char.ToUpperInvariant(aspectRaw[0]) + aspectRaw[1..].ToLowerInvariant();

        if (diskPart.StartsWith("disk", StringComparison.OrdinalIgnoreCase) && int.TryParse(diskPart[4..], out int idx))
        {
            List<DiskInfo>? disks = SystemInfo.GetAllDisks();
            if (disks is not null && disks.Count > 0)
            {
                List<(string?, string?)> archPairs = [.. disks.Select(d => ((string?)d.DisplayType, (string?)d.BusType))];
                List<string> labels = HardwareMonitor.ComputeDiskArchitectureLabels(archPairs);
                if (idx >= 0 && idx < labels.Count)
                {
                    return $"{labels[idx]} {aspect}";
                }
            }

            return Metrics.AllMetricsById.TryGetValue(metricId, out MetricDescriptor? desc) && !string.IsNullOrWhiteSpace(desc.FullLabel)
                && !desc.FullLabel.StartsWith("DISK", StringComparison.OrdinalIgnoreCase)
                ? desc.FullLabel
                : $"Disk {idx + 1} {aspect}";
        }

        return FormatFallbackDiskMetricName(metricId);
    }

    private static string FormatFallbackDiskMetricName(string metricId)
    {
        string[] parts = metricId.Split('_', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 3)
        {
            string diskPart = parts[1];
            string aspect = char.ToUpperInvariant(parts[2][0]) + parts[2][1..].ToLowerInvariant();
            return diskPart.StartsWith("disk", StringComparison.OrdinalIgnoreCase) && int.TryParse(diskPart[4..], out int idx)
                ? $"Disk {idx + 1} {aspect}"
                : $"{diskPart.ToUpperInvariant()} {aspect}";
        }
        return $"Disk {metricId[5..]}";
    }

    private static List<string> ParseMetricIds(string val)
    {
        List<string> metricIds = [];
        if (string.IsNullOrWhiteSpace(val))
        {
            return metricIds;
        }

        string trimmed = val.Trim();

        if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
        {
            if (TryParseJsonMetricIds(trimmed, metricIds))
            {
                return metricIds;
            }

            trimmed = trimmed.Trim('[', ']');
        }

        AddDelimitedMetricIds(trimmed, metricIds);
        return metricIds;
    }

    private static bool TryParseJsonMetricIds(string json, List<string> metricIds)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                return false;
            }

            foreach (JsonElement elem in doc.RootElement.EnumerateArray())
            {
                ExtractMetricIdsFromElement(elem, metricIds);
            }
            return true;
        }
        catch (JsonException ex)
        {
            Log.Debug(ex, "Failed to parse metrics layout as JSON; falling back to delimiter split");
            return false;
        }
    }

    private static void ExtractMetricIdsFromElement(JsonElement elem, List<string> metricIds)
    {
        if (elem.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement inner in elem.EnumerateArray())
            {
                AddMetricIdIfValid(inner.GetString(), metricIds);
            }
            return;
        }

        AddMetricIdIfValid(elem.GetString(), metricIds);
    }

    private static void AddMetricIdIfValid(string? id, List<string> metricIds)
    {
        if (!string.IsNullOrWhiteSpace(id))
        {
            metricIds.Add(id.Trim());
        }
    }

    private static void AddDelimitedMetricIds(string text, List<string> metricIds)
    {
        string[] parts = text.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        metricIds.AddRange(parts.Select(p => p.Trim('"', '\'')).Where(p => !string.IsNullOrWhiteSpace(p)));
    }

    private static string FormatOverlayLayoutChange(string oldVal, string newVal)
    {
        List<string> newIds = ParseMetricIds(newVal);
        List<string> oldIds = ParseMetricIds(oldVal);

        if (newIds.Count == 0)
        {
            return "Metrics layout cleared (0 metrics)";
        }

        // If oldVal was empty or unparseable, format as configured/updated count
        if (oldIds.Count == 0)
        {
            IEnumerable<string> names = newIds.Select(GetMetricName);
            string metricPlural = newIds.Count == 1 ? "metric" : "metrics";
            return $"Metrics layout updated ({newIds.Count} {metricPlural} - {string.Join(", ", names)})";
        }

        List<string> added = [.. newIds.Except(oldIds).Select(GetMetricName)];
        List<string> removed = [.. oldIds.Except(newIds).Select(GetMetricName)];

        if (added.Count > 0 && removed.Count == 0)
        {
            string metricPlural = added.Count == 1 ? "metric" : "metrics";
            return $"Added {metricPlural} to overlay ({string.Join(", ", added)})";
        }

        string removedPlural = removed.Count == 1 ? "metric" : "metrics";
        return (added.Count, removed.Count) switch
        {
            (0, > 0) => $"Removed {removedPlural} from overlay ({string.Join(", ", removed)})",
            ( > 0, _) => $"Metrics layout updated (Added {string.Join(", ", added)}, Removed {string.Join(", ", removed)})",
            _ => !oldIds.SequenceEqual(newIds) ? "Metrics layout reordered" : string.Empty,
        };
    }

    // Title-bar & caption buttons
    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            WindowState = WindowState == WindowState.Maximized
                ? WindowState.Normal : WindowState.Maximized;
            return;
        }
        if (SkipDragMoveForTesting)
        {
            return;
        }

        if (e.ButtonState == MouseButtonState.Pressed)
        {
            try
            {
                DragMove();
            }
            catch (InvalidOperationException ex)
            {
                Log.Debug(ex, "DragMove ignored due to window or mouse capture state");
            }
        }
    }

    /// <summary>Closes the settings configuration window.</summary>
    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    // Disposal
    protected override void OnClosed(EventArgs e)
    {
        try
        {
            NetworkChange.NetworkAddressChanged -= OnNetworkAddressChanged;
            TrafficHistoryStore.HistoryUpdated -= OnHistoryUpdated;
            _nicDebounceTimer?.Dispose();
            _trafficTodayTimer?.Dispose();
            if (_appUsageTimer != null)
            {
                _appUsageTimer.Stop();
                _appUsageTimer.Tick -= OnAppUsageTick;
            }

            // Properly dispose WebView2 to prevent phantom COM objects
            if (_webViewReady)
            {
                try
                {
                    WebView?.Dispose();
                }
                catch (Exception ex)
                {
                    Log.Debug(ex, "WebView2 disposal error during OnClosed");
                }
            }

            try
            {
                NativeMethods.EmptyWorkingSet(Process.GetCurrentProcess().Handle);
            }
            catch (Exception ex)
            {
                Log.Debug(ex, "Failed to trim working set after Settings closed");
            }
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "SettingsShell cleanup error during OnClosed");
        }
        finally
        {
            base.OnClosed(e);
        }
    }

    public void Dispose()
    {
        _nicDebounceTimer?.Dispose();
        _trafficTodayTimer?.Dispose();
        if (_webViewReady)
        {
            WebView?.Dispose();
        }
    }
}