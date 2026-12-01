using SystemWidget;

namespace SystemWidget.Tests;

public class SensorTests
{
    [Fact]
    public void Cpu_usage_is_busy_time_over_total_time()
    {
        // 1000 ticks passed: kernel 700 (which includes the 500 idle) + user 300 → 500 busy.
        Assert.Equal(50, SensorMath.Usage(0, 0, 0, idle1: 500, kernel1: 700, user1: 300), 3);
        Assert.Equal(0, SensorMath.Usage(10, 10, 10, 10, 10, 10)); // no time passed
        Assert.Equal(100, SensorMath.Usage(0, 0, 0, 0, 400, 600), 3);
    }

    [Fact]
    public void Gpu_engines_are_summed_per_type_for_one_adapter()
    {
        string luid = SensorMath.LuidKey(0, 0xE91E);
        Assert.Equal("luid_0x00000000_0x0000E91E", luid);
        var samples = new[]
        {
            ("pid_100_luid_0x00000000_0x0000e91e_phys_0_eng_0_engtype_3D", 30.0),
            ("pid_200_luid_0x00000000_0x0000e91e_phys_0_eng_0_engtype_3D", 15.0),
            ("pid_200_luid_0x00000000_0x0000e91e_phys_0_eng_5_engtype_Copy", 4.0),
            ("pid_300_luid_0x00000000_0x000113d0_phys_0_eng_0_engtype_3D", 99.0), // another adapter
            ("garbage", 50.0),
        };
        var sums = SensorMath.EngineUsage(samples, luid);
        Assert.Equal(45, sums["3D"], 3);
        Assert.Equal(4, sums["Copy"], 3);
        Assert.Equal(2, sums.Count);
    }

    [Theory]
    [InlineData("3D", "3D")]
    [InlineData("VideoDecode", "Video decode")]
    [InlineData("videoencode", "Video encode")]
    [InlineData("Compute_1", "Compute")]
    [InlineData("security_1", "Security")]
    [InlineData("ofa_0", "Optical flow")]
    public void Engine_names_read_like_task_manager(string raw, string expected) =>
        Assert.Equal(expected, SensorMath.EngineName(raw));

    [Fact]
    public void History_keeps_the_newest_values_in_order()
    {
        var h = new History(3);
        Assert.Empty(h.Last(5));
        h.Add(1); h.Add(2);
        Assert.Equal(new double[] { 1, 2 }, h.Last(5));
        h.Add(3); h.Add(4); h.Add(5);
        Assert.Equal(new double[] { 3, 4, 5 }, h.Last(3));
        Assert.Equal(new double[] { 4, 5 }, h.Last(2));
    }

    [Theory]
    [InlineData(47.7, false, "48°C")]
    [InlineData(47.7, true, "118°F")]
    public void Temperatures_round_and_convert(double c, bool f, string expected) =>
        Assert.Equal(expected, SensorMath.Temperature(c, f));

    [Theory]
    [InlineData(2_469_606_195UL, "2.3")]
    [InlineData(34_359_738_368UL, "32.0")]
    [InlineData(137_438_953_472UL, "128")]
    public void Gigabytes_use_a_dot_and_one_decimal(ulong bytes, string expected) =>
        Assert.Equal(expected, SensorMath.Gb(bytes));

    [Fact]
    public void Memory_usage_is_used_over_total()
    {
        var m = new MemorySample(Total: 1000, Available: 250, CommitUsed: 0, CommitLimit: 0);
        Assert.Equal(750UL, m.Used);
        Assert.Equal(75, m.Usage, 3);
    }

    [Theory]
    [InlineData("""{"Layout":"Compact"}""", "compact")]
    [InlineData("""{"layout":"graph"}""", "graph")]
    [InlineData("""{"Layout":"nonsense"}""", "tiles")]
    [InlineData("""{}""", "tiles")]
    public void Layout_is_read_case_insensitively(string json, string expected)
    {
        var path = Path.Combine(Path.GetTempPath(), $"systemwidget-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, json);
        try { Assert.Equal(expected, new SystemConfig(path).Layout); }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Live_samplers_return_plausible_numbers()
    {
        var cpu = new CpuSampler();
        Assert.Null(cpu.Sample()); // the first reading only sets the baseline
        Thread.Sleep(200);
        var s = cpu.Sample();
        Assert.NotNull(s);
        Assert.InRange(s!.Usage, 0, 100);
        Assert.Equal(Environment.ProcessorCount, s.PerThread.Length);

        var m = MemorySampler.Sample();
        Assert.NotNull(m);
        Assert.True(m!.Total > 0 && m.Available <= m.Total);
    }
}
