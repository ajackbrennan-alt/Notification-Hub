using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace NotificationHub;

/// <summary>"Today" / "Earlier" heading in the feed.</summary>
public sealed record SectionHeader(string Title);

public partial class MainWindow : Window
{
    private const int MaxShown = 300;
    private static readonly string[] PinnedApps = { "iMessage", "Snapchat", "Discord", "Email" };

    private readonly HistoryStore _store = new();
    private readonly HistoryStore.Data _data;
    private readonly Dictionary<string, HubNotification> _byKey = new();
    private readonly DispatcherTimer _pollTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly DispatcherTimer _clockTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _weatherTimer = new() { Interval = TimeSpan.FromMinutes(15) };

    private INotificationSource? _source;
    private bool _busy, _loading = true;
    private string? _selectedApp;
    private int _unseen;
    private DateTime _lastSave = DateTime.MinValue;
    private DateTime _lastFeedDay = NyTime.Now.Date;

    public MainWindow()
    {
        InitializeComponent();
        _data = _store.Load();
        foreach (var item in _data.Items) _byKey[item.Key] = item;

        SourceBox.SelectedIndex = _data.Source switch
        {
            "Notification access" => 1,
            "Notification database" => 2,
            _ => 0,
        };

        SourceInitialized += (_, _) => UseDarkTitleBar();
        Loaded += async (_, _) => await InitAsync();
        Activated += (_, _) => { _unseen = 0; Title = "Notification Hub"; };
        Closing += (_, e) =>
        {
            _store.Save(_data);
            if (_quitting) return;
            e.Cancel = true; // keep running in the tray
            Hide();
            HiddenToTray?.Invoke();
        };
    }

    /// <summary>Raised when the window is closed but the app keeps running in the tray.</summary>
    public event Action? HiddenToTray;

    private bool _initialized, _quitting;

    /// <summary>Start without showing the window (used when Windows starts the app).</summary>
    public async void StartHidden()
    {
        new WindowInteropHelper(this).EnsureHandle();
        await InitAsync();
    }

    public void SaveAndQuit()
    {
        _quitting = true;
        _store.Save(_data);
        Close();
    }

    private async Task InitAsync()
    {
        if (_initialized) return;
        _initialized = true;
        _loading = false;
        UpdateClock();
        _clockTimer.Tick += (_, _) => UpdateClock();
        _clockTimer.Start();

        Refresh();
        _ = UpdateWeatherAsync();
        _weatherTimer.Tick += async (_, _) => await UpdateWeatherAsync();
        _weatherTimer.Start();

        await StartSourceAsync();
        _pollTimer.Tick += async (_, _) => await PollAsync();
        _pollTimer.Start();
    }

    // ---------- Clock & weather ----------

    private void UpdateClock()
    {
        var now = NyTime.Now;
        ClockText.Text = now.ToString("h:mm");
        AmPmText.Text = now.ToString("tt");
        DateText.Text = now.ToString("dddd, MMMM d");

        // At midnight, "Today" items move to "Earlier".
        if (now.Date != _lastFeedDay)
        {
            _lastFeedDay = now.Date;
            Refresh();
        }
    }

    private async Task UpdateWeatherAsync()
    {
        try
        {
            var w = await WeatherService.GetAsync();
            TempText.Text = $"{w.Temp}°";
            ConditionText.Text = w.Text;
            HighLowText.Text = $"H:{w.High}°  L:{w.Low}°";
            WeatherIconHost.Content = WeatherIcon.Build(w.Kind);
        }
        catch
        {
            if (TempText.Text == "--°") ConditionText.Text = "Weather unavailable";
        }
    }

    // ---------- Reading notifications ----------

    private async Task StartSourceAsync()
    {
        _source = null;
        string choice = (SourceBox.SelectedItem as ComboBoxItem)?.Content as string ?? "Auto";
        var candidates = choice switch
        {
            "Notification access" => new INotificationSource[] { new ListenerSource() },
            "Notification database" => new INotificationSource[] { new DatabaseSource() },
            _ => new INotificationSource[] { new ListenerSource(), new DatabaseSource() },
        };

        var problems = new List<string>();
        foreach (var candidate in candidates)
        {
            SetStatus($"Connecting to {candidate.Name}…");
            string? problem = await candidate.StartAsync();
            if (problem == null)
            {
                _source = candidate;
                ShowProblem(null);
                SetStatus($"Reading from {candidate.Name}.");
                await PollAsync();
                return;
            }
            problems.Add($"{candidate.Name}: {problem}");
        }
        ShowProblem("Can't read notifications right now. Click \"Manage Notifications…\" below and try another option, or open Setup help.");
        SetStatus(string.Join(" ", problems));
    }

    private async Task PollAsync()
    {
        if (_busy || _source == null) return;
        _busy = true;
        try
        {
            var items = await _source.ReadAsync();
            int added = 0;
            foreach (var n in items)
            {
                if (_byKey.ContainsKey(n.Key) || _data.Removed.Contains(n.Key) || IsDuplicate(n)) continue;
                _byKey[n.Key] = n;
                _data.Items.Add(n);
                added++;
            }
            if (added > 0)
            {
                Refresh();
                if (!IsActive)
                {
                    _unseen += added;
                    Title = $"({_unseen}) Notification Hub";
                }
                if (DateTime.Now - _lastSave > TimeSpan.FromSeconds(10))
                {
                    _store.Save(_data);
                    _lastSave = DateTime.Now;
                }
            }
            SetStatus($"Reading from {_source.Name}. Last checked {NyTime.Now:h:mm:ss tt}.");
        }
        catch (Exception ex)
        {
            SetStatus($"Problem reading notifications: {ex.Message}");
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>Same notification already seen from the other source (e.g. after switching sources).</summary>
    private bool IsDuplicate(HubNotification n) =>
        _data.Items.Any(i => i.App == n.App && i.Title == n.Title && i.Body == n.Body
                             && Math.Abs((i.Time - n.Time).TotalSeconds) < 120);

    // ---------- Showing them ----------

    private void Refresh()
    {
        var all = _data.Items.OrderByDescending(i => i.Time).ToList();
        BuildChips(all);

        var shown = (_selectedApp == null ? all : all.Where(i => i.App == _selectedApp)).Take(MaxShown).ToList();

        var rows = new List<object>();
        var today = shown.Where(i => i.IsToday).ToList();
        var earlier = shown.Where(i => !i.IsToday).ToList();
        if (today.Count > 0) { rows.Add(new SectionHeader("Today")); rows.AddRange(today); }
        if (earlier.Count > 0) { rows.Add(new SectionHeader("Earlier")); rows.AddRange(earlier); }
        Feed.ItemsSource = rows;

        EmptyText.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Text = all.Count == 0
            ? "No notifications yet.\nOnce your iPhone is linked with Phone Link, new notifications will show up here."
            : $"No {_selectedApp} notifications yet.";
    }

    private void BuildChips(List<HubNotification> all)
    {
        var counts = all.GroupBy(i => i.App).ToDictionary(g => g.Key, g => g.Count());
        var apps = PinnedApps.Concat(counts.Keys.Where(k => !PinnedApps.Contains(k)).OrderByDescending(k => counts[k]));

        Chips.Children.Clear();
        Chips.Children.Add(MakeChip("All", all.Count, null, null));
        foreach (var app in apps)
            Chips.Children.Add(MakeChip(app, counts.GetValueOrDefault(app), app, AppCatalog.BrushFor(app)));
    }

    private RadioButton MakeChip(string label, int count, string? app, Brush? dot)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        if (dot != null)
            content.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = dot, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center });
        content.Children.Add(new TextBlock { Text = count > 0 ? $"{label}  {count}" : label });

        var chip = new RadioButton
        {
            Content = content,
            GroupName = "apps",
            Style = (Style)FindResource("Chip"),
            IsChecked = app == _selectedApp,
        };
        chip.Checked += (_, _) =>
        {
            if (_selectedApp == app) return;
            _selectedApp = app;
            Dispatcher.BeginInvoke(Refresh); // rebuild after the click finishes
        };
        return chip;
    }

    private void SetStatus(string text) => StatusText.Text = text;

    private void ShowProblem(string? text)
    {
        ProblemBanner.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
        ProblemText.Text = text ?? "";
    }

    // ---------- UI events ----------

    private async void SourceBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _data.Source = (SourceBox.SelectedItem as ComboBoxItem)?.Content as string ?? "Auto";
        if (_loading) return;
        _store.Save(_data);
        await StartSourceAsync();
    }

    private void Manage_Click(object sender, RoutedEventArgs e) => ManagePopup.IsOpen = !ManagePopup.IsOpen;

    private void Close_Click(object sender, RoutedEventArgs e) => Close(); // hides to tray

    private void ClearAll_Click(object sender, RoutedEventArgs e)
    {
        var targets = _selectedApp == null ? _data.Items.ToList() : _data.Items.Where(i => i.App == _selectedApp).ToList();
        if (targets.Count == 0) return;
        string what = _selectedApp == null ? "all notifications" : $"all {_selectedApp} notifications";
        if (MessageBox.Show($"Clear {what} from the hub? (This doesn't touch your phone.)",
                "Clear All", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        foreach (var n in targets)
        {
            _data.Removed.Add(n.Key);
            _data.Items.Remove(n);
            _byKey.Remove(n.Key);
        }
        _store.Save(_data);
        Refresh();
    }

    private static HubNotification? ItemOf(object sender) =>
        (sender as FrameworkElement)?.DataContext as HubNotification;

    private void CopyText_Click(object sender, RoutedEventArgs e)
    {
        if (ItemOf(sender) is { } n) Clipboard.SetText($"{n.App}: {n.Title}\n{n.Body}".Trim());
    }

    private void CopyDetails_Click(object sender, RoutedEventArgs e)
    {
        if (ItemOf(sender) is { } n)
            Clipboard.SetText($"Shown as: {n.App}\nWindows app: {n.WindowsApp}\nTitle: {n.Title}\nBody: {n.Body}\n---\n{n.Raw}");
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (ItemOf(sender) is not { } n) return;
        _data.Items.Remove(n);
        _byKey.Remove(n.Key);
        _data.Removed.Add(n.Key);
        _store.Save(_data);
        Refresh();
    }

    private void Help_Click(object sender, RoutedEventArgs e)
    {
        ManagePopup.IsOpen = false;
        MessageBox.Show(
            "1. Install \"Phone Link\" from the Microsoft Store (it's usually already on Windows 11).\n" +
            "2. Open Phone Link, choose iPhone, and scan the QR code with your iPhone camera. Turn on Bluetooth on both.\n" +
            "   In Phone Link: Settings > Features > Notifications > turn on notification banners.\n" +
            "3. On your iPhone: Settings > Bluetooth > tap (i) next to your PC > turn on \"Show Notifications\" and \"Sync Contacts\".\n" +
            "4. On your PC: Settings > System > Notifications > make sure notifications are on, and Phone Link is allowed.\n" +
            "5. On your PC: Settings > Privacy & security > Notifications > turn on \"Let apps access your notifications\".\n\n" +
            "If the hub says it can't read notifications, open \"Manage Notifications…\" and pick \"Notification database\".\n\n" +
            "Tip: a notification shows under the wrong app? Right-click it > Copy details, and send that to Claude.",
            "Setup help", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // ---------- Dark title bar ----------

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    private void UseDarkTitleBar()
    {
        try
        {
            int on = 1;
            var hwnd = new WindowInteropHelper(this).Handle;
            if (DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int)) != 0)
                DwmSetWindowAttribute(hwnd, 19, ref on, sizeof(int)); // older Windows 10 builds
        }
        catch { }
    }
}
