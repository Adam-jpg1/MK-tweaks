using System.Globalization;

public record Frames(int Count, double Seconds, double Average, double Low, int Spikes, double Worst)
{
    public const int Duration = 30;
    public static Frames Read(IEnumerable<string> lines, int pid, int duration = Duration)
    {
        using var rows = lines.GetEnumerator();
        if (!rows.MoveNext()) throw new InvalidDataException("PresentMon returned no data.");
        var header = Split(rows.Current.TrimStart('\uFEFF'));
        int Column(string name)
        {
            int i = Array.FindIndex(header, h => h.Equals(name, StringComparison.OrdinalIgnoreCase));
            return i < 0 ? throw new InvalidDataException("Missing PresentMon column " + name) : i;
        }
        int process = Column("ProcessID"), chain = Column("SwapChainAddress"), ms = Column("MsBetweenPresents");
        var chains = new Dictionary<string, List<double>>();
        while (rows.MoveNext())
        {
            if (string.IsNullOrWhiteSpace(rows.Current)) continue;
            var fields = Split(rows.Current);
            if (fields.Length != header.Length) throw new InvalidDataException("Incomplete PresentMon row.");
            if (fields[process] != pid.ToString(CultureInfo.InvariantCulture)) continue;
            if (!chains.TryGetValue(fields[chain], out var samples)) chains.Add(fields[chain], samples = []);
            if (samples.Count == 0 && fields[ms] is "NA" or "") continue;
            if (!double.TryParse(fields[ms], NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                || !double.IsFinite(value) || value < 0) throw new InvalidDataException("Invalid frame interval.");
            if (value > 0) samples.Add(value);
        }
        var data = chains.Values.MaxBy(v => v.Count);
        if (data == null || data.Count < 100) throw new InvalidDataException("Too few frames. Keep Fortnite visible and playing during capture.");
        double seconds = data.Sum() / 1000;
        if (seconds < duration * .9 || seconds > duration * 1.1)
            throw new InvalidDataException("Incomplete run. Repeat without switching windows or changing rendering modes.");
        data.Sort();
        return new(data.Count, seconds, data.Count / seconds, 1000 / data.TakeLast((data.Count + 99) / 100).Average(),
            data.Count(t => t > 1000d / 30), data[^1]);
    }
    // The only text column for our PID-only DXGI trace is <unknown>.
    static string[] Split(string row) => row.Split(',').Select(s => s.Trim().Trim('"')).ToArray();
    public string Summary => $"{Average:F1} FPS average    ·    {Low:F1} FPS 1% low\n{Spikes} spikes    ·    {Worst:F1} ms worst    ·    {Count:N0} intervals in {Seconds:F1} s";
    public string Compare(Frames before) =>
        $"Average {Average - before.Average:+0.0;-0.0;0.0} FPS    ·    1% low {Low - before.Low:+0.0;-0.0;0.0} FPS\nSpikes {Spikes - before.Spikes:+0;-0;0}    ·    Worst interval {Worst - before.Worst:+0.0;-0.0;0.0} ms";
}

public interface IBenchmark
{
    Task<Frames> Record(IProgress<string> progress, CancellationToken cancel);
}

public class Comparison(IBenchmark capture)
{
    public Frames? Before { get; private set; }
    public Frames? After { get; private set; }
    public async Task Run(bool after, IProgress<string> progress, CancellationToken cancel)
    {
        if (after && Before == null) throw new Skip("Record Before first.");
        var result = await capture.Record(progress, cancel);
        cancel.ThrowIfCancellationRequested();
        if (after) After = result;
        else { Before = result; After = null; }
    }
}
