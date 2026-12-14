using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;

partial class MainWindow : Window
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (args is ["--mk-capture", var nonce] && Guid.TryParseExact(nonce, "N", out var id)) { Environment.ExitCode = Benchmark.Helper(id).GetAwaiter().GetResult(); return; }
        using var mutex = new Mutex(true, @"Local\MKFortniteOptimizer-" + System.Security.Principal.WindowsIdentity.GetCurrent().User, out bool first);
        if (!first) return;
        var app = new Application();
        app.Resources = new ResourceDictionary { Source = new Uri("/MKFortniteOptimizer;component/Theme.xaml", UriKind.Relative) };
        app.Run(new MainWindow());
    }
    readonly MainViewModel vm = new();
    readonly Snow snow = new();
    readonly CheckBox toggle = new() { Content = "Snow", IsChecked = true };
    readonly TextBox input = new() { MaxLength = 22, FontSize = 17, CharacterCasing = CharacterCasing.Upper, CaretBrush = Brushes.White, Foreground = Brushes.White, SelectionBrush = Brushes.Gray, Margin = new(4, 12, 4, 12) };
    readonly StackPanel page = new(), nav = new(), log = new();
    readonly ScrollViewer scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    readonly Dictionary<string, bool> checks = [];
    string section = "Optimize";
    bool recovery, running;
    TextBlock? priorityLabel;
    static Brush Paint(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    static readonly Brush Ink = Paint("#F2F2F4"), Muted = Paint("#9A9CA3"), Tile = Paint("#17181B"), Dark = Paint("#0B0B0D");
    static TextBlock Label(string s, double size = 14, Brush? color = null) => new() { Text = s, FontSize = size, Foreground = color ?? Ink, TextWrapping = TextWrapping.Wrap, Margin = new(5, 3, 5, 4), FontWeight = size >= 17 ? FontWeights.SemiBold : FontWeights.Normal };
    static StackPanel Stack(params UIElement[] children)
    {
        var panel = new StackPanel(); foreach (var child in children) panel.Children.Add(child); return panel;
    }
    static WrapPanel Row(params UIElement[] children)
    {
        var panel = new WrapPanel(); foreach (var child in children) panel.Children.Add(child); return panel;
    }
    static Border Card(UIElement child) => new() { Child = child, CornerRadius = new(18), Background = Tile, Padding = new(15), Margin = new(3, 4, 8, 7) };
    Button Btn(string title, Func<Task> work, bool primary = false, bool enabled = true)
    {
        var b = new Button { Content = title, Command = new Command(() => vm.Guard(title, work)), IsEnabled = enabled };
        if (primary) { b.Background = Ink; b.Foreground = Dark; }
        return b;
    }
    Button Click(string title, Action action, bool primary = false) => Btn(title, () => { action(); return Task.CompletedTask; }, primary);
    static StackPanel Branding()
    {
        var logo = new Grid { Width = 62, Height = 32, Margin = new(5, 0, 6, 0) };
        var m = Geometry.Parse("M0,132 L43,0 90,51 155,0 155,100 126,125 126,54 83,92 55,56 38,106 Z");
        var k = Geometry.Parse("M167,0 H199 V36 L243,0 H298 L238,52 306,119 H255 L199,65 V119 H151 L167,106 Z");
        logo.Children.Add(new System.Windows.Shapes.Path
        {
            Data = new CombinedGeometry(GeometryCombineMode.Union, m, k),
            Stretch = Stretch.Uniform,
            Fill = new LinearGradientBrush(Color.FromRgb(242, 242, 244), Color.FromRgb(105, 106, 110), 12)
        });
        var brand = new StackPanel { Orientation = Orientation.Horizontal };
        brand.Children.Add(logo);
        brand.Children.Add(Label("Tweaks", 19));
        return brand;
    }
    MainWindow()
    {
        DataContext = vm; Title = "Tweaks"; FontFamily = new("Segoe UI"); FontSize = 14; Foreground = Ink;
        var area = SystemParameters.WorkArea;
        Width = Math.Min(1000, area.Width); Height = Math.Min(680, area.Height);
        MinWidth = Math.Min(630, Width); MinHeight = Math.Min(430, Height);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 0, ResizeBorderThickness = new(7), GlassFrameThickness = new(0) });
        var layers = new Grid();
        Content = new Border { Background = Dark, CornerRadius = new(23), BorderBrush = Tile, BorderThickness = new(1), Child = layers };
        layers.Children.Add(snow);
        var layout = new DockPanel { Margin = new(14, 8, 12, 9) }; layers.Children.Add(layout);
        var title = new DockPanel { Background = Brushes.Transparent, Margin = new(3, 0, 2, 8) };
        var stop = Click("Cancel capture", () => { vm.Recording?.Cancel(); vm.Report("Capture", "Stopping…", "Requested"); });
        stop.Visibility = Visibility.Collapsed;
        Closing += (_, e) =>
        {
            if (!vm.Busy) return;
            e.Cancel = true;
            vm.Recording?.Cancel();
            vm.Report("Close", "Waiting for the current operation to finish. Close again when ready.", "Skipped");
        };
        var controls = Row(stop, toggle, Click("—", () => WindowState = WindowState.Minimized), Click("×", Close));
        DockPanel.SetDock(controls, Dock.Right); title.Children.Add(controls);
        var brand = Branding(); brand.VerticalAlignment = VerticalAlignment.Center;
        title.Children.Add(brand);
        title.MouseLeftButtonDown += (_, e) => { if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed) DragMove(); };
        DockPanel.SetDock(title, Dock.Top); layout.Children.Add(title);
        var history = Card(new ScrollViewer { Content = log, Height = 72, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        history.Padding = new(10, 6, 10, 6); DockPanel.SetDock(history, Dock.Bottom); layout.Children.Add(history);
        var side = new ScrollViewer { Content = nav, Width = 203, Margin = new(0, 0, 12, 0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        DockPanel.SetDock(side, Dock.Left); layout.Children.Add(side);
        scroll.Content = page; layout.Children.Add(scroll);
        vm.Log.CollectionChanged += (_, _) =>
        {
            var s = vm.Log[0]; log.Children.Insert(0, Label(s, 13, s.Contains("    Failed ") ? Paint("#FF8585") : Ink));
            if (log.Children.Count > 250) log.Children.RemoveAt(250);
        };
        vm.Changed += () =>
        {
            stop.Visibility = vm.Recording != null ? Visibility.Visible : Visibility.Collapsed;
            page.IsEnabled = nav.IsEnabled = !vm.Busy;
            if (vm.Busy) return;
            if (vm.Active) { recovery = false; input.Clear(); }
            Draw();
        };
        toggle.Click += (_, _) => { SnowState(); vm.Report("Snow", toggle.IsChecked == true ? "Enabled" : "Disabled"); };
        StateChanged += (_, _) => SnowState();
        var poll = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        poll.Tick += async (_, _) =>
        {
            if (WindowState == WindowState.Minimized) return;
            try { running = await Task.Run(vm.Running); } catch { running = true; }
            SnowState();
            if (!vm.Busy && priorityLabel?.IsLoaded == true)
            {
                string status = await Task.Run(vm.PriorityStatus);
                if (!vm.Busy && priorityLabel != null) priorityLabel.Text = status;
            }
        };
        Loaded += async (_, _) =>
        {
            Draw(); SnowState(); poll.Start();
            await vm.Activate(null);
#if DEBUG && STANDALONE_PLAYTEST
            if (vm.Active) Title = "Tweaks - Playtest";
#endif
        };
        void SnowState() => snow.Play(toggle.IsChecked == true && !running && WindowState != WindowState.Minimized);
    }
    void Draw()
    {
        nav.Children.Clear(); page.Children.Clear();
        nav.Visibility = vm.Active || recovery ? Visibility.Visible : Visibility.Collapsed;
        Button discord() => Click("Join the MK Discord", vm.Discord);
        if (!vm.Active && !recovery)
        {
            var activate = Btn("Activate", () => vm.Activate(input.Text.Trim()), true);
            activate.IsDefault = true;
            // A TextBox can only belong to one visual parent.
            if (input.Parent is Panel p) p.Children.Remove(input);
            var box = Card(Stack(Label("Activate Tweaks", 24), Label("Enter the key you received in Discord.", 14, Muted),
                Label("MK-XXXX-XXXX-XXXX-XXXX", 13, Muted), input, activate, discord(),
                Click("Restore changes without a key", () => { recovery = true; section = "Optimize"; vm.Report("Recovery", "Undo only"); Draw(); })));
            box.MaxWidth = 432; box.Margin = new(6, 14, 6, 10); page.Children.Add(box); return;
        }
        foreach (var name in new[] { "Optimize", "PC scan", "Benchmark", "Presets", "System" })
            nav.Children.Add(Click(name, () => { section = name; vm.Report("Opened", name); Draw(); scroll.ScrollToTop(); }, section == name));
#if DEBUG && STANDALONE_PLAYTEST
        nav.Children.Add(Label("PLAYTEST", 12, Muted));
        nav.Children.Add(Label("Changes affect this PC. Use Undo All to restore saved settings.", 13, Muted));
#else
        nav.Children.Add(Label("COMMUNITY", 12, Muted));
#endif
        nav.Children.Add(discord());
        if (recovery) nav.Children.Add(Click("Back to activation", () => { recovery = false; vm.Report("Opened", "Activation"); Draw(); }));
        page.Children.Add(Label(section, 26));
        if (section == "Benchmark") { BenchmarkPage(); return; }
        if (section == "PC scan") { ScanPage(); return; }
        if (section == "Presets") { Presets(); return; }
        var browse = Btn("Browse", Browse);
        if (section == "System")
        {
            page.Children.Add(Card(Stack(Label("Your PC", 19), Label(vm.SystemInfo), Btn("Refresh", () => vm.Work(async () => { await vm.Refresh(); vm.Report("System", "Refreshed"); })))));
            page.Children.Add(Card(Stack(Label(vm.Location == "" ? "Fortnite not found" : vm.Location), browse))); return;
        }
        page.Children.Add(Label(recovery ? "Recovery   /   Undo saved changes" : vm.Location == "" ? "Fortnite not found. Browse to enable GPU and fullscreen settings." : "Fortnite detected   ·   Reversible settings are backed up before changes", 14, Muted));
        page.Children.Add(Row(ApplyButton(0), UndoButton(0), browse));
        page.Children.Add(Label("Apply All includes power, Game Mode, GPU and recording. Cleanup requires consent. Compatibility, priority and refresh are individual tests.", 13, Muted));
        string[] tips = ["","Favor performance over energy savings. Laptops may drain faster.",
            "Help Windows prioritize gameplay.","Ask Windows to use the fastest GPU for Fortnite.",
            "Only try this for a repeatable fullscreen issue. Windows defaults usually perform as well.",
            "Stop Windows from recording gameplay in the background.",
            "Remove files older than seven days from Temp. Permanent. Cannot be undone.",
            "Request High priority for this session. Other apps may lag. Windows may deny access.",
            "Test the highest matching primary display rate for this sign-in. Confirm within 15 seconds or it reverts. May drain battery faster."];
        for (int i = 1; i <= 8; i++)
        {
            var actions = Row(ApplyButton(i)); if (i != 6) actions.Children.Add(UndoButton(i));
            var card = new DockPanel();
            if (Width > 815) { DockPanel.SetDock(actions, Dock.Right); actions.VerticalAlignment = VerticalAlignment.Center; card.Children.Add(actions); }
            var state = Label(vm.Status[i] ?? "Checking", 13, Muted);
            if (i == 7) priorityLabel = state;
            var desc = Stack(Row(Label(MainViewModel.Titles[i], 17), state), Label(tips[i], 14, Muted));
            if (actions.Parent == null) desc.Children.Add(actions);
            card.Children.Add(desc); page.Children.Add(Card(card));
        }
    }
    Button ApplyButton(int id) => Btn(id == 0 ? "Apply All" : "Apply", () =>
    {
        if (id == 8) return vm.TestDisplay(KeepDisplay);
        if (id is not (0 or 6)) return vm.Apply(id, false, false);
        page.Children.Clear();
        scroll.ScrollToTop();
        var decline = Btn(id == 0 ? "Apply without cleanup" : "Skip cleanup", () => vm.Apply(id, false, false));
        page.Children.Add(Card(Stack(Label("Clean temporary files?", 22),
            Label("Permanently delete files older than seven days directly inside your Windows Temp folder. This cannot be undone."),
            Row(decline, Btn("Delete files", () => vm.Apply(id, false, true), true)),
            Click("Cancel", () => { vm.Report("Apply", "Cancelled", "Skipped"); Draw(); }))));
        decline.Focus();
        return Task.CompletedTask;
    }, true, vm.Active && (id is not (3 or 4) || vm.Location != ""));
    Button UndoButton(int id) => Btn(id == 0 ? "Undo All" : "Undo", () => vm.Apply(id, true, false));
    async Task Browse()
    {
        var dialog = new OpenFileDialog { Filter = $"Fortnite|{Detection.Exe}", CheckFileExists = true };
        if (dialog.ShowDialog(this) == true) await vm.Browse(dialog.FileName); else vm.Report("Browse", "Cancelled", "Skipped");
    }
    void Presets()
    {
        page.Children.Add(Label("General recommendations only. Names may change with Fortnite updates. Check items as you go in the game.", 14, Muted));
        void Group(string title, params string[] items)
        {
            var list = Stack(Label(title, 19));
            foreach (var item in items)
            {
                var key = title + item;
                var c = new CheckBox { Content = Label(item), IsChecked = checks.GetValueOrDefault(key) };
                c.Click += (_, _) => { checks[key] = c.IsChecked == true; vm.Report(title, item + (checks[key] ? " checked" : " unchecked")); };
                list.Children.Add(c);
            }
            page.Children.Add(Card(list));
        }
        Group("Low-end", "Performance rendering mode", "3D resolution 75–100%", "View distance Near / Medium", "Textures and meshes Low", "VSync off", "Cap FPS at a rate your PC holds steadily");
        Group("Mid-range", "Performance mode or DirectX 12", "3D resolution 100%", "View distance Medium / Far", "Shadows off", "Textures Medium", "NVIDIA Reflex On if available", "VSync off");
        Group("High-end", "DirectX 12", "3D resolution 100%", "View distance Far / Epic", "Textures High", "Nanite and Lumen off for competitive play", "NVIDIA Reflex On + Boost if available", "Cap FPS at or slightly below refresh rate");
    }
}
