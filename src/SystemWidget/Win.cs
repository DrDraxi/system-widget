using System.Runtime.InteropServices;

namespace SystemWidget;

/// <summary>Win32 / kernel / PDH / D3DKMT calls. No admin rights or drivers needed for any of them.</summary>
internal static unsafe class Win
{
    // ── CPU ─────────────────────────────────────────────────────────────

    [DllImport("kernel32.dll")]
    public static extern int GetSystemTimes(out long idle, out long kernel, out long user);

    /// <summary>SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION (one per logical processor).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct ProcessorTimes { public long Idle, Kernel, User, Dpc, Interrupt; public uint InterruptCount; }

    public const int SystemProcessorPerformanceInformation = 8;

    [DllImport("ntdll.dll")]
    public static extern int NtQuerySystemInformation(int infoClass, void* buffer, uint length, out uint returned);

    // ── Memory ──────────────────────────────────────────────────────────

    [StructLayout(LayoutKind.Sequential)]
    public struct MemoryStatusEx
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll")]
    public static extern int GlobalMemoryStatusEx(MemoryStatusEx* status);

    // ── PDH (performance counters) ──────────────────────────────────────

    public const uint PDH_FMT_DOUBLE = 0x200, PDH_FMT_NOCAP100 = 0x8000, PDH_MORE_DATA = 0x800007D2;

    [StructLayout(LayoutKind.Sequential)]
    public struct PdhItem { public char* Name; public uint Status; public uint Pad; public double Value; }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    public static extern uint PdhOpenQueryW(string? dataSource, nint userData, out nint query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    public static extern uint PdhAddEnglishCounterW(nint query, string path, nint userData, out nint counter);

    [DllImport("pdh.dll")]
    public static extern uint PdhCollectQueryData(nint query);

    [DllImport("pdh.dll")]
    public static extern uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint bufferSize, out uint itemCount, void* items);

    [DllImport("pdh.dll")]
    public static extern uint PdhCloseQuery(nint query);

    /// <summary>All instances of a wildcard counter as (instance name, value).</summary>
    public static List<(string Instance, double Value)> ReadCounterArray(nint counter)
    {
        var list = new List<(string, double)>();
        uint size = 0;
        uint hr = PdhGetFormattedCounterArrayW(counter, PDH_FMT_DOUBLE | PDH_FMT_NOCAP100, ref size, out _, null);
        if (hr != PDH_MORE_DATA || size == 0) return list;
        var buf = new byte[size];
        fixed (byte* b = buf)
        {
            hr = PdhGetFormattedCounterArrayW(counter, PDH_FMT_DOUBLE | PDH_FMT_NOCAP100, ref size, out uint count, b);
            if (hr != 0) return list;
            var items = (PdhItem*)b;
            for (int i = 0; i < count; i++)
                if (items[i].Status <= 1 && items[i].Name != null) // valid or new data
                    list.Add((new string(items[i].Name), items[i].Value));
        }
        return list;
    }

    // ── D3DKMT (GPU adapters) ───────────────────────────────────────────

    [StructLayout(LayoutKind.Sequential)]
    public struct AdapterInfo { public uint Handle; public uint LuidLow; public int LuidHigh; public uint NumOfSources; public int PrecisePresentRegionsPreferred; }

    [StructLayout(LayoutKind.Sequential)]
    public struct EnumAdapters2 { public uint NumAdapters; public AdapterInfo* Adapters; }

    [StructLayout(LayoutKind.Sequential)]
    public struct QueryAdapterInfo { public uint Adapter; public int Type; public void* Data; public uint Size; }

    [StructLayout(LayoutKind.Sequential)]
    public struct SegmentSizeInfo { public ulong DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory; }

    /// <summary>D3DKMT_ADAPTER_PERFDATA as current drivers return it (64 bytes; no PowerStateOverride).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct AdapterPerfData
    {
        public uint PhysicalAdapterIndex;
        public ulong MemoryFrequency, MaxMemoryFrequency, MaxMemoryFrequencyOC, MemoryBandwidth, PcieBandwidth;
        public uint FanRpm, Power;   // Power: tenths of a percent of the board's limit
        public ulong Temperature;    // tenths of a degree Celsius
    }

    public const int KMTQAITYPE_GETSEGMENTSIZE = 3, KMTQAITYPE_ADAPTERREGISTRYINFO = 8, KMTQAITYPE_ADAPTERPERFDATA = 62;

    [DllImport("gdi32.dll")]
    public static extern int D3DKMTEnumAdapters2(EnumAdapters2* args);

    [DllImport("gdi32.dll")]
    public static extern int D3DKMTQueryAdapterInfo(QueryAdapterInfo* args);

    [DllImport("gdi32.dll")]
    public static extern int D3DKMTCloseAdapter(uint* adapter);

    public static bool Query(uint adapter, int type, void* data, uint size)
    {
        var q = new QueryAdapterInfo { Adapter = adapter, Type = type, Data = data, Size = size };
        return D3DKMTQueryAdapterInfo(&q) == 0;
    }
}
