using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Livia.Services;
using Livia.Services.Input;
using Livia.UI;
using Livia.UI.Controls;
using Livia.Utils;

namespace AntiAfk;

public sealed class MainWindow : CommonWindow
{
    // -------------------------------------------------------------------------
    // Services
    // -------------------------------------------------------------------------

    private readonly InputSimulationService _inputSim = new();
    private readonly HotkeyService _hotkeys;
    private RobloxLogMonitor? _logMonitor;

    // -------------------------------------------------------------------------
    // Configuration
    // -------------------------------------------------------------------------

    private volatile bool _autoClickEnabled = true;
    private volatile bool _moveMouseEnabled = true;
    private volatile bool _rejoinEnabled = false;

    private int _autoClickIntervalSeconds = 60;
    private int _moveMouseIntervalSeconds = 60;

    private int _rejoinIntervalSeconds = 60;
    private const int RejoinRetryDelaySeconds = 10;
    private int _rejoinRetries = 3;
    private bool _rejoinFailShutdown = true;

    // -------------------------------------------------------------------------
    // Application State
    // -------------------------------------------------------------------------

    private CancellationTokenSource? _cts;

    private volatile bool _isRunning;
    private int _rejoinState;

    private bool IsRejoining => Volatile.Read(ref _rejoinState) != 0;

    private readonly object _gameLock = new();

    private string _jobId = "";
    private string _placeId = "";

    // -------------------------------------------------------------------------
    // UI
    // -------------------------------------------------------------------------

    private TextBox _debugLog = null!;

    // -------------------------------------------------------------------------
    // Construction
    // -------------------------------------------------------------------------

    public MainWindow()
        : base(CreateWindowOptions())
    {
        Body = BuildContent();

        StatusBar.SetStatus(
            "Status: Suspended (Press F6 to toggle)",
            Color.FromRgb(50, 50, 50));

        _hotkeys = new HotkeyService(this);

        _hotkeys.Register(
            VirtualKeys.F6,
            ModifierKeys.ModNoRepeat,
            ToggleMacro);

        _hotkeys.Register(
            VirtualKeys.Escape,
            ModifierKeys.None,
            () => SystemUtils.AbortSystemShutdown());
    }

    private static CommonWindowOptions CreateWindowOptions()
    {
        return new CommonWindowOptions
        {
            Title = "General | Anti-AFK",
            Header = "Anti-AFK",
            HeaderIcon = "⌨️",
            Author = "by angelina",
            Width = 440,
            Height = 640,
            Topmost = true
        };
    }

    // -------------------------------------------------------------------------
    // Window Lifetime
    // -------------------------------------------------------------------------

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        _logMonitor = new RobloxLogMonitor();

        _logMonitor.Start(
            new Dictionary<RobloxLogPattern, Action<Match>>
            {
                // Extract the JobId and PlaceId from the Roblox joining log.
                [RobloxLogPattern.JoiningGame] = OnGameJoined,
            });

        // Recover the latest game-joining entry from existing Roblox logs.
        // This allows Auto Rejoin to work even if AntiAfk starts after joining a game.
        RobloxLogMatch? latestGame =
            _logMonitor.FindLatest(RobloxLogPattern.JoiningGame);

        if (latestGame != null)
        {
            Log($"Recovered historical game entry from: {latestGame.FilePath}");
            Log($"Entry timestamp: {latestGame.Timestamp:O}");

            OnGameJoined(latestGame.Match);
        }
        else
        {
            Log("WARN: No historical game-joining entry found.");
        }

        Log("Roblox log monitor started.");
    }

    protected override void OnClosed(EventArgs e)
    {
        _hotkeys.Dispose();

        _cts?.Cancel();
        _cts?.Dispose();

        _logMonitor?.Dispose();

        base.OnClosed(e);
    }

    // -------------------------------------------------------------------------
    // UI Construction
    // -------------------------------------------------------------------------

    private UIElement BuildContent() => BuildTabs();

    private TabControl BuildTabs()
    {
        var tabs = new TabControl
        {
            Margin = new Thickness(12, 10, 12, 10),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Template = CreateTabControlTemplate()
        };

        tabs.Items.Add(BuildMainTab());
        tabs.Items.Add(BuildDebugTab());
        tabs.Items.Add(BuildHelpTab());
        tabs.Items.Add(BuildCreditsTab());

        return tabs;
    }

    private static ControlTemplate CreateTabControlTemplate()
    {
        var template = new ControlTemplate(typeof(TabControl));
        var panel = new FrameworkElementFactory(typeof(DockPanel));

        var headerPanel = new FrameworkElementFactory(typeof(StackPanel));

        headerPanel.SetValue(
            StackPanel.OrientationProperty,
            Orientation.Horizontal);

        headerPanel.SetValue(
            DockPanel.DockProperty,
            Dock.Top);

        headerPanel.SetValue(
            FrameworkElement.HorizontalAlignmentProperty,
            HorizontalAlignment.Center);

        headerPanel.SetValue(
            FrameworkElement.MarginProperty,
            new Thickness(0, 0, 0, 10));

        headerPanel.SetValue(
            StackPanel.IsItemsHostProperty,
            true);

        var content = new FrameworkElementFactory(typeof(ContentPresenter));

        content.SetValue(
            DockPanel.DockProperty,
            Dock.Bottom);

        content.SetValue(
            ContentPresenter.ContentSourceProperty,
            "SelectedContent");

        panel.AppendChild(headerPanel);
        panel.AppendChild(content);

        template.VisualTree = panel;

        return template;
    }

    // -------------------------------------------------------------------------
    // Main Tab
    // -------------------------------------------------------------------------

    private TabItem BuildMainTab()
    {
        var tab = CommonTab.Create("Main", Theme);

        var stack = new StackPanel
        {
            Margin = new Thickness(5)
        };

        stack.Children.Add(CreateSectionHeader("AUTO CLICK"));

        stack.Children.Add(
            CommonSegmentedToggle.CreateRow(
                "Auto Click:",
                _autoClickEnabled,
                enabled =>
                {
                    _autoClickEnabled = enabled;
                    Log($"Auto Click: {enabled}");
                },
                Theme));

        stack.Children.Add(
            CommonIntegerInput.CreateRow(
                "Click Interval (seconds):",
                _autoClickIntervalSeconds,
                value =>
                {
                    _autoClickIntervalSeconds = value;
                    Log($"Click interval: {value}s");
                },
                Theme,
                validator: value => value > 0));

        stack.Children.Add(CreateSectionHeader("MOVE MOUSE"));

        stack.Children.Add(
            CommonSegmentedToggle.CreateRow(
                "Move Mouse:",
                _moveMouseEnabled,
                enabled =>
                {
                    _moveMouseEnabled = enabled;
                    Log($"Move Mouse: {enabled}");
                },
                Theme));

        stack.Children.Add(
            CommonIntegerInput.CreateRow(
                "Movement Interval (seconds):",
                _moveMouseIntervalSeconds,
                value =>
                {
                    _moveMouseIntervalSeconds = value;
                    Log($"Movement interval: {value}s");
                },
                Theme,
                validator: value => value > 0));

        stack.Children.Add(CreateSectionHeader("REJOIN"));

        stack.Children.Add(
            CommonSegmentedToggle.CreateRow(
                "Auto Rejoin:",
                _rejoinEnabled,
                enabled =>
                {
                    _rejoinEnabled = enabled;
                    Log($"Auto Rejoin: {enabled}");
                },
                Theme));

        stack.Children.Add(
            CommonIntegerInput.CreateRow(
                "Rejoin Interval (seconds):",
                _rejoinIntervalSeconds,
                value =>
                {
                    _rejoinIntervalSeconds = value;
                    Log($"Rejoin interval: {value}s");
                },
                Theme,
                validator: value => value > 0));

        stack.Children.Add(
            CommonIntegerInput.CreateRow(
                "Max Rejoin Retries:",
                _rejoinRetries,
                value =>
                {
                    _rejoinRetries = value;
                    Log($"Max rejoin retries: {value}");
                },
                Theme,
                validator: value => value > 0));

        stack.Children.Add(
            CommonSegmentedToggle.CreateRow(
                "Shutdown on Rejoin Failed:",
                _rejoinFailShutdown,
                enabled =>
                {
                    _rejoinFailShutdown = enabled;
                    Log($"Shutdown on rejoin failed: {enabled}");
                },
                Theme));

        tab.Content = stack;

        return tab;
    }

    private TextBlock CreateSectionHeader(string text)
    {
        return new TextBlock
        {
            Text = text,
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Theme.MutedText),
            Margin = new Thickness(0, 10, 0, 12)
        };
    }

    // -------------------------------------------------------------------------
    // Debug Tab
    // -------------------------------------------------------------------------

    private TabItem BuildDebugTab()
    {
        var tab = CommonTab.Create("Debug", Theme);

        var card = new Border
        {
            Background = new SolidColorBrush(Theme.SurfaceDark),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(6),
            BorderBrush = new SolidColorBrush(Theme.Border),
            BorderThickness = new Thickness(1)
        };

        CommonScrollBar.Apply(card, Theme);

        _debugLog = new TextBox
        {
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = Brushes.Transparent,
            Foreground = new SolidColorBrush(
                Color.FromRgb(180, 200, 180)),
            FontFamily = new FontFamily("Consolas, Courier New, Monospace"),
            FontSize = 11,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(4)
        };

        card.Child = _debugLog;
        tab.Content = card;

        return tab;
    }

    // -------------------------------------------------------------------------
    // Help Tab
    // -------------------------------------------------------------------------

    private TabItem BuildHelpTab()
    {
        var tab = CommonTab.Create("Help", Theme);

        var card = new Border
        {
            Background = new SolidColorBrush(Theme.Surface),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(15),
            BorderBrush = new SolidColorBrush(Theme.Border),
            BorderThickness = new Thickness(1)
        };

        var stack = new StackPanel();

        stack.Children.Add(
            CommonHelpStep.Create(
                "1",
                "Enable any combination of the three anti-afk methods: Auto Click, Move Mouse and Auto Rejoin.",
                Theme));

        stack.Children.Add(
            CommonHelpStep.Create(
                "2",
                "Configure the interval for each enabled routine.",
                Theme));

        stack.Children.Add(
            CommonHelpStep.Create(
                "3",
                "Press F6 to start or stop the macro.",
                Theme));

        stack.Children.Add(
            CommonHelpStep.Create(
                "4",
                "Auto Rejoin uses the latest JobId and PlaceId detected in the Roblox log.",
                Theme));

        card.Child = stack;
        tab.Content = card;

        return tab;
    }

    // -------------------------------------------------------------------------
    // Credits Tab
    // -------------------------------------------------------------------------

    private TabItem BuildCreditsTab()
    {
        var tab = CommonTab.Create("Credits", Theme);

        var card = new Border
        {
            Background = new SolidColorBrush(Theme.Surface),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(15),
            BorderBrush = new SolidColorBrush(Theme.Border),
            BorderThickness = new Thickness(1)
        };

        var stack = new StackPanel();

        stack.Children.Add(new TextBlock
        {
            Text = "DEVELOPMENT",
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Theme.MutedText),
            Margin = new Thickness(0, 0, 0, 4)
        });

        stack.Children.Add(new TextBlock
        {
            Text = "Created by Angelina <github.com/AlinaWan>",
            FontSize = 12,
            Margin = new Thickness(0, 0, 0, 15)
        });

        stack.Children.Add(new TextBlock
        {
            Text = "SPECIAL THANKS",
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Theme.MutedText),
            Margin = new Thickness(0, 0, 0, 4)
        });

        stack.Children.Add(new TextBlock
        {
            Text = "Contributors & Testers",
            FontSize = 12,
            Margin = new Thickness(0, 0, 0, 15)
        });

        stack.Children.Add(new TextBlock
        {
            Text = "LICENSE",
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Theme.MutedText),
            Margin = new Thickness(0, 0, 0, 4)
        });

        stack.Children.Add(new TextBlock
        {
            Text = "MIT | Copyright (c) 2026 Angelina",
            FontSize = 12
        });

        card.Child = stack;
        tab.Content = card;

        return tab;
    }

    // -------------------------------------------------------------------------
    // Status / Logging
    // -------------------------------------------------------------------------

    private void SetStatus(string text, Color color)
    {
        Dispatcher.InvokeAsync(() =>
            StatusBar.SetStatus(text, color));
    }

    private void Log(string message)
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (_debugLog == null)
                return;

            var time = DateTime.Now.ToString("HH:mm:ss");
            var line = $"[{time}] {message}{Environment.NewLine}";

            _debugLog.Text = line + _debugLog.Text;

            if (_debugLog.Text.Length > 10000)
                _debugLog.Text = _debugLog.Text[..10000];
        });
    }

    // -------------------------------------------------------------------------
    // Roblox Log Monitoring
    // -------------------------------------------------------------------------

    private void OnGameJoined(Match match)
    {
        string jobId = match.Groups[1].Value;
        string placeId = match.Groups[2].Value;

        lock (_gameLock)
        {
            _jobId = jobId;
            _placeId = placeId;
        }

        Log($"Game detected. JobId: {jobId}");
        Log($"PlaceId: {placeId}");
    }

    // -------------------------------------------------------------------------
    // Rejoin
    // -------------------------------------------------------------------------

    private async Task RejoinLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            if (!_rejoinEnabled)
            {
                await Task.Delay(250, token);
                continue;
            }

            await Task.Delay(
                TimeSpan.FromSeconds(_rejoinIntervalSeconds),
                token);

            if (!_rejoinEnabled)
                continue;

            // Only one rejoin sequence may execute at a time.
            if (Interlocked.CompareExchange(ref _rejoinState, 1, 0) != 0)
                continue;

            await HandleRejoinAsync(token);
        }
    }

    private async Task HandleRejoinAsync(CancellationToken token)
    {
        bool rejoinedSuccessfully = false;

        try
        {
            Log("Pausing mouse input routines to rejoin.");

            SetStatus(
                "Status: Reconnecting to Roblox...",
                Theme.Warning);

            string jobId;
            string placeId;

            lock (_gameLock)
            {
                jobId = _jobId;
                placeId = _placeId;
            }

            if (string.IsNullOrWhiteSpace(jobId) ||
                string.IsNullOrWhiteSpace(placeId))
            {
                Log("ERROR: No valid JobId or PlaceId has been detected.");
                SetStatus("Status: Rejoin Failed", Theme.Error);

                if (_rejoinFailShutdown)
                {
                    SystemUtils.InitiateSystemShutdown(
                        30,
                        "Shutting down due to rejoin failure. Press Esc to abort.");
                }

                return;
            }

            string rejoinUrl =
                $"https://www.roblox.com/games/start?placeId={placeId}&jobId={jobId}";

            Log($"Rejoin URL: {rejoinUrl}");

            int maxAttempts = _rejoinRetries;
            TimeSpan detectionTimeout = TimeSpan.FromSeconds(60);

            Process? newProcess = null;

            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                token.ThrowIfCancellationRequested();

                Log($"Rejoin attempt {attempt} of {maxAttempts}...");

                int oldPid = GetRobloxProcessId();

                if (attempt > 1)
                {
                    Log($"Waiting {RejoinRetryDelaySeconds}s before retry...");

                    await Task.Delay(
                        TimeSpan.FromSeconds(RejoinRetryDelaySeconds),
                        token);
                }

                Process.Start(new ProcessStartInfo
                {
                    FileName = rejoinUrl,
                    UseShellExecute = true
                });

                Log("Waiting for Roblox process to reload...");

                DateTime startTime = DateTime.UtcNow;

                while (newProcess == null &&
                       DateTime.UtcNow - startTime < detectionTimeout)
                {
                    token.ThrowIfCancellationRequested();

                    await Task.Delay(1000, token);

                    var process = Process
                        .GetProcessesByName("RobloxPlayerBeta")
                        .FirstOrDefault();

                    if (process == null)
                        continue;

                    if (process.Id != oldPid)
                    {
                        process.Refresh();

                        if (process.MainWindowHandle != IntPtr.Zero)
                            newProcess = process;
                        else
                            process.Dispose();
                    }
                    else
                    {
                        process.Dispose();
                    }
                }

                if (newProcess != null)
                    break;

                Log($"Attempt {attempt} timed out waiting for new process.");
            }

            if (newProcess == null)
            {
                Log($"ERROR: Failed to detect a new Roblox instance after {maxAttempts} attempts.");

                SetStatus("Status: Rejoin Failed", Theme.Error);

                if (_rejoinFailShutdown)
                {
                    SystemUtils.InitiateSystemShutdown(
                        30,
                        "Shutting down due to rejoin failure. Press Esc to abort.");
                }

                return;
            }

            using (newProcess)
            {
                rejoinedSuccessfully = true;

                Log($"New Roblox instance detected (PID: {newProcess.Id}).");
                Log("Waiting for game load...");

                await Task.Delay(20000, token);

                newProcess.Refresh();

                if (!WindowUtils.ForceFocusWindow(newProcess.MainWindowHandle))
                {
                    Log("WARN: Failed to focus Roblox window.");
                }
                else
                {
                    Log("Roblox window focused.");
                }
            }

            Log("Rejoin completed successfully.");
            SetStatus("Status: Running", Theme.Success);
        }
        catch (OperationCanceledException)
        {
            Log("Rejoin cancelled.");
        }
        catch (Exception ex)
        {
            Log($"ERROR: Rejoin failed: {ex.Message}");

            SetStatus("Status: Rejoin Failed", Theme.Error);

            if (_rejoinFailShutdown && _isRunning)
            {
                SystemUtils.InitiateSystemShutdown(
                    30,
                    "Shutting down due to rejoin failure. Press Esc to abort.");
            }
        }
        finally
        {
            // Only resume input routines after a successful rejoin.
            // A failed rejoin leaves them paused.
            if (rejoinedSuccessfully)
            {
                Interlocked.Exchange(ref _rejoinState, 0);

                if (_isRunning && !token.IsCancellationRequested)
                {
                    Log("Input routines resumed.");
                    SetStatus("Status: Running", Theme.Success);
                }
            }
        }
    }

    private static int GetRobloxProcessId()
    {
        var process = Process
            .GetProcessesByName("RobloxPlayerBeta")
            .FirstOrDefault();

        if (process == null)
            return 0;

        int id = process.Id;
        process.Dispose();

        return id;
    }

    // -------------------------------------------------------------------------
    // Macro Control
    // -------------------------------------------------------------------------

    private void ToggleMacro()
    {
        if (_isRunning)
        {
            _cts?.Cancel();
            return;
        }

        _cts?.Dispose();
        _cts = new CancellationTokenSource();

        _isRunning = true;

        SetStatus("F6: Start/Stop | Status: Running", Theme.Success);

        Log("Anti-AFK started.");

        Log(
            $"Auto Click: {_autoClickEnabled}, Interval: {_autoClickIntervalSeconds}s");

        Log(
            $"Move Mouse: {_moveMouseEnabled}, Interval: {_moveMouseIntervalSeconds}s");

        Log(
            $"Auto Rejoin: {_rejoinEnabled}, Interval: {_rejoinIntervalSeconds}s");

        _ = Task.Run(() => RunMacroAsync(_cts.Token));
    }

    private async Task RunMacroAsync(CancellationToken token)
    {
        try
        {
            await Task.WhenAll(
                AutoClickLoopAsync(token),
                MoveMouseLoopAsync(token),
                RejoinLoopAsync(token));
        }
        catch (OperationCanceledException)
        {
            // Expected when stopped.
        }
        catch (Exception ex)
        {
            Log($"ERROR: Macro failed: {ex.Message}");
        }
        finally
        {
            _isRunning = false;

            if (IsRejoining)
                Interlocked.Exchange(ref _rejoinState, 0);

            await Dispatcher.InvokeAsync(() =>
            {
                SetStatus(
                    "F6: Start/Stop | Status: Suspended",
                    Color.FromRgb(50, 50, 50));

                Log("Anti-AFK stopped.");
            });
        }
    }

    // -------------------------------------------------------------------------
    // Shared Input Synchronization
    // -------------------------------------------------------------------------

    private async Task WaitForRejoinAsync(CancellationToken token)
    {
        while (IsRejoining)
            await Task.Delay(100, token);
    }

    // -------------------------------------------------------------------------
    // Auto Click
    // -------------------------------------------------------------------------

    private async Task AutoClickLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            if (!_autoClickEnabled)
            {
                await Task.Delay(250, token);
                continue;
            }

            await WaitForRejoinAsync(token);

            // Check again immediately before sending input.
            if (!_autoClickEnabled || IsRejoining)
                continue;

            _inputSim.Mouse.LeftClick();

            await Task.Delay(
                TimeSpan.FromSeconds(_autoClickIntervalSeconds),
                token);
        }
    }

    // -------------------------------------------------------------------------
    // Move Mouse
    // -------------------------------------------------------------------------

    private async Task MoveMouseLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            if (!_moveMouseEnabled)
            {
                await Task.Delay(250, token);
                continue;
            }

            await WaitForRejoinAsync(token);

            if (!_moveMouseEnabled || IsRejoining)
                continue;

            // Move the cursor to the center of the virtual desktop.
            _inputSim.Mouse.MoveMouseToPositionOnVirtualDesktop(
                32767,
                32767);

            // Small circular movement pattern.
            // Each movement checks the rejoin state before executing.

            if (!await MoveMouseStepAsync(0, -1, token))
                continue;

            await Task.Delay(250, token);

            if (!await MoveMouseStepAsync(1, 0, token))
                continue;

            await Task.Delay(250, token);

            if (!await MoveMouseStepAsync(0, 1, token))
                continue;

            await Task.Delay(250, token);

            if (!await MoveMouseStepAsync(-1, 0, token))
                continue;

            // Wait for the configured movement interval.
            await Task.Delay(
                TimeSpan.FromSeconds(_moveMouseIntervalSeconds),
                token);
        }
    }

    private async Task<bool> MoveMouseStepAsync(
        int x,
        int y,
        CancellationToken token)
    {
        await WaitForRejoinAsync(token);

        if (!_moveMouseEnabled || IsRejoining)
            return false;

        _inputSim.Mouse.MoveMouseBy(x, y);

        return true;
    }

    // -------------------------------------------------------------------------
    // Cleanup
    // -------------------------------------------------------------------------

    public void Cleanup()
    {
        _logMonitor?.Dispose();
    }
}
