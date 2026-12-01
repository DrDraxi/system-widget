using TaskbarWidget;

namespace SystemWidget;

/// <summary><c>%LOCALAPPDATA%\SystemWidget\config.json</c> (keys are case-insensitive; all optional).</summary>
public sealed class SystemConfig
{
    readonly JsonConfig _json;

    public SystemConfig(string? path = null)
    {
        _json = new JsonConfig(path ?? Path.Combine(AppKit.DataDir("SystemWidget"), "config.json"));
        if (!_json.Exists)
        {
            _json.Root["ShowCpu"] = true;
            _json.Root["ShowGpu"] = true;
            _json.Root["ShowRam"] = true;
            _json.Root["ShowTemperatures"] = true;
            _json.Root["Layout"] = "tiles";
            _json.Root["ShowGraphs"] = true;
            _json.Root["TemperatureUnit"] = "C";
            _json.Root["RefreshSeconds"] = 1;
            _json.Root["Gpu"] = null;
            _json.Root["StartWithWindows"] = true;
            _json.Save();
        }
    }

    public string FilePath => _json.Path;
    public string? LoadError => _json.LoadError;
    public void Reload() => _json.Reload();

    public bool ShowCpu => _json.GetBool("ShowCpu", true);
    public bool ShowGpu => _json.GetBool("ShowGpu", true);
    public bool ShowRam => _json.GetBool("ShowRam", true);
    /// <summary>GPU temperature on the taskbar (and in the GPU card).</summary>
    public bool ShowTemperatures => _json.GetBool("ShowTemperatures", true);
    /// <summary>Small usage graphs under the numbers.</summary>
    public bool ShowGraphs => _json.GetBool("ShowGraphs", true);
    /// <summary>"tiles" (label, number, small graph), "compact" (one line), "bars" (number over a bar) or "graph" (number over a filled graph).</summary>
    public string Layout
    {
        get
        {
            var l = (_json.GetString("Layout") ?? "tiles").Trim().ToLowerInvariant();
            return l is "compact" or "bars" or "graph" ? l : "tiles";
        }
    }

    public void SetLayout(string layout)
    {
        _json.Set("Layout", layout);
        _json.Save();
    }

    public bool Fahrenheit => string.Equals(_json.GetString("TemperatureUnit"), "F", StringComparison.OrdinalIgnoreCase);
    /// <summary>1–10 s. Default 1.</summary>
    public int RefreshSeconds => Math.Clamp(_json.GetInt("RefreshSeconds", 1), 1, 10);
    /// <summary>Part of the GPU's name to show when there are several (default: the one with the most VRAM).</summary>
    public string? Gpu => _json.GetString("Gpu");
    public bool StartWithWindows => _json.GetBool("StartWithWindows", true);

    public void Set(string key, bool value)
    {
        _json.Set(key, value);
        _json.Save();
    }
}
