using System.Globalization;
using Microsoft.Win32;

namespace SystemWidget;

public sealed record CpuSample(double Usage, double[] PerThread);

public sealed record MemorySample(ulong Total, ulong Available, ulong CommitUsed, ulong CommitLimit)
{
    public ulong Used => Total - Available;
    public double Usage => Total == 0 ? 0 : 100.0 * Used / Total;
}

/// <param name="Engines">Usage per engine type (3D, Copy, Video decode, …), busiest first.</param>
public sealed record GpuSample(string Name, double Usage, IReadOnlyList<(string Engine, double Usage)> Engines,
    ulong VramUsed, ulong VramTotal, double? TemperatureC, uint? FanRpm, double? PowerPercent);

/// <summary>Fixed-size history of samples, oldest first.</summary>
public sealed class History
{
    readonly double[] _values;
    int _start, _count;

    public History(int capacity) => _values = new double[capacity];

    public int Count => _count;
    public int Capacity => _values.Length;

    public void Add(double v)
    {
        if (_count < _values.Length) _values[(_start + _count++) % _values.Length] = v;
        else { _values[_start] = v; _start = (_start + 1) % _values.Length; }
    }

    /// <summary>The newest <paramref name="n"/> values, oldest first.</summary>
    public double[] Last(int n)
    {
        n = Math.Min(n, _count);
        var r = new double[n];
        for (int i = 0; i < n; i++) r[i] = _values[(_start + _count - n + i) % _values.Length];
        return r;
    }
}

/// <summary>Pure helpers, unit-tested.</summary>
internal static class SensorMath
{
    /// <summary>Busy share between two GetSystemTimes-style readings (kernel time includes idle time).</summary>
    public static double Usage(long idle0, long kernel0, long user0, long idle1, long kernel1, long user1)
    {
        long total = (kernel1 - kernel0) + (user1 - user0);
        if (total <= 0) return 0;
        return Math.Clamp(100.0 * (total - (idle1 - idle0)) / total, 0, 100);
    }

    /// <summary>
    /// Sums "GPU Engine" counter instances (<c>pid_…_luid_0x…_0x…_phys_0_eng_N_engtype_X</c>) per engine type for one
    /// adapter. Like Task Manager, the adapter's usage is its busiest engine type.
    /// </summary>
    public static Dictionary<string, double> EngineUsage(IEnumerable<(string Instance, double Value)> samples, string luid)
    {
        var sums = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var (inst, v) in samples)
        {
            if (inst.IndexOf(luid, StringComparison.OrdinalIgnoreCase) < 0) continue;
            int i = inst.IndexOf("_engtype_", StringComparison.OrdinalIgnoreCase);
            if (i < 0) continue;
            string type = inst[(i + 9)..];
            sums[type] = sums.GetValueOrDefault(type) + v;
        }
        return sums;
    }

    /// <summary>"luid_0x00000000_0x0000E91E" as the counters spell an adapter.</summary>
    public static string LuidKey(int high, uint low) => $"luid_0x{(uint)high:X8}_0x{low:X8}";

    /// <summary>"3D", "Copy", "VideoDecode" → "3D", "Copy", "Video decode"; numbered duplicates ("Compute_1") merge.</summary>
    public static string EngineName(string type)
    {
        int us = type.LastIndexOf('_');
        if (us > 0 && int.TryParse(type[(us + 1)..], out _)) type = type[..us];
        return type.ToLowerInvariant() switch
        {
            "3d" => "3D",
            "videodecode" => "Video decode",
            "videoencode" => "Video encode",
            "videoprocessing" => "Video processing",
            "legacyoverlay" => "Overlay",
            "ofa" => "Optical flow",
            "vr" => "VR",
            _ => char.ToUpperInvariant(type[0]) + type[1..].ToLowerInvariant(),
        };
    }

    public static string Gb(ulong bytes) => (bytes / 1073741824.0).ToString(bytes >= 100UL << 30 ? "0" : "0.0", CultureInfo.InvariantCulture);

    public static string Temperature(double celsius, bool fahrenheit) =>
        fahrenheit ? $"{Math.Round(celsius * 9 / 5 + 32)}°F" : $"{Math.Round(celsius)}°C";
}

/// <summary>Total and per-thread CPU usage from the kernel's idle/kernel/user times.</summary>
public sealed unsafe class CpuSampler
{
    long _idle, _kernel, _user;
    Win.ProcessorTimes[] _prev = Array.Empty<Win.ProcessorTimes>();
    readonly int _threads = Environment.ProcessorCount;

    public string Name { get; } = ReadName();

    public CpuSample? Sample()
    {
        if (Win.GetSystemTimes(out long idle, out long kernel, out long user) == 0) return null;
        bool first = _kernel == 0;
        double usage = first ? 0 : SensorMath.Usage(_idle, _kernel, _user, idle, kernel, user);
        (_idle, _kernel, _user) = (idle, kernel, user);

        var per = new double[_threads];
        var now = new Win.ProcessorTimes[_threads];
        fixed (Win.ProcessorTimes* p = now)
        {
            if (Win.NtQuerySystemInformation(Win.SystemProcessorPerformanceInformation, p,
                    (uint)(sizeof(Win.ProcessorTimes) * _threads), out _) == 0 && _prev.Length == _threads)
                for (int i = 0; i < _threads; i++)
                    per[i] = SensorMath.Usage(_prev[i].Idle, _prev[i].Kernel, _prev[i].User, now[i].Idle, now[i].Kernel, now[i].User);
        }
        _prev = now;
        return first ? null : new CpuSample(usage, per);
    }

    static string ReadName()
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            var s = (k?.GetValue("ProcessorNameString") as string)?.Trim();
            if (!string.IsNullOrEmpty(s)) return s.Replace("(R)", "").Replace("(TM)", "").Replace(" CPU", "").Replace("  ", " ");
        }
        catch { }
        return "CPU";
    }
}

public static unsafe class MemorySampler
{
    public static MemorySample? Sample()
    {
        var m = new Win.MemoryStatusEx { Length = (uint)sizeof(Win.MemoryStatusEx) };
        if (Win.GlobalMemoryStatusEx(&m) == 0) return null;
        return new MemorySample(m.TotalPhys, m.AvailPhys, m.TotalPageFile - m.AvailPageFile, m.TotalPageFile);
    }
}

/// <summary>
/// One GPU: engine usage and VRAM from the "GPU Engine" / "GPU Adapter Memory" performance counters (the same ones
/// Task Manager shows), and name, VRAM size, temperature, fan and power from the display driver (D3DKMT).
/// </summary>
public sealed unsafe class GpuSampler : IDisposable
{
    readonly nint _query, _engines, _memory;
    readonly uint _adapter;
    readonly string _luid = "";

    public string Name { get; } = "GPU";
    public ulong VramTotal { get; }
    public bool Available { get; }

    /// <param name="preferred">Part of the GPU's name to pick when there are several; else the one with the most VRAM.</param>
    public GpuSampler(string? preferred)
    {
        try
        {
            var e = new Win.EnumAdapters2();
            if (Win.D3DKMTEnumAdapters2(&e) != 0 || e.NumAdapters == 0) return;
            var adapters = new Win.AdapterInfo[e.NumAdapters];
            fixed (Win.AdapterInfo* a = adapters)
            {
                e.Adapters = a;
                if (Win.D3DKMTEnumAdapters2(&e) != 0) return;
            }

            var found = new List<(int Index, string Name, ulong Vram)>();
            for (int i = 0; i < e.NumAdapters; i++)
            {
                var seg = new Win.SegmentSizeInfo();
                Win.Query(adapters[i].Handle, Win.KMTQAITYPE_GETSEGMENTSIZE, &seg, (uint)sizeof(Win.SegmentSizeInfo));
                found.Add((i, AdapterName(adapters[i].Handle), seg.DedicatedVideoMemory));
            }
            // The GPU named in the config, else the one with the most dedicated memory (the discrete card).
            var pick = (preferred != null ? found.FirstOrDefault(f => f.Name.Contains(preferred, StringComparison.OrdinalIgnoreCase)) : default) is { Name: not null } p
                ? p : found.OrderByDescending(f => f.Vram).First();
            int best = pick.Index;
            ulong bestVram = pick.Vram;
            string bestName = pick.Name;
            for (int i = 0; i < e.NumAdapters; i++)
                if (i != best) { uint h = adapters[i].Handle; Win.D3DKMTCloseAdapter(&h); }
            if (bestVram == 0) return; // only software / integrated adapters without dedicated memory

            _adapter = adapters[best].Handle;
            _luid = SensorMath.LuidKey(adapters[best].LuidHigh, adapters[best].LuidLow);
            Name = bestName.Replace("NVIDIA ", "").Replace("AMD ", "").Trim();
            VramTotal = bestVram;

            if (Win.PdhOpenQueryW(null, 0, out _query) != 0) return;
            Win.PdhAddEnglishCounterW(_query, @"\GPU Engine(*)\Utilization Percentage", 0, out _engines);
            Win.PdhAddEnglishCounterW(_query, @"\GPU Adapter Memory(*)\Dedicated Usage", 0, out _memory);
            Win.PdhCollectQueryData(_query); // rates need two collections
            Available = true;
        }
        catch { Available = false; }
    }

    static string AdapterName(uint adapter)
    {
        var buf = new char[260 * 4]; // D3DKMT_ADAPTERREGISTRYINFO: four MAX_PATH strings, the first is the adapter name
        fixed (char* b = buf)
            return Win.Query(adapter, Win.KMTQAITYPE_ADAPTERREGISTRYINFO, b, (uint)(buf.Length * 2)) ? new string(b) : "GPU";
    }

    public GpuSample? Sample()
    {
        if (!Available) return null;
        if (Win.PdhCollectQueryData(_query) != 0) return null;

        var engines = SensorMath.EngineUsage(Win.ReadCounterArray(_engines), _luid)
            .GroupBy(kv => SensorMath.EngineName(kv.Key))
            .Select(g => (Engine: g.Key, Usage: Math.Min(100, g.Max(kv => kv.Value))))
            .OrderByDescending(x => x.Usage).ToList();
        double usage = engines.Count > 0 ? engines[0].Usage : 0;

        ulong vram = 0;
        foreach (var (inst, v) in Win.ReadCounterArray(_memory))
            if (inst.Contains(_luid, StringComparison.OrdinalIgnoreCase)) vram += (ulong)Math.Max(0, v);

        double? temp = null, power = null; uint? fan = null;
        var perf = new Win.AdapterPerfData();
        if (Win.Query(_adapter, Win.KMTQAITYPE_ADAPTERPERFDATA, &perf, (uint)sizeof(Win.AdapterPerfData)))
        {
            if (perf.Temperature > 0 && perf.Temperature < 2000) temp = perf.Temperature / 10.0;
            if (perf.Power > 0) power = perf.Power / 10.0;
            fan = perf.FanRpm;
        }
        return new GpuSample(Name, usage, engines, vram, VramTotal, temp, fan, power);
    }

    public void Dispose()
    {
        if (_query != 0) Win.PdhCloseQuery(_query);
    }
}
