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

    private int _autoClickIntervalRandomizationSeconds;
    private int _moveMouseIntervalRandomizationSeconds;
    private int _moveCharacterIntervalRandomizationSeconds;
    private int _mouseMoveDistancePixels = 1;
    private int _mouseDistanceRandomizationPixels;
    private int _moveCharacterKeyDurationMs = 100;
    private int _moveCharacterDurationRandomizationMs;
    private bool _useForwardBackKeys;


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
        tabs.Items.Add(BuildAdvancedTab());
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

    private TabItem BuildAdvancedTab()
    {
        var tab = CommonTab.Create("Advanced", Theme);
        var stack = new StackPanel
        {
            Margin = new Thickness(5)
        };

        stack.Children.Add(CreateSectionHeader("AUTO CLICK"));
        stack.Children.Add(CreateRandomizationInput(
            "Click interval variation (s):",
            _autoClickIntervalRandomizationSeconds,
            value => _autoClickIntervalRandomizationSeconds = value));

        stack.Children.Add(CreateSectionHeader("MOVE MOUSE"));
        stack.Children.Add(CreateBaseValueInput(
            "Move distance (px):",
            _mouseMoveDistancePixels,
            value => _mouseMoveDistancePixels = value));
        stack.Children.Add(CreateRandomizationInput(
            "Move distance variation (px):",
            _mouseDistanceRandomizationPixels,
            value => _mouseDistanceRandomizationPixels = value));
        stack.Children.Add(CreateRandomizationInput(
            "Movement interval variation (s):",
            _moveMouseIntervalRandomizationSeconds,
            value => _moveMouseIntervalRandomizationSeconds = value));

        stack.Children.Add(CreateSectionHeader("MOVE CHARACTER"));
        stack.Children.Add(CreateBaseValueInput(
            "Key press time (ms):",
            _moveCharacterKeyDurationMs,
            value => _moveCharacterKeyDurationMs = value));
        stack.Children.Add(CreateRandomizationInput(
            "Key press time variation (ms):",
            _moveCharacterDurationRandomizationMs,
            value => _moveCharacterDurationRandomizationMs = value));
        stack.Children.Add(CreateRandomizationInput(
            "Movement interval variation (s):",
            _moveCharacterIntervalRandomizationSeconds,
            value => _moveCharacterIntervalRandomizationSeconds = value));
        stack.Children.Add(
            CommonSegmentedToggle.CreateRow(
                "Use W/S instead of A/D:",
                _useForwardBackKeys,
                enabled => _useForwardBackKeys = enabled,
                Theme));

        stack.Children.Add(new TextBlock
        {
            Text = "Interval variations use a bell curve around the interval set on Main. " +
                "Mouse distance variation is applied to one shared distance per cycle, " +
                "so all four movements return the mouse to its starting position. " +
                "Key press time variation uses one shared duration for both keys each cycle. " +
                "Set a variation to 0 to disable it.", 
            TextWrapping = TextWrapping.Wrap,
            FontSize = 11,
            Foreground = new SolidColorBrush(Theme.MutedText),
            Margin = new Thickness(0, 4, 0, 0)
        });

        var scrollViewer = new ScrollViewer
        {
            Content = stack,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };

        CommonScrollBar.Apply(scrollViewer, Theme);
        tab.Content = scrollViewer;
        return tab;
    }

    private UIElement CreateBaseValueInput(
        string label,
        int currentValue,
        Action<int> onValueChanged)
    {
        return CommonIntegerInput.CreateRow(
            label,
            currentValue,
            onValueChanged,
            Theme,
            validator: value => value > 0);
    }

    private UIElement CreateRandomizationInput(
        string label,
        int currentValue,
        Action<int> onValueChanged)
    {
        return CommonIntegerInput.CreateRow(
            label,
            currentValue,
            onValueChanged,
            Theme,
            validator: value => value >= 0);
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

            int intervalSeconds = GetBellCurveValue(
                _autoClickIntervalSeconds,
                _autoClickIntervalRandomizationSeconds,
                minimum: 1);

            await Task.Delay(TimeSpan.FromSeconds(intervalSeconds), token);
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

            int distance = GetBellCurveValue(
                _mouseMoveDistancePixels,
                _mouseDistanceRandomizationPixels,
                minimum: 1);

            if (!await MoveMouseStepAsync(0, -distance, token))
                continue;

            await Task.Delay(250, token);

            if (!await MoveMouseStepAsync(distance, 0, token))
                continue;

            await Task.Delay(250, token);

            if (!await MoveMouseStepAsync(0, distance, token))
                continue;

            await Task.Delay(250, token);

            if (!await MoveMouseStepAsync(-distance, 0, token))
                continue;

            int intervalSeconds = GetBellCurveValue(
                _moveMouseIntervalSeconds,
                _moveMouseIntervalRandomizationSeconds,
                minimum: 1);

            await Task.Delay(TimeSpan.FromSeconds(intervalSeconds), token);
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

            int keyDurationMs = GetBellCurveValue(
                _moveCharacterKeyDurationMs,
                _moveCharacterDurationRandomizationMs,
                minimum: 1);
            VirtualKeys firstKey = _useForwardBackKeys
                ? VirtualKeys.W
                : VirtualKeys.A;
            VirtualKeys secondKey = _useForwardBackKeys
                ? VirtualKeys.S
                : VirtualKeys.D;

            await TapCharacterKeyAsync(firstKey, keyDurationMs, token);

            if (!_moveCharacterEnabled)
                continue;

            await Task.Delay(100, token);

            if (!_moveCharacterEnabled)
                continue;

            await TapCharacterKeyAsync(secondKey, keyDurationMs, token);

            int intervalSeconds = GetBellCurveValue(
                _moveCharacterIntervalSeconds,
                _moveCharacterIntervalRandomizationSeconds,
                minimum: 1);
            var interval = TimeSpan.FromSeconds(intervalSeconds);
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
        int durationMs,
        CancellationToken token)
    {
        _inputSim.Keyboard.KeyDown(key);

        try
        {
            var tapDuration = TimeSpan.FromMilliseconds(durationMs);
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

    private static int GetBellCurveValue(
        int center,
        int range,
        int minimum)
    {
        if (range == 0)
            return Math.Max(center, minimum);

        double firstRandom = 1.0 - Random.Shared.NextDouble();
        double secondRandom = Random.Shared.NextDouble();
        double normalValue = Math.Sqrt(-2.0 * Math.Log(firstRandom)) *
            Math.Cos(2.0 * Math.PI * secondRandom);
        double offset = Math.Clamp(normalValue / 3.0, -1.0, 1.0) * range;

        long lowerBound = Math.Max((long)minimum, (long)center - range);
        long upperBound = Math.Min(int.MaxValue, (long)center + range);
        double sampledValue = Math.Round(center + offset);

        return (int)Math.Clamp(sampledValue, lowerBound, upperBound);
    }
}
