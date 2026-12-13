using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace MdThemeNames;

[BepInPlugin(Guid, "MdPanel Theme Names", Version)]
public sealed class MdThemeNamesPlugin : BasePlugin
{
    public const string Guid = "limto.mdthemenames";
    public const string Version = "0.1.0";
    internal static ManualLogSource Log2 = null!;

    public override void Load()
    {
        Log2 = Log;
        ClassInjector.RegisterTypeInIl2Cpp<ThemeNameHost>();
        AddComponent<ThemeNameHost>();
        Log.LogInfo("MdThemeNames loaded; waiting for MdPanel.MdPanelBehaviour");
    }
}

public sealed class ThemeNameHost : MonoBehaviour
{
    private bool _patched;
    private int _frames;
    private static readonly Harmony Harmony = new("limto.mdthemenames");

    private void Update()
    {
        if (_patched || ++_frames < 60) return;
        _frames = 0;
        var type = AppDomain.CurrentDomain.GetAssemblies()
            .Select(a => a.GetType("MdPanel.MdPanelBehaviour", false))
            .FirstOrDefault(t => t != null);
        if (type is null) return;
        var target = type.GetMethod("SyncObserve", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (target is null) return;
        try
        {
            Harmony.Patch(target, postfix: new HarmonyMethod(
                typeof(ThemeNameHost).GetMethod(nameof(Postfix), BindingFlags.Static | BindingFlags.NonPublic)));
            _patched = true;
            MdThemeNamesPlugin.Log2.LogInfo("MdThemeNames: patched MdPanelBehaviour.SyncObserve");
        }
        catch (Exception e)
        {
            MdThemeNamesPlugin.Log2.LogWarning("MdThemeNames patch failed: " + e.Message);
        }
    }

    private static void Postfix(object __instance)
    {
        try
        {
            var t = __instance.GetType();
            object Get(string name) => t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(__instance);
            var set = t.GetMethod("SetFieldText", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (set is null) return;

            var origin = Convert.ToInt64(Get("_obsOrigin") ?? 0L);
            var pick = Convert.ToInt64(Get("_obsPick") ?? 0L);
            var pool = ToLongs(Get("_obsPool"));
            var page = ToLongs(Get("_obsPageIds"));
            var names = ThemeNames.Value;

            string Name(long id) => names.TryGetValue(id, out var n) && !string.IsNullOrWhiteSpace(n)
                ? "#" + id + " " + n : "#" + id;

            set.Invoke(__instance, new object[]
            {
                "obs-o",
                "换掉：" + (origin == 0 ? "—" : Name(origin)) +
                "   当前池：" + string.Join(", ", pool.Select(Name))
            });

            for (var i = 0; i < 3; i++)
            {
                if (i >= page.Count)
                {
                    set.Invoke(__instance, new object[] { "obs-name" + i, "" });
                    continue;
                }
                var id = page[i];
                var flag = pick == id;
                set.Invoke(__instance, new object[]
                {
                    "obs-name" + i,
                    (flag ? "✓ " : "   ") + Name(id) +
                    (pool.Contains(id) ? "  （已在池里）" : "")
                });
            }
        }
        catch { }
    }

    private static List<long> ToLongs(object o)
    {
        var result = new List<long>();
        if (o is IEnumerable e)
            foreach (var x in e)
                try { result.Add(Convert.ToInt64(x)); } catch { }
        return result;
    }

    private static readonly Lazy<Dictionary<long, string>> ThemeNames = new(LoadNames);

    private static Dictionary<long, string> LoadNames()
    {
        var result = new Dictionary<long, string>();
        try
        {
            var root = BepInEx.Paths.GameRootPath;
            var candidates = new[]
            {
                Path.Combine(root, "PortableLethe", "static", "Localize", "en"),
                Path.Combine(root, "BepInEx", "..", "PortableLethe", "static", "Localize", "en"),
            };
            var dir = candidates.FirstOrDefault(Directory.Exists);
            if (dir is null) return result;
            foreach (var file in Directory.EnumerateFiles(dir, "EN_MirrorDungeonTheme*.json"))
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(file));
                    if (!doc.RootElement.TryGetProperty("dataList", out var list)) continue;
                    foreach (var row in list.EnumerateArray())
                    {
                        if (!row.TryGetProperty("id", out var idEl) || !idEl.TryGetInt64(out var id)) continue;
                        if (row.TryGetProperty("name", out var n) && n.GetString() is { Length: > 0 } name)
                            result[id] = name;
                    }
                }
                catch { }
            }
        }
        catch { }
        return result;
    }
}
