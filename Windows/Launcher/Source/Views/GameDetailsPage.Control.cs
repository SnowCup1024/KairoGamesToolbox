using KairoMods.Protocol;
using KairosoftGameToolbox.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Documents;
using Windows.ApplicationModel.DataTransfer;

namespace KairosoftGameToolbox.Views;

public sealed partial class GameDetailsPage
{
    private readonly DispatcherTimer controlTimer = new() { Interval = TimeSpan.FromSeconds(15) };
    private readonly DispatcherTimer logTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly SemaphoreSlim controlGate = new(1, 1);
    private readonly Dictionary<string, (ToggleSwitch Toggle, NumberBox Number, ComboBox Choice, FeatureRule Rule)> featureControls = new();
    private readonly Dictionary<string, Button> actionControls = new();
    private Dictionary<string, FeatureRule> Rules => BundledModService.ForGame(game.AppId)?.Rules ?? new();
    private Dictionary<string, FeatureState> confirmed = new();
    private CancellationTokenSource? controlLifetime;
    private bool pageActive = true;
    private bool controlVisible;
    private bool connected;
    private bool updatingSwitch;
    private bool commandPending;
    private bool manualRefreshing;
    private readonly DispatcherTimer featureDebounce = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private Dictionary<string, FeatureState>? pendingFeatures;
    private long editRevision;
    private bool sendingFeatures;
    private bool savingConfiguration;
    private bool offlineDraft;
    private string? gameSession;
    private ModLogReader? logReader;

    private void InitializeControls()
    {
        var definition = BundledModService.ForGame(game.AppId);
        foreach (var feature in definition?.Features ?? new())
        {
            var rule = feature.Rule;
            var name = BundledModService.Text(feature.Names, L.Language);
            var label = new TextBlock { Text = name, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            ToolTipService.SetToolTip(label, BundledModService.Text(feature.Descriptions, L.Language));
            var panel = new Grid { ColumnSpacing = 8 };
            panel.ColumnDefinitions.Add(new ColumnDefinition());
            panel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            panel.Children.Add(label);
            FeatureGrid.Children.Add(panel);
            if (rule.Kind == FeatureKind.Action)
            {
                var button = new Button { Content = name, IsEnabled = false };
                Grid.SetColumn(button, 1); panel.Children.Add(button);
                actionControls.Add(feature.Id, button);
                button.Click += async (_, _) => await ExecuteFeatureAsync(feature.Id);
                continue;
            }
            var toggle = new ToggleSwitch { OnContent = "", OffContent = "", MinWidth = 0 };
            var number = new NumberBox { Minimum = (double)rule.Minimum, Maximum = (double)rule.Maximum,
                SmallChange = (double)rule.Step, Value = (double)rule.DefaultValue, Width = 140,
                SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline,
                Visibility = rule.Kind == FeatureKind.Number ? Visibility.Visible : Visibility.Collapsed };
            var choice = new ComboBox { ItemsSource = rule.Choices, SelectedItem = rule.DefaultValue,
                Visibility = rule.Kind == FeatureKind.Choice ? Visibility.Visible : Visibility.Collapsed };
            var editor = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            editor.Children.Add(toggle); editor.Children.Add(number); editor.Children.Add(choice);
            Grid.SetColumn(editor, 1); panel.Children.Add(editor);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(toggle, name);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(number, name);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(choice, name);
            featureControls.Add(feature.Id, (toggle, number, choice, rule));
            confirmed[feature.Id] = rule.DefaultState;
            toggle.Toggled += (_, _) => { if (!updatingSwitch) QueueFeatures(); };
            number.ValueChanged += (_, _) => { if (!updatingSwitch) QueueFeatures(); };
            choice.SelectionChanged += (_, _) => { if (!updatingSwitch) QueueFeatures(); };
        }
        featureDebounce.Tick += async (_, _) => await SendPendingFeaturesAsync();
        FeatureGrid.SizeChanged += (_, _) => ArrangeFeatures();
        controlTimer.Tick += async (_, _) => await RefreshControlAsync();
        logTimer.Tick += (_, _) => ReadLogs();
        Loaded += (_, _) => { PageMotion.Enter(PageBody); UpdateTarget(); };
        Unloaded += (_, _) => StopControls();
    }

    private void ManageTab_Click(object sender, RoutedEventArgs e) => SelectPane(false);
    private void ControlTab_Click(object sender, RoutedEventArgs e) => SelectPane(true);
    private void SelectPane(bool control)
    {
        control = control && ControlTab.Visibility == Visibility.Visible;
        controlVisible = control;
        ManageTab.IsChecked = !control; ControlTab.IsChecked = control;
        ManagePane.Visibility = control ? Visibility.Collapsed : Visibility.Visible;
        ControlPane.Visibility = control ? Visibility.Visible : Visibility.Collapsed;
        PageMotion.Enter(control ? ControlPane : ManagePane);
        RestartControls();
    }
    public void SetPageActive(bool active)
    {
        pageActive = active;
        if (active && IsLoaded) UpdateTarget(); else StopControls();
    }
    private void ArrangeFeatures()
    {
        double longest = 0;
        foreach (var panel in FeatureGrid.Children.OfType<Grid>())
        {
            var label = (TextBlock)panel.Children[0];
            label.MaxWidth = double.PositiveInfinity;
            label.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            longest = Math.Max(longest, label.DesiredSize.Width);
        }
        int columns = ModFeatures.Columns(FeatureGrid.Children.Count, FeatureGrid.ActualWidth);
        double controlWidth = 0;
        foreach (var panel in FeatureGrid.Children.OfType<Grid>())
        {
            var editor = (FrameworkElement)panel.Children[1];
            editor.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            controlWidth = Math.Max(controlWidth, editor.DesiredSize.Width + panel.ColumnSpacing);
        }
        if (columns == 2 && (FeatureGrid.ActualWidth - 16) / 2 < longest + controlWidth) columns = 1;
        double labelWidth = Math.Min(longest, Math.Max(40, (FeatureGrid.ActualWidth - 16 * (columns - 1)) / columns - controlWidth));
        FeatureGrid.ColumnDefinitions.Clear(); FeatureGrid.RowDefinitions.Clear();
        for (int i = 0; i < columns; i++) FeatureGrid.ColumnDefinitions.Add(new ColumnDefinition());
        for (int i = 0; i < (FeatureGrid.Children.Count + columns - 1) / columns; i++) FeatureGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int i = 0; i < FeatureGrid.Children.Count; i++)
        {
            var panel = (Grid)FeatureGrid.Children[i];
            Grid.SetColumn(panel, i % columns); Grid.SetRow(panel, i / columns);
            var label = (TextBlock)panel.Children[0];
            panel.ColumnDefinitions[0].Width = new GridLength(labelWidth);
            label.MaxWidth = labelWidth;
        }
    }
    private void StopControls()
    {
        controlTimer.Stop(); logTimer.Stop(); featureDebounce.Stop(); controlLifetime?.Cancel();
        pendingFeatures = null; editRevision++;
        connected = false; commandPending = false; manualRefreshing = false;
        savingConfiguration = false; offlineDraft = false;
        logReader?.Dispose(); logReader = null;
    }
    private void RestartControls()
    {
        StopControls(); controlLifetime?.Dispose(); controlLifetime = new();
        string? configurationError = null;
        confirmed = target == null ? ModConfiguration.Defaults(Rules)
            : ModConfiguration.Load(target, game.AppId, Rules, out configurationError);
        ControlFeedback.Text = configurationError == null ? "" : L.T("部分或全部配置无法读取，相关设置已恢复默认值。") + " " + configurationError;
        UpdateControlUi();
        if (IsLoaded && pageActive && controlVisible)
        {
            controlTimer.Start();
            if (CanConnect())
            {
                logReader = new ModLogReader(Path.Combine(target!, "BepInEx", "LogOutput.log"));
                LogLines.Blocks.Clear(); logTimer.Start(); ReadLogs();
            }
            _ = RefreshControlAsync();
        }
    }
    private bool CanConnect() => ModFeatures.CanConnect(game.AppId, target);
    private void UpdateControlUi()
    {
        bool installed = CanConnect();
        RefreshControlButton.IsEnabled = installed && controlVisible && !commandPending && !manualRefreshing && !savingConfiguration;
        SaveConfigurationButton.IsEnabled = installed && featureControls.Count > 0 && !savingConfiguration && !sendingFeatures && !commandPending && !manualRefreshing;
        ConnectionStatus.Text = L.T(!installed ? "未安装 Mod" : manualRefreshing ? "正在连接…" : connected ? "已连接" : "未连接");
        updatingSwitch = true;
        try
        {
            foreach (var (id, controls) in featureControls)
            {
                var state = (pendingFeatures ?? confirmed).GetValueOrDefault(id) ?? controls.Rule.DefaultState;
                if (controls.Toggle.IsOn != state.Enabled) controls.Toggle.IsOn = state.Enabled;
                if (controls.Number.Value != (double)state.Value) controls.Number.Value = (double)state.Value;
                controls.Choice.SelectedItem = state.Value;
                controls.Toggle.IsEnabled = controls.Number.IsEnabled = controls.Choice.IsEnabled = installed && !savingConfiguration;
            }
        }
        finally { updatingSwitch = false; }
        foreach (var button in actionControls.Values) button.IsEnabled = connected && !commandPending && !savingConfiguration;
        FeatureEmpty.Visibility = featureControls.Count + actionControls.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }
    private async void RefreshControl_Click(object sender, RoutedEventArgs e)
    {
        if (manualRefreshing || savingConfiguration || !CanConnect()) return;
        offlineDraft = false;
        var lifetime = controlLifetime;
        manualRefreshing = true;
        ControlFeedback.Text = "";
        UpdateControlUi();
        try { await RefreshControlAsync(manual: true); }
        finally
        {
            if (ReferenceEquals(lifetime, controlLifetime)) { manualRefreshing = false; UpdateControlUi(); }
        }
    }
    private Dictionary<string, FeatureState>? ReadFeatureEditors()
    {
        try
        {
            var result = featureControls.ToDictionary(p => p.Key, p => new FeatureState(p.Value.Toggle.IsOn,
                p.Value.Rule.Kind == FeatureKind.Number ? (decimal)p.Value.Number.Value
                : p.Value.Rule.Kind == FeatureKind.Choice && p.Value.Choice.SelectedItem is decimal selected ? selected
                : p.Value.Rule.DefaultValue));
            ControlProtocol.ValidateState(Rules, result);
            return result;
        }
        catch (Exception ex) when (ex is OverflowException or InvalidDataException)
        {
            ControlFeedback.Text = L.T("参数不符合功能定义。");
            return null;
        }
    }

    private async Task ExecuteFeatureAsync(string id)
    {
        if (!connected || commandPending || gameSession == null || target == null || controlLifetime == null) return;
        var lifetime = controlLifetime;
        var directory = target;
        commandPending = true;
        UpdateControlUi();
        var entered = false;
        try
        {
            await controlGate.WaitAsync(lifetime.Token); entered = true;
            var reply = await ModControlClient.ExecuteAsync(BundledModService.ForGame(game.AppId)!,
                directory, id, gameSession, lifetime.Token);
            lifetime.Token.ThrowIfCancellationRequested();
            if (reply.Error != null || !reply.Ready) throw new IOException(reply.Error ?? L.T("模组尚未就绪。"));
            confirmed = reply.Features;
            ControlFeedback.Text = "";
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (ReferenceEquals(lifetime, controlLifetime))
                ControlFeedback.Text = L.T("操作未完成：") + ex.Message;
        }
        finally
        {
            if (entered) controlGate.Release();
            if (ReferenceEquals(lifetime, controlLifetime)) { commandPending = false; UpdateControlUi(); }
        }
    }

    private void QueueFeatures()
    {
        if (savingConfiguration || !CanConnect()) return;
        var edited = ReadFeatureEditors();
        if (edited == null) return;
        pendingFeatures = edited;
        editRevision++;
        ControlFeedback.Text = "";
        if (!connected)
        {
            confirmed = pendingFeatures;
            pendingFeatures = null;
            offlineDraft = true;
            return;
        }
        featureDebounce.Stop(); featureDebounce.Start();
    }
    private async void SaveConfiguration_Click(object sender, RoutedEventArgs e)
    {
        if (savingConfiguration || sendingFeatures || commandPending || manualRefreshing || !CanConnect() || target == null) return;
        var directory = target;
        var lifetime = controlLifetime;
        if (lifetime == null) return;
        var token = lifetime.Token;
        var desired = ReadFeatureEditors();
        if (desired == null) return;
        savingConfiguration = true;
        featureDebounce.Stop(); pendingFeatures = null; editRevision++;
        UpdateControlUi();
        try
        {
            var definition = BundledModService.ForGame(game.AppId)!;
            if (!await Task.Run(() => ModPackageService.IsCurrent(directory, definition), token))
                throw new IOException(L.T("请先更新 Mod 后再保存启动配置。"));
            token.ThrowIfCancellationRequested();
            if (connected)
            {
                await RefreshControlAsync(desired);
                token.ThrowIfCancellationRequested();
                if (!connected || desired.Any(p => confirmed.GetValueOrDefault(p.Key) != p.Value))
                    throw new IOException(L.T("未收到确认，请重新连接核对。"));
            }
            await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                ModConfiguration.Save(directory, game.AppId, Rules, desired);
            }, token);
            if (!ReferenceEquals(lifetime, controlLifetime) || token.IsCancellationRequested) return;
            confirmed = desired; offlineDraft = false;
            ControlFeedback.Text = L.T("配置已保存，下次启动游戏自动加载。");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (ReferenceEquals(lifetime, controlLifetime) && !token.IsCancellationRequested)
                ControlFeedback.Text = L.T("配置保存失败：") + ex.Message;
        }
        finally
        {
            if (ReferenceEquals(lifetime, controlLifetime)) { savingConfiguration = false; UpdateControlUi(); }
        }
    }
    private async Task SendPendingFeaturesAsync()
    {
        if (sendingFeatures) return;
        featureDebounce.Stop();
        if (pendingFeatures == null) return;
        var revision = editRevision;
        var lifetime = controlLifetime;
        var desired = new Dictionary<string, FeatureState>(pendingFeatures);
        sendingFeatures = true;
        try { await RefreshControlAsync(desired); }
        finally { sendingFeatures = false; }
        if (!ReferenceEquals(lifetime, controlLifetime)) return;
        if (!connected)
        {
            pendingFeatures = null;
            featureDebounce.Stop();
            UpdateControlUi();
        }
        else if (revision == editRevision)
        {
            pendingFeatures = null;
            UpdateControlUi();
        }
        else if (pendingFeatures != null && connected) featureDebounce.Start();
    }
    private async Task RefreshControlAsync(Dictionary<string, FeatureState>? desired = null, bool manual = false)
    {
        if (!manual && desired == null && (pendingFeatures != null || manualRefreshing || savingConfiguration || offlineDraft)) return;
        var session = controlLifetime;
        if (session == null || session.IsCancellationRequested || !pageActive || !controlVisible || target == null) return;
        var token = session.Token; string directory = target; bool entered = false;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        if (manual) deadline.CancelAfter(TimeSpan.FromSeconds(6));
        var requestToken = deadline.Token;
        try
        {
            if (desired != null || manual) { await controlGate.WaitAsync(requestToken); entered = true; }
            else entered = await controlGate.WaitAsync(0, token);
            if (!entered) return;
            if (!CanConnect()) { connected = false; return; }
            if (desired != null) { commandPending = true; UpdateControlUi(); }
            var reply = await ModControlClient.SendFeaturesAsync(game.AppId, directory, desired, requestToken);
            if (reply.Error != null || !reply.Ready) throw new IOException(reply.Error ?? L.T("模组尚未就绪。"));
            token.ThrowIfCancellationRequested();
            connected = true;
            if (desired != null || !offlineDraft) confirmed = new(reply.Features);
            if (gameSession != null && gameSession != reply.Session)
            {
                LogLines.Blocks.Clear(); logReader?.Reset();
            }
            gameSession = reply.Session;
            if (desired != null || manual) ControlFeedback.Text = "";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested) { connected = false; ControlFeedback.Text = manual ? L.T("连接失败，请确认游戏已启动且 Mod 已加载，再重试。") : desired == null ? "" : L.T("未收到确认，请重新连接核对。"); System.Diagnostics.Debug.WriteLine(ex); }
        }
        finally
        {
            if (entered) controlGate.Release();
            if (entered && ReferenceEquals(session, controlLifetime) && !token.IsCancellationRequested) { commandPending = false; UpdateControlUi(); }
        }
    }
    private void CopyLogs_Click(object sender, RoutedEventArgs e)
    {
        var content = new DataPackage();
        content.SetText(string.Join(Environment.NewLine, LogLines.Blocks.OfType<Paragraph>()
            .Select(p => string.Concat(p.Inlines.OfType<Run>().Select(run => run.Text)))));
        Clipboard.SetContent(content);
    }
    private void ClearLogs_Click(object sender, RoutedEventArgs e)
    {
        try { logReader?.SkipToEnd(); LogLines.Blocks.Clear(); }
        catch (IOException) { }
    }
    private void ReadLogs()
    {
        if (!controlVisible || !pageActive || !AutoRefreshLogs.IsOn || !CanConnect() || logReader == null) return;
        try
        {
            bool atEnd = LogScroll.ScrollableHeight - LogScroll.VerticalOffset < 24;
            var lines = logReader.Read();
            if (logReader.WasReset) LogLines.Blocks.Clear();
            foreach (var line in lines)
            {
                var formatted = ModLogReader.Format(line, BundledModService.ForGame(game.AppId)!, L.Language);
                if (string.IsNullOrEmpty(formatted.Text)) continue;
                var paragraph = new Paragraph();
                paragraph.Inlines.Add(new Run { Text = formatted.Text,
                    Foreground = new SolidColorBrush(line.TrimStart().StartsWith("[Warning", StringComparison.OrdinalIgnoreCase) ? Microsoft.UI.Colors.Goldenrod : formatted.Error ? Microsoft.UI.Colors.IndianRed : formatted.Resource ? Microsoft.UI.Colors.MediumSeaGreen : ActualTheme == ElementTheme.Dark ? Microsoft.UI.Colors.LightSteelBlue : Microsoft.UI.Colors.SlateGray) });
                LogLines.Blocks.Add(paragraph);
            }
            while (LogLines.Blocks.Count > 500) LogLines.Blocks.RemoveAt(0);
            if (atEnd) LogScroll.ChangeView(null, double.MaxValue, null, true);
        }
        catch (IOException) { }
    }
}
