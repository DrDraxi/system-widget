using TaskbarWidget;

namespace SystemWidget;

/// <summary>
/// Taskbar layout (each tile optional):   CPU        GPU  48°    RAM
///                                        23%        12%         61%
///                                        ▁▂▃▅▃▂     ▁▁▂▁▁       ▅▅▅▅▅
/// Hovering a tile expands a card with details: per-thread load, GPU engines / VRAM / sensors, memory and commit.
/// </summary>
public sealed class SystemApp
{
    const string AppName = "SystemWidget";
    const float LabelH = 11, ValueH = 16, GraphH = 6, CardW = 280, BigGraphH = 44;
    const int TileSamples = 30, CardSamples = 120; // cards show the last 2 minutes at the default 1 s refresh
    static readonly Color CpuColor = Color.Hex("#4CC2FF"), GpuColor = Color.Hex("#6CCB5F"), RamColor = Color.Hex("#C38CF2");
    static readonly TextStyle LabelStyle = new(9.5f, 600);
    static readonly TextStyle ValueStyle = new(13.5f, 600);
    static readonly TextStyle TitleStyle = new(13, 600);
    static readonly TextStyle TextStyle = new(11.5f);
    static readonly TextStyle SmallStyle = new(10.5f);

    readonly SystemConfig _config = new();
    readonly CpuSampler _cpu = new();
    GpuSampler? _gpu;
    string? _gpuPreference;
    readonly History _cpuHist = new(CardSamples), _gpuHist = new(CardSamples), _ramHist = new(CardSamples);
    CpuSample? _cpuNow;
    GpuSample? _gpuNow;
    MemorySample? _ramNow;
    Widget _widget = null!;
    int _sampling, _timer, _timerSeconds;

    public void Start()
    {
        AppKit.SetStartWithWindows(AppName, _config.StartWithWindows);
        _widget = new Widget("System", Build, new WidgetOptions { Menu = BuildMenu, DrawIcon = DrawBubbleIcon });
        _widget.Show();
        _timerSeconds = _config.RefreshSeconds;
        _timer = _widget.SetInterval(TimeSpan.FromSeconds(_timerSeconds), Refresh);
        _widget.Resumed += Refresh;
        Refresh();
    }

    // ── Sampling ────────────────────────────────────────────────────────

    void Refresh()
    {
        if (Interlocked.Exchange(ref _sampling, 1) == 1) return;
        _config.Reload();
        if (_config.RefreshSeconds != _timerSeconds)
        {
            _widget.ClearTimer(_timer);
            _timerSeconds = _config.RefreshSeconds;
            _timer = _widget.SetInterval(TimeSpan.FromSeconds(_timerSeconds), Refresh);
        }
        bool wantGpu = _config.ShowGpu;
        string? preference = _config.Gpu;

        ThreadPool.QueueUserWorkItem(_ =>
        {
            CpuSample? cpu = null; MemorySample? ram = null; GpuSample? gpu = null;
            try
            {
                cpu = _cpu.Sample();
                ram = MemorySampler.Sample();
                if (wantGpu)
                {
                    if (_gpu == null || preference != _gpuPreference)
                    {
                        _gpu?.Dispose();
                        _gpu = new GpuSampler(preference);
                        _gpuPreference = preference;
                    }
                    gpu = _gpu.Sample();
                }
            }
            catch { /* keep the previous numbers; try again next tick */ }

            _widget.Post(() =>
            {
                _sampling = 0;
                if (cpu != null) { _cpuNow = cpu; _cpuHist.Add(cpu.Usage); }
                if (ram != null) { _ramNow = ram; _ramHist.Add(ram.Usage); }
                if (gpu != null) { _gpuNow = gpu; _gpuHist.Add(gpu.Usage); }
                _widget.Invalidate();
            });
        });
    }

    // ── Taskbar ─────────────────────────────────────────────────────────

    void Build(Ui ui)
    {
        ui.Spacing = 3;
        var theme = ui.Theme;
        bool any = false;
        if (_config.ShowCpu) { any = true; Tile(ui, theme, "CPU", _cpuNow?.Usage, null, _cpuHist, CpuColor, CpuCardHeight(), DrawCpuCard); }
        if (_config.ShowGpu && (_gpu == null || _gpu.Available))
        {
            any = true;
            string? temp = _config.ShowTemperatures && _gpuNow?.TemperatureC is { } t ? Deg(t) : null;
            Tile(ui, theme, "GPU", _gpuNow?.Usage, temp, _gpuHist, GpuColor, GpuCardHeight(), DrawGpuCard);
        }
        if (_config.ShowRam || !any) Tile(ui, theme, "RAM", _ramNow?.Usage, null, _ramHist, RamColor, RamCardHeight(), DrawRamCard);
        ui.OnClick(OpenTaskManager);
    }

    void Tile(Ui ui, Theme theme, string label, double? value, string? side, History hist, Color color, float cardH, Action<Graphics> card)
    {
        Element e = _config.Layout switch
        {
            "compact" => CompactTile(ui, theme, label, value, side),
            "bars" => BarTile(ui, theme, label, value, side, color),
            "graph" => GraphTile(ui, theme, label, value, side, hist, color),
            _ => StackTile(ui, theme, label, value, side, hist, color),
        };
        e.Flyout(CardW, cardH, card).OnClick(OpenTaskManager);
    }

    static string Percent(double? v) => v is { } x ? $"{Math.Round(x)}%" : "–";

    /// <summary>"CPU 23%" on one line (GPU: "GPU 12% 48°").</summary>
    Element CompactTile(Ui ui, Theme theme, string label, double? value, string? side)
    {
        var (lw, _) = ui.MeasureText(label, LabelStyle);
        var (vw, vh) = ui.MeasureText("100%", ValueStyle);
        var (sw, _) = side != null ? ui.MeasureText("100°", LabelStyle) : (0f, 0f);
        float w = MathF.Ceiling(5 + lw + 4 + vw + (side != null ? 3 + sw : 0) + 5), h = 24;
        return ui.Custom(w, h, (g, st) =>
        {
            if (st.Hover > 0.001f) g.FillRoundRect(0, 0, w, h, 5, theme.HoverFill.WithOpacity(st.Hover));
            float vy = (h - vh) / 2;
            g.Text(label, 5, vy + 3.5f, LabelStyle, theme.TextSecondary);
            string text = Percent(value);
            g.Text(text, 5 + lw + 4, vy, ValueStyle, value == null ? theme.TextTertiary : theme.Text);
            if (side != null) g.Text(side, 5 + lw + 4 + g.MeasureText(text, ValueStyle).Width + 3, vy + 3.5f, LabelStyle, theme.TextSecondary);
        });
    }

    /// <summary>Label and number on one row, a thin usage bar under them.</summary>
    Element BarTile(Ui ui, Theme theme, string label, double? value, string? side, Color color)
    {
        var (lw, _) = ui.MeasureText(side != null ? $"{label} 100°" : label, LabelStyle);
        var (vw, vh) = ui.MeasureText("100%", ValueStyle);
        float w = MathF.Ceiling(MathF.Max(54, 5 + lw + 6 + vw + 5)), h = 28;
        return ui.Custom(w, h, (g, st) =>
        {
            if (st.Hover > 0.001f) g.FillRoundRect(0, 0, w, h, 5, theme.HoverFill.WithOpacity(st.Hover));
            g.Text(side != null ? $"{label} {side}" : label, 5, 5.5f, LabelStyle, theme.TextSecondary);
            string text = Percent(value);
            var (tw, _) = g.MeasureText(text, ValueStyle);
            g.Text(text, w - 5 - tw, 2, ValueStyle, value == null ? theme.TextTertiary : theme.Text);
            float by = h - 7, bw = w - 10;
            g.FillRoundRect(5, by, bw, 4, 2, theme.TextTertiary.WithOpacity(0.2f));
            float fill = (float)(bw * Math.Clamp(value ?? 0, 0, 100) / 100);
            if (fill > 1) g.FillRoundRect(5, by, fill, 4, 2, LoadColor(value, color, theme));
        });
    }

    /// <summary>A wider tile: the number drawn over a filled usage graph.</summary>
    Element GraphTile(Ui ui, Theme theme, string label, double? value, string? side, History hist, Color color)
    {
        float w = 66, h = 32;
        return ui.Custom(w, h, (g, st) =>
        {
            Sparkline(g, 0, 0, w, h, hist.Last(40), 40, LoadColor(value, color, theme), true, theme);
            if (st.Hover > 0.001f) g.StrokeRoundRect(0, 0, w, h, 4, theme.HoverStroke.WithOpacity(st.Hover), 1);
            g.Text(side != null ? $"{label} {side}" : label, 4, 2, LabelStyle, theme.TextSecondary);
            g.Text(Percent(value), 4, 13, ValueStyle, value == null ? theme.TextTertiary : theme.Text);
        });
    }

    /// <summary>Label (and GPU temperature), the number, and a small graph under it.</summary>
    Element StackTile(Ui ui, Theme theme, string label, double? value, string? side, History hist, Color color)
    {
        bool graphs = _config.ShowGraphs;
        string text = value is { } v ? $"{Math.Round(v)}%" : "–";
        var (lw, _) = ui.MeasureText(label, LabelStyle);
        var (sw, _) = side != null ? ui.MeasureText(side, LabelStyle) : (0f, 0f);
        var (fullW, _) = ui.MeasureText("100%", ValueStyle);
        float w = MathF.Ceiling(MathF.Max(fullW, lw + (side != null ? ui.MeasureText("100°C", LabelStyle).Width + 5 : 0)) + 10);
        float h = LabelH + ValueH + (graphs ? GraphH + 3 : 0);

        return ui.Custom(w, h, (g, st) =>
        {
            if (st.Hover > 0.001f) g.FillRoundRect(0, 0, w, h, 5, theme.HoverFill.WithOpacity(st.Hover));
            g.Text(label, 5, 0, LabelStyle, theme.TextSecondary);
            if (side != null) g.Text(side, w - 5 - sw, 0, LabelStyle, theme.TextSecondary);
            g.Text(text, 5, LabelH - 1, ValueStyle, value == null ? theme.TextTertiary : theme.Text);
            if (graphs) Sparkline(g, 5, h - GraphH - 1, w - 10, GraphH, hist.Last(TileSamples), TileSamples, LoadColor(value, color, theme), false, theme);
        });
    }

    static Color LoadColor(double? v, Color normal, Theme t) => v >= 90 ? t.Critical : v >= 80 ? t.Caution : normal;

    /// <summary>Usage graph: a filled area under a line, newest sample at the right.</summary>
    static void Sparkline(Graphics g, float x, float y, float w, float h, double[] values, int capacity, Color color, bool track, Theme theme)
    {
        if (track)
        {
            g.FillRoundRect(x, y, w, h, 3, theme.TextTertiary.WithOpacity(0.10f));
            g.Line(x, y + h / 2, x + w, y + h / 2, theme.TextTertiary.WithOpacity(0.18f), 1);
        }
        int n = values.Length;
        if (n == 0) return;
        float step = w / Math.Max(1, capacity - 1);
        float Px(int i) => x + w - (n - 1 - i) * step;
        float Py(int i) => y + h - (float)(h * Math.Clamp(values[i], 0, 100) / 100);
        for (int i = 0; i < n; i++)
        {
            float top = Py(i);
            if (y + h - top > 0.3f) g.FillRect(Px(i) - step / 2, top, step, y + h - top, color.WithOpacity(0.28f));
        }
        for (int i = 1; i < n; i++) g.Line(Px(i - 1), Py(i - 1), Px(i), Py(i), color, 1.2f);
        if (n == 1) g.FillCircle(Px(0), Py(0), 0.8f, color);
    }

    string Deg(double c) => SensorMath.Temperature(c, _config.Fahrenheit).Replace("°C", "°").Replace("°F", "°");

    // ── Hover cards ─────────────────────────────────────────────────────

    float CpuCardHeight() => 20 + 20 + BigGraphH + 12 + 14 + 22 + 6 + 14;

    void DrawCpuCard(Graphics g)
    {
        var t = g.Theme;
        Header(g, "CPU", _cpuNow?.Usage, t);
        g.Text(Fit(g, $"{_cpu.Name} · {Environment.ProcessorCount} threads", TextStyle, CardW), 0, 20, TextStyle, t.TextSecondary);
        float y = 40;
        Sparkline(g, 0, y, CardW, BigGraphH, _cpuHist.Last(CardSamples), CardSamples, LoadColor(_cpuNow?.Usage, CpuColor, t), true, t);
        y += BigGraphH + 12;
        g.Text("Per thread", 0, y, SmallStyle, t.TextTertiary);
        y += 14;
        var per = _cpuNow?.PerThread ?? Array.Empty<double>();
        if (per.Length > 0)
        {
            float gap = 2, bw = (CardW - gap * (per.Length - 1)) / per.Length, bh = 22;
            for (int i = 0; i < per.Length; i++)
            {
                float bx = i * (bw + gap), fill = (float)(bh * Math.Clamp(per[i], 0, 100) / 100);
                g.FillRoundRect(bx, y, bw, bh, 2, t.TextTertiary.WithOpacity(0.12f));
                if (fill > 0.5f) g.FillRoundRect(bx, y + bh - fill, bw, fill, 2, LoadColor(per[i], CpuColor, t));
            }
        }
        y += 22 + 6;
        Footer(g, y, t);
    }

    float GpuCardHeight()
    {
        float h = 20 + 20 + BigGraphH + 10 + 18 + 30;
        if (_gpuNow is { } s && (s.TemperatureC != null || s.PowerPercent != null || s.FanRpm > 0)) h += 18;
        return h + 14;
    }

    void DrawGpuCard(Graphics g)
    {
        var t = g.Theme;
        Header(g, "GPU", _gpuNow?.Usage, t);
        g.Text(Fit(g, _gpu?.Name ?? "GPU", TextStyle, CardW), 0, 20, TextStyle, t.TextSecondary);
        float y = 40;
        Sparkline(g, 0, y, CardW, BigGraphH, _gpuHist.Last(CardSamples), CardSamples, LoadColor(_gpuNow?.Usage, GpuColor, t), true, t);
        y += BigGraphH + 10;
        if (_gpuNow is not { } s) { Footer(g, y + 48, t); return; }

        // The busiest engine always, then any other that's doing something (idle "Security 0%" etc. is noise).
        var busy = s.Engines.Take(1).Concat(s.Engines.Skip(1).Where(e => e.Usage >= 1)).Take(3);
        string engines = string.Join(" · ", busy.Select(e => $"{e.Engine} {Math.Round(e.Usage)}%"));
        g.Text(Fit(g, engines.Length > 0 ? engines : "Idle", TextStyle, CardW), 0, y, TextStyle, t.TextSecondary);
        y += 18;
        Bar(g, y, "Video memory", $"{SensorMath.Gb(s.VramUsed)} / {SensorMath.Gb(s.VramTotal)} GB",
            s.VramTotal == 0 ? 0 : (double)s.VramUsed / s.VramTotal * 100, GpuColor, t);
        y += 30;

        var parts = new List<string>();
        if (s.TemperatureC is { } c) parts.Add(SensorMath.Temperature(c, _config.Fahrenheit));
        if (s.FanRpm > 0) parts.Add($"Fan {s.FanRpm} RPM");
        if (s.PowerPercent is { } p) parts.Add($"Power {Math.Round(p)}%");
        if (parts.Count > 0)
        {
            g.Text(string.Join(" · ", parts), 0, y, TextStyle, t.TextSecondary);
            y += 18;
        }
        Footer(g, y, t);
    }

    float RamCardHeight() => 20 + 30 + 10 + BigGraphH + 10 + 18 + 14;

    void DrawRamCard(Graphics g)
    {
        var t = g.Theme;
        Header(g, "Memory", _ramNow?.Usage, t);
        float y = 22;
        if (_ramNow is { } m)
            Bar(g, y, $"{SensorMath.Gb(m.Used)} GB used", $"of {SensorMath.Gb(m.Total)} GB", m.Usage, RamColor, t);
        y += 30 + 10;
        Sparkline(g, 0, y, CardW, BigGraphH, _ramHist.Last(CardSamples), CardSamples, LoadColor(_ramNow?.Usage, RamColor, t), true, t);
        y += BigGraphH + 10;
        if (_ramNow is { } r)
            g.Text(Fit(g, $"Available {SensorMath.Gb(r.Available)} GB · Committed {SensorMath.Gb(r.CommitUsed)} / {SensorMath.Gb(r.CommitLimit)} GB", TextStyle, CardW),
                0, y, TextStyle, t.TextSecondary);
        y += 18;
        Footer(g, y, t);
    }

    static void Header(Graphics g, string title, double? value, Theme t)
    {
        g.Text(title, 0, 0, TitleStyle, t.Text);
        string v = value is { } x ? $"{Math.Round(x)}%" : "–";
        var (vw, _) = g.MeasureText(v, TitleStyle);
        g.Text(v, CardW - vw, 0, TitleStyle, t.Text);
    }

    /// <summary>A label, a right-aligned figure, and a thin bar under them.</summary>
    static void Bar(Graphics g, float y, string label, string figure, double percent, Color color, Theme t)
    {
        g.Text(label, 0, y, TextStyle, t.Text);
        var (fw, _) = g.MeasureText(figure, TextStyle);
        g.Text(figure, CardW - fw, y, TextStyle, t.TextSecondary);
        float by = y + 19;
        g.FillRoundRect(0, by, CardW, 5, 2.5f, t.TextTertiary.WithOpacity(0.18f));
        float fill = (float)(CardW * Math.Clamp(percent, 0, 100) / 100);
        if (fill > 1) g.FillRoundRect(0, by, fill, 5, 2.5f, LoadColor(percent, color, t));
    }

    static void Footer(Graphics g, float y, Theme t) => g.Text("Click to open Task Manager", 0, y, SmallStyle, t.TextTertiary);

    static string Fit(Graphics g, string text, TextStyle style, float max)
    {
        if (g.MeasureText(text, style).Width <= max) return text;
        int lo = 0, hi = text.Length;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (g.MeasureText(text[..mid].TrimEnd() + "…", style).Width <= max) lo = mid; else hi = mid - 1;
        }
        return text[..lo].TrimEnd() + "…";
    }

    /// <summary>The drag bubble: three bars in the tiles' colours.</summary>
    static void DrawBubbleIcon(Graphics g, float size)
    {
        float bw = size / 5, gap = size / 10, x = (size - 3 * bw - 2 * gap) / 2;
        float[] heights = { 0.55f, 0.9f, 0.7f };
        Color[] colors = { CpuColor, GpuColor, RamColor };
        for (int i = 0; i < 3; i++)
        {
            float bh = size * 0.8f * heights[i];
            g.FillRoundRect(x + i * (bw + gap), size * 0.9f - bh, bw, bh, bw / 3, colors[i]);
        }
    }

    // ── Menu ────────────────────────────────────────────────────────────

    static void OpenTaskManager() => AppKit.Open("taskmgr.exe");

    void BuildMenu(MenuBuilder m)
    {
        m.Item("Open Task Manager", OpenTaskManager)
         .Item("Edit settings…", () => AppKit.Open(_config.FilePath))
         .Separator()
         .Check("CPU", _config.ShowCpu, () => Toggle("ShowCpu", !_config.ShowCpu))
         .Check("GPU", _config.ShowGpu, () => Toggle("ShowGpu", !_config.ShowGpu))
         .Check("RAM", _config.ShowRam, () => Toggle("ShowRam", !_config.ShowRam))
         .Check("Temperature", _config.ShowTemperatures, () => Toggle("ShowTemperatures", !_config.ShowTemperatures))
         .Check("Graphs", _config.ShowGraphs, () => Toggle("ShowGraphs", !_config.ShowGraphs))
         .Separator()
         .Check("Layout: tiles", _config.Layout == "tiles", () => SetLayout("tiles"))
         .Check("Layout: compact", _config.Layout == "compact", () => SetLayout("compact"))
         .Check("Layout: bars", _config.Layout == "bars", () => SetLayout("bars"))
         .Check("Layout: graph", _config.Layout == "graph", () => SetLayout("graph"))
         .Separator()
         .Check("Start with Windows", _config.StartWithWindows, () =>
         {
             bool enabled = !_config.StartWithWindows;
             _config.Set("StartWithWindows", enabled);
             AppKit.SetStartWithWindows(AppName, enabled);
         });
    }

    void SetLayout(string layout)
    {
        _config.SetLayout(layout);
        _widget.Invalidate();
    }

    void Toggle(string key, bool value)
    {
        _config.Set(key, value);
        _widget.Invalidate();
        Refresh();
    }
}
