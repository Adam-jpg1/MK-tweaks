using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
class Snow : FrameworkElement
{
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    readonly (double x, double y, double r, double speed, Brush brush)[] flakes = Enumerable.Range(0, 120).Select(i =>
    {
        double Rand() => Random.Shared.NextDouble();
        var b = new RadialGradientBrush(Color.FromArgb((byte)(55 + Rand() * 150), 255, 255, 255), Colors.Transparent); b.Freeze();
        return (Rand(), Rand(), 1 + Rand() * 3, 14 + Rand() * 38, (Brush)b);
    }).ToArray();
    double t;
    public Snow() { IsHitTestVisible = false; timer.Tick += (_, _) => { t += .033; InvalidateVisual(); }; }
    public void Play(bool on) { timer.IsEnabled = on; Visibility = on ? Visibility.Visible : Visibility.Hidden; }
    protected override void OnRender(DrawingContext dc)
    {
        foreach (var f in flakes) dc.DrawEllipse(f.brush, null, new(f.x * ActualWidth + 17 * Math.Sin(f.y * 30 + t * f.r * .3), (f.y * ActualHeight + t * f.speed) % (ActualHeight + 10) - 5), f.r, f.r);
    }
}
