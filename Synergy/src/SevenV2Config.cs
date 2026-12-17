using System;
using System.IO;
using BepInEx;

namespace LimtoSevenSynergyV2;

/// <summary>
/// Startup mode, read once from BepInEx\seven-w2v2.ini:
///   off | e1 | e2 | e3 | e4 | e5 | e1e5 (E1 helper + E5 test) | w2 (e1+e2) | w3 (e3+e4+e5) | all (all five)
/// Disabled features install NO Harmony patches at all.
/// </summary>
internal static class SevenV2Config
{
    private static bool _loaded;
    private static string _mode = "off";

    internal static string SettingsPath
    {
        get
        {
            try { return Path.Combine(Paths.BepInExRootPath, "seven-w2v2.ini"); }
            catch { return "seven-w2v2.ini"; }
        }
    }

    internal static string Mode
    {
        get
        {
            if (_loaded) return _mode;
            _loaded = true;
            var raw = ReadValue("mode");
            var m = string.IsNullOrEmpty(raw) ? "off" : raw.Trim().ToLowerInvariant();
            if (m == "both") m = "all";
            if (m != "off" && m != "e1" && m != "e2" && m != "e3" && m != "e4" && m != "e5" && m != "e1e5" && m != "w2" && m != "w3" && m != "all")
            {
                try { SevenSynergyV2Plugin.Log2?.LogWarning($"[SevenV2] invalid mode='{raw}' in {SettingsPath}; using off"); } catch { }
                m = "off";
            }
            _mode = m;
            return _mode;
        }
    }

    internal static bool EnableE1 => Mode == "e1" || Mode == "e1e5" || Mode == "w2" || Mode == "all";
    internal static bool EnableE2 => Mode == "e2" || Mode == "w2" || Mode == "all";
    internal static bool EnableE3 => Mode == "e3" || Mode == "w3" || Mode == "all";
    internal static bool EnableE4 => Mode == "e4" || Mode == "w3" || Mode == "all";
    internal static bool EnableE5 => Mode == "e5" || Mode == "e1e5" || Mode == "w3" || Mode == "all";

    private static string ReadValue(string key)
    {
        try
        {
            if (!File.Exists(SettingsPath)) return "";
            foreach (var raw in File.ReadAllLines(SettingsPath))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                var eq = line.IndexOf('=');
                if (eq <= 0) continue;
                if (string.Equals(line.Substring(0, eq).Trim(), key, StringComparison.OrdinalIgnoreCase))
                    return line.Substring(eq + 1).Trim();
            }
        }
        catch { }
        return "";
    }
}
