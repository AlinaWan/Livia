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

    // -------------------------------------------------------------------------
    // Configuration
    // -------------------------------------------------------------------------

    private volatile bool _autoClickEnabled = true;
    private volatile bool _moveMouseEnabled = true;
    private volatile bool _moveCharacterEnabled = true;

    private int _autoClickIntervalSeconds = 60;
    private int _moveMouseIntervalSeconds = 60;
    private int _moveCharacterIntervalSeconds = 900;


    // -------------------------------------------------------------------------
    // Application State
    // -------------------------------------------------------------------------

    private CancellationTokenSource? _cts;

    private volatile bool _isRunning;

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
            Height = 560,
            Topmost = true
        };
    }

    // -------------------------------------------------------------------------
    // Window Lifetime
    // -------------------------------------------------------------------------

    protected override void OnClosed(EventArgs e)
    {
        _hotkeys.Dispose();

        _cts?.Cancel();
        _cts?.Dispose();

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

        stack.Children.Add(CreateSectionHeader("MOVE CHARACTER"));

        stack.Children.Add(
            CommonSegmentedToggle.CreateRow(
                "Move Character:",
                _moveCharacterEnabled,
                enabled =>
                {
                    _moveCharacterEnabled = enabled;
                    Log($"Move Character: {enabled}");
                },
                Theme));

        stack.Children.Add(
            CommonIntegerInput.CreateRow(
                "Movement Interval (seconds):",
                _moveCharacterIntervalSeconds,
                value =>
                {
                    _moveCharacterIntervalSeconds = value;
                    Log($"Move Character interval: {value}s");
                },
                Theme,
                validator: value => value > 0));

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
                "Enable any combination of anti-AFK methods.",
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
            $"Move Character: {_moveCharacterEnabled}, Interval: {_moveCharacterIntervalSeconds}s");

        _ = Task.Run(() => RunMacroAsync(_cts.Token));
    }

    private async Task RunMacroAsync(CancellationToken token)
    {
        try
        {
            await Task.WhenAll(
                AutoClickLoopAsync(token),
                MoveMouseLoopAsync(token),
                MoveCharacterLoopAsync(token));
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

            if (!_autoClickEnabled)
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

            if (!_moveMouseEnabled)
                continue;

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

    private async Task MoveCharacterLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            if (!_moveCharacterEnabled)
            {
                await Task.Delay(250, token);
                continue;
            }

            await TapCharacterKeyAsync(VirtualKeys.A, token);

            if (!_moveCharacterEnabled)
                continue;

            await Task.Delay(100, token);

            if (!_moveCharacterEnabled)
                continue;

            await TapCharacterKeyAsync(VirtualKeys.D, token);

            var interval = TimeSpan.FromSeconds(_moveCharacterIntervalSeconds);
            var stopwatch = Stopwatch.StartNew();

            while (_moveCharacterEnabled && stopwatch.Elapsed < interval)
            {
                var remaining = interval - stopwatch.Elapsed;
                var delay = remaining < TimeSpan.FromMilliseconds(250)
                    ? remaining
                    : TimeSpan.FromMilliseconds(250);

                await Task.Delay(delay, token);
            }
        }
    }

    private async Task TapCharacterKeyAsync(
        VirtualKeys key,
        CancellationToken token)
    {
        _inputSim.Keyboard.KeyDown(key);

        try
        {
            var tapDuration = TimeSpan.FromMilliseconds(100);
            var stopwatch = Stopwatch.StartNew();

            while (_moveCharacterEnabled && stopwatch.Elapsed < tapDuration)
            {
                var remaining = tapDuration - stopwatch.Elapsed;
                var delay = remaining < TimeSpan.FromMilliseconds(25)
                    ? remaining
                    : TimeSpan.FromMilliseconds(25);

                await Task.Delay(delay, token);
            }
        }
        finally
        {
            _inputSim.Keyboard.KeyUp(key);
        }
    }

    private async Task<bool> MoveMouseStepAsync(
        int x,
        int y,
        CancellationToken token)
    {

        if (!_moveMouseEnabled)
            return false;

        _inputSim.Mouse.MoveMouseBy(x, y);

        return true;
    }
}
