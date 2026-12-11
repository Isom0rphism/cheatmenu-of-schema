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

namespace LimtoGiftFix;

/// <summary>
/// P0 修复：客户端礼物目录为空 + BossGiftSlots 关闭。
///
/// 1. 从 PortableLethe 静态表读取 ego-gift-mirrordungeon*，填充 LimtoCatalog 的
///    `_gifts` / `_giftById`（FindGift / AllGifts 立即生效）；
/// 2. 打开 LimtoRewardDials.BossGiftSlots；
/// 3. 在 LimtoCatalog.EnsureLoaded 后再次注入，防止被重建覆盖。
///
/// 只改客户端内存，不写存档、不改服务端。
/// </summary>
[BepInPlugin(Guid, "Schemacraft Gift Fix", Version)]
public sealed class GiftFixPlugin : BasePlugin
{
    public const string Guid = "limto.giftfix";
    public const string Version = "0.1.0";
    internal static ManualLogSource Log2 = null!;

    public override void Load()
    {
        Log2 = Log;
        Log.LogInfo("LimtoGiftFix: loading");
        try
        {
            ClassInjector.RegisterTypeInIl2Cpp<GiftFixHost>();
            AddComponent<GiftFixHost>();
        }
        catch (Exception e)
        {
            Log.LogWarning("LimtoGiftFix: host register failed: " + e.Message);
        }
        GiftFix.PatchEnsureLoaded();
    }
}

public sealed class GiftFixHost : MonoBehaviour
{
    private int _frames;
    private int _applied;

    private void Update()
    {
        if (++_frames < 240) return;
        if (_applied >= 3) return;
        _applied++;
        GiftFix.Apply("update#" + _applied);
    }
}

internal static class GiftFix
{
    private static Harmony _harmony;
    private static bool _patched;
    private static int _lastGiftCount = -1;

    internal static void PatchEnsureLoaded()
    {
        try
        {
            var t = FindType("Limtochess.LimtoCatalog");
            if (t is null) { GiftFixPlugin.Log2.LogWarning("GiftFix: LimtoCatalog not found"); return; }
            var m = t.GetMethod("EnsureLoaded", BindingFlags.NonPublic | BindingFlags.Static)
                    ?? t.GetMethod("EnsureLoaded", BindingFlags.Public | BindingFlags.Static);
            if (m is null) { GiftFixPlugin.Log2.LogWarning("GiftFix: EnsureLoaded not found"); return; }
            _harmony = new Harmony(GiftFixPlugin.Guid);
            _harmony.Patch(m, postfix: new HarmonyMethod(typeof(GiftFix).GetMethod(nameof(AfterEnsureLoaded), BindingFlags.NonPublic | BindingFlags.Static)));
            _patched = true;
            GiftFixPlugin.Log2.LogInfo("GiftFix: EnsureLoaded patched");
        }
        catch (Exception e)
        {
            GiftFixPlugin.Log2.LogWarning("GiftFix: patch EnsureLoaded failed: " + e.Message);
        }
    }

    private static void AfterEnsureLoaded()
    {
        ApplyCatalog("ensureLoaded");
    }

    internal static void Apply(string tag)
    {
        ApplyDials();
        ApplyCatalog(tag);
    }

    private static void ApplyDials()
    {
        SetStatic("Limtochess.LimtoRewardDials", "BossGiftSlots", true);
        SetStatic("Limtochess.LimtoRewardDials", "GiftEnhanceMax", 2);
        SetStatic("Limtochess.LimtoRewardDials", "LastBossGiftEnhancePicks", 2);
        SetStatic("Limtochess.LimtoScenarioDials", "MaxGifts", 4);
        GiftFixPlugin.Log2.LogInfo("GiftFix: dials BossGiftSlots=true, MaxGifts=4, GiftEnhanceMax=2");
    }

    private static void ApplyCatalog(string tag)
    {
        try
        {
            var catType = FindType("Limtochess.LimtoCatalog");
            var giftType = FindType("Limtochess.LimtoCatalogGift");
            if (catType is null || giftType is null)
            {
                GiftFixPlugin.Log2.LogWarning($"GiftFix: types missing cat={catType != null} gift={giftType != null}");
                return;
            }

            // Il2CppInterop 把 private static field 暴露为属性（get__gifts/set__gifts），
            // 先找属性，再退回字段。
            MemberInfo giftsMember = catType.GetProperty("_gifts", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)
                                     ?? (MemberInfo)catType.GetField("_gifts", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
            MemberInfo byIdMember = catType.GetProperty("_giftById", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)
                                     ?? (MemberInfo)catType.GetField("_giftById", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
            if (giftsMember is null || byIdMember is null)
            {
                GiftFixPlugin.Log2.LogWarning("GiftFix: _gifts/_giftById not found (property or field)");
                return;
            }

            object Get(MemberInfo m) => m is PropertyInfo p ? p.GetValue(null) : ((FieldInfo)m).GetValue(null);
            Type TypeOf(MemberInfo m) => m is PropertyInfo p ? p.PropertyType : ((FieldInfo)m).FieldType;
            void Set(MemberInfo m, object v)
            {
                if (m is PropertyInfo p) p.SetValue(null, v);
                else ((FieldInfo)m).SetValue(null, v);
            }

            var current = Get(giftsMember);
            var currentCount = 0;
            if (current != null)
            {
                var cp = current.GetType().GetProperty("Count");
                if (cp != null) currentCount = Convert.ToInt32(cp.GetValue(current));
            }
            if (currentCount > 0)
            {
                if (currentCount != _lastGiftCount)
                {
                    _lastGiftCount = currentCount;
                    GiftFixPlugin.Log2.LogInfo($"GiftFix[{tag}]: catalog already {currentCount}");
                }
                return;
            }

            var rows = LoadGiftRows();
            if (rows.Count == 0)
            {
                GiftFixPlugin.Log2.LogWarning("GiftFix: no ego-gift-mirrordungeon rows found");
                return;
            }

            var listType = TypeOf(giftsMember);
            var dictType = TypeOf(byIdMember);
            var list = Activator.CreateInstance(listType);
            var dict = Activator.CreateInstance(dictType);
            var add = listType.GetMethod("Add");
            var setItem = dictType.GetMethod("set_Item");
            if (list is null || dict is null || add is null || setItem is null)
            {
                GiftFixPlugin.Log2.LogWarning($"GiftFix: cannot build catalog (list={list != null} dict={dict != null} add={add != null} set={setItem != null})");
                return;
            }

            var made = 0;
            foreach (var row in rows)
            {
                var gift = Activator.CreateInstance(giftType);
                SetMember(gift, "id", row.Id);
                SetMember(gift, "name", row.Name ?? "");
                SetMember(gift, "keyword", row.Keyword ?? "None");
                SetMember(gift, "tier", row.Tier);
                add.Invoke(list, new[] { gift });
                setItem.Invoke(dict, new[] { (object)row.Id, gift });
                made++;
            }
            Set(giftsMember, list);
            Set(byIdMember, dict);
            _lastGiftCount = made;
            GiftFixPlugin.Log2.LogInfo($"GiftFix[{tag}]: injected {made} gifts " +
                $"(sample {rows[0].Id}:{rows[0].Name} T{rows[0].Tier}/{rows[0].Keyword})");
        }
        catch (Exception e)
        {
            GiftFixPlugin.Log2.LogWarning("GiftFix: ApplyCatalog failed: " + e);
        }
    }

    private sealed class GiftRow
    {
        internal int Id;
        internal string Name;
        internal string Keyword;
        internal int Tier;
    }

    private static List<GiftRow> LoadGiftRows()
    {
        var root = Path.Combine(Paths.GameRootPath, "PortableLethe", "static", "StaticData", "static-data");
        if (!Directory.Exists(root))
        {
            GiftFixPlugin.Log2.LogWarning("GiftFix: static-data not found: " + root);
            return new List<GiftRow>();
        }

        var names = new Dictionary<int, string>();
        var loc = Path.Combine(Paths.GameRootPath, "PortableLethe", "static", "Localize", "en");
        if (Directory.Exists(loc))
        {
            foreach (var f in Directory.GetFiles(loc, "EN_EGOgift_MirrorDungeon*.json"))
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(f));
                    if (!doc.RootElement.TryGetProperty("dataList", out var arr)) continue;
                    foreach (var e in arr.EnumerateArray())
                    {
                        if (e.TryGetProperty("id", out var id) && e.TryGetProperty("name", out var n))
                            names[id.GetInt32()] = n.GetString() ?? "";
                    }
                }
                catch { }
            }
        }

        var rows = new List<GiftRow>();
        var seen = new HashSet<int>();
        foreach (var f in Directory.GetFiles(root, "ego-gift-mirrordungeon*.json"))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(f));
                if (!doc.RootElement.TryGetProperty("list", out var arr)) continue;
                foreach (var e in arr.EnumerateArray())
                {
                    var id = e.TryGetProperty("id", out var ide) && ide.TryGetInt32(out var v) ? v : 0;
                    if (id <= 0 || !seen.Add(id)) continue;
                    var tier = 0;
                    if (e.TryGetProperty("tag", out var tags) && tags.ValueKind == JsonValueKind.Array)
                        foreach (var tag in tags.EnumerateArray())
                        {
                            var s = tag.GetString() ?? "";
                            if (s.StartsWith("TIER_", StringComparison.OrdinalIgnoreCase)
                                && int.TryParse(s.AsSpan(5), out var t)) { tier = t; break; }
                        }
                    var kw = e.TryGetProperty("keyword", out var kwe) ? kwe.GetString() : null;
                    names.TryGetValue(id, out var name);
                    rows.Add(new GiftRow { Id = id, Name = name, Keyword = kw, Tier = tier });
                }
            }
            catch { }
        }
        return rows;
    }

    private static Type FindType(string name)
    {
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            var t = asm.GetType(name, false);
            if (t != null) return t;
        }
        return null;
    }

    private static void SetStatic(string type, string field, object value)
    {
        try
        {
            var t = FindType(type);
            var f = t?.GetField(field, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (f != null) f.SetValue(null, Convert.ChangeType(value, f.FieldType));
        }
        catch { }
    }

    private static void SetMember(object obj, string name, object value)
    {
        var t = obj.GetType();
        var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (p != null && p.CanWrite) { p.SetValue(obj, Convert.ChangeType(value, p.PropertyType)); return; }
        var f = t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (f != null) f.SetValue(obj, Convert.ChangeType(value, f.FieldType));
    }
}
