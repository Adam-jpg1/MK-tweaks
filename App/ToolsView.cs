using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

partial class MainWindow
{
    bool showIntel;
    void BenchmarkPage()
    {
        page.Children.Add(Label("30-second runs   /   Intel PresentMon 2.6.1", 15, Muted));
        page.Children.Add(Card(Stack(Label("Compare the same route", 18),
            Label("Warm up a Creative map. Start Before, then return to Fortnite within 8 seconds. Play the same route after changing just one setting. Windows may request permission for graphics recording only."),
            Label("Keep the game visible. A new Before clears After. Results stay in this window until you close it.", 13, Muted),
            Row(Btn("Record Before", () => vm.Capture(false), true, vm.Active),
                Btn("Record After", () => vm.Capture(true), false, vm.Active && vm.Runs.Before != null)))));
        void Result(string title, string details) => page.Children.Add(Card(Stack(Label(title, 18), Label(details))));
        var before = vm.Runs.Before;
        var after = vm.Runs.After;
        if (before != null && after != null) Result("Change   /   After − Before", after.Compare(before));
        if (before != null) Result("Before", before.Summary);
        if (after != null) Result("After", after.Summary);
        page.Children.Add(Label("Higher average and 1% low are better. Fewer spikes and a lower worst time are better. One spike is an interval over 33.33 ms. The 1% low uses the slowest 1% of intervals. Measures frames submitted by the app, not monitor output or input latency.", 13, Muted));
        page.Children.Add(Click(showIntel ? "Hide license" : "Intel PresentMon license", () =>
        {
            showIntel = !showIntel;
            vm.Report("PresentMon license", showIntel ? "Opened" : "Closed");
            Draw();
            if (showIntel) Dispatcher.BeginInvoke(() => scroll.ScrollToEnd());
        }));
        if (showIntel) page.Children.Add(Card(Label(Benchmark.Notice(), 13)));
    }

    void ScanPage()
    {
        page.Children.Add(Label("Check this PC before and during a match. Nothing is changed or closed by a scan. Results are local snapshots.", 14, Muted));
        page.Children.Add(Row(Btn(vm.Suggestions == null ? "Scan this PC" : "Scan again", vm.Scan, true),
            Btn("Refresh rate undo", () => vm.Apply(8, true, false))));
        if (vm.Suggestions == null)
        {
            page.Children.Add(Card(Stack(Label("What the scan checks", 18),
                Label("CPU and other apps, video adapters and driver dates, RAM, the primary display and Fortnite’s drive."),
                Label("Driver dates are clues only. Verify compatibility with the laptop maker or graphics vendor.", 13, Muted))));
            return;
        }
        foreach (var item in vm.Suggestions)
        {
            var body = Stack(Label(item.Heading, 17), Label(item.Detail, 14, Muted));
            if (item.Tweak > 0)
            {
                body.Children.Add(Label(MainViewModel.Titles[item.Tweak] + "   ·   " + vm.Status[item.Tweak], 13));
                body.Children.Add(Row(ApplyButton(item.Tweak), UndoButton(item.Tweak)));
            }
            if (item.Link != null) body.Children.Add(Click("Check vendor site", () =>
            {
                Process.Start(new ProcessStartInfo(item.Link) { UseShellExecute = true });
                vm.Report("Driver review", "Sent vendor link to browser");
            }));
            page.Children.Add(Card(body));
        }
    }
    bool KeepDisplay()
    {
        var prompt = new Window
        {
            Title = "Confirm display rate",
            Owner = this,
            Width = Math.Min(430, ActualWidth - 30),
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var countdown = Label("Restoring previous refresh rate in 15 seconds.", 14, Muted);
        var revert = Click("Restore now", () => prompt.DialogResult = false);
        revert.IsCancel = true;
        prompt.Content = Card(Stack(Label("Keep this refresh rate?", 19), countdown,
            Row(revert, Click("Keep change", () => prompt.DialogResult = true, true))));
        var clock = Stopwatch.StartNew();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        timer.Tick += (_, _) =>
        {
            int seconds = 15 - (int)clock.Elapsed.TotalSeconds;
            if (seconds <= 0) prompt.DialogResult = false;
            else countdown.Text = $"Restoring previous refresh rate in {seconds} seconds.";
        };
        timer.Start();
        try { return prompt.ShowDialog() == true; }
        finally { timer.Stop(); }
    }
}
