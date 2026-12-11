#nullable enable
using System;
using System.IO;
using System.Text.Json;

namespace LimtoSchemaCraft.Game;

/// <summary>
/// 作弊菜单开关（在社区版插件上新增）。
///
/// <para>设计：纯静态、无宿主依赖、线程安全；状态落盘到
/// <c>{LIMTO_DATA_DIR}/cheat.json</c>（或 <c>{contentRoot}/data/limto/cheat.json</c>）。</para>
///
/// <para>五个开关：</para>
/// <list type="bullet">
///   <item><b>UnlockManualTeam</b>：手动编队经费 6→99、高费人格上限 1→4</item>
///   <item><b>FullRandomPacks</b>：卡包回到完全随机（默认走官服印刷概率）</item>
///   <item><b>FullVision</b>：点亮全图（仅视觉）</item>
///   <item><b>DisableHardship</b>：不生成苦难（事件/选项上的 hardship 置空）</item>
///   <item><b>DisableDistortion</b>：不施加图式歪曲（跳过 ApplyRollPenalty）</item>
/// </list>
/// </summary>
public static class CheatState
{
    private static readonly object Gate = new();

    private static bool _unlockManualTeam;
    private static bool _fullRandomPacks;
    private static bool _fullVision;
    private static bool _disableHardship;
    private static bool _disableDistortion;
    private static string _language = "zh";
    private static string? _filePath;

    public static bool UnlockManualTeam { get { lock (Gate) { return _unlockManualTeam; } } }
    public static bool FullRandomPacks { get { lock (Gate) { return _fullRandomPacks; } } }
    public static bool FullVision { get { lock (Gate) { return _fullVision; } } }
    public static bool DisableHardship { get { lock (Gate) { return _disableHardship; } } }
    public static bool DisableDistortion { get { lock (Gate) { return _disableDistortion; } } }
    public static string Language { get { lock (Gate) { return _language; } } }

    /// <summary>启动时调用一次，绑定持久化路径。</summary>
    public static void Attach(string? dataDir)
    {
        if (string.IsNullOrWhiteSpace(dataDir))
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(dataDir);
            _filePath = Path.Combine(dataDir, "cheat.json");
            if (File.Exists(_filePath))
            {
                var doc = JsonDocument.Parse(File.ReadAllText(_filePath));
                var r = doc.RootElement;
                lock (Gate)
                {
                    _unlockManualTeam = ReadBool(r, "unlockManualTeam", _unlockManualTeam);
                    _fullRandomPacks = ReadBool(r, "fullRandomPacks", _fullRandomPacks);
                    _fullVision = ReadBool(r, "fullVision", _fullVision);
                    _disableHardship = ReadBool(r, "disableHardship", _disableHardship);
                    _disableDistortion = ReadBool(r, "disableDistortion", _disableDistortion);
                    if (r.TryGetProperty("language", out var l) && l.ValueKind == JsonValueKind.String)
                    {
                        _language = (l.GetString() ?? "zh").ToLowerInvariant() == "en" ? "en" : "zh";
                    }
                }
            }
        }
        catch
        {
            // 读失败用默认值，不影响启动
        }
    }

    private static bool ReadBool(JsonElement r, string name, bool fallback)
        => r.TryGetProperty(name, out var v) &&
           (v.ValueKind == JsonValueKind.True || v.ValueKind == JsonValueKind.False)
            ? v.GetBoolean()
            : fallback;

    /// <summary>修改并落盘；null 表示不改。</summary>
    public static object Set(
        bool? unlockManualTeam, bool? fullRandomPacks, bool? fullVision,
        bool? disableHardship, bool? disableDistortion, string? language)
    {
        lock (Gate)
        {
            if (unlockManualTeam is { } a) { _unlockManualTeam = a; }
            if (fullRandomPacks is { } b) { _fullRandomPacks = b; }
            if (fullVision is { } c) { _fullVision = c; }
            if (disableHardship is { } d) { _disableHardship = d; }
            if (disableDistortion is { } e) { _disableDistortion = e; }
            if (!string.IsNullOrWhiteSpace(language))
            {
                _language = language.Trim().ToLowerInvariant() == "en" ? "en" : "zh";
            }

            SaveLocked();
            return SnapshotLocked();
        }
    }

    public static object Snapshot()
    {
        lock (Gate) { return SnapshotLocked(); }
    }

    private static object SnapshotLocked() => new
    {
        unlockManualTeam = _unlockManualTeam,
        fullRandomPacks = _fullRandomPacks,
        fullVision = _fullVision,
        disableHardship = _disableHardship,
        disableDistortion = _disableDistortion,
        language = _language,
        manualBudget = _unlockManualTeam ? 99 : 6,
        manualTopCostMaxCount = _unlockManualTeam ? 4 : 1,
        packModel = _fullRandomPacks ? "random" : "official",
    };

    private static void SaveLocked()
    {
        if (string.IsNullOrWhiteSpace(_filePath))
        {
            return;
        }

        try
        {
            string tmp = _filePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(SnapshotLocked(),
                new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, _filePath, overwrite: true);
        }
        catch
        {
            // 落盘失败不影响本次会话
        }
    }
}
