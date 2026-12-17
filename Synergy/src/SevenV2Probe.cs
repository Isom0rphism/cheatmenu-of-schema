using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using BepInEx;

namespace LimtoSevenSynergyV2;

/// <summary>
/// W1's proven read-only reflection probe, kept deliberately unchanged in shape.
/// Only addition: exports LastCount for the optional E2 typed hooks.
/// </summary>
internal static class SevenV2Probe
{
    internal const int SevenKeywordValue = 10008;
    internal static volatile int LastCount;

    internal sealed class UnitSnap
    {
        public string Type;
        public object UnitId;
        public object CharacterId;
        public string Association;
        public bool IsSeven;
        public bool HasPersonalityId;
        public object PersonalityId;
    }

    internal sealed class BattleSnap
    {
        public bool Found;
        public int Count;
        public int Tier;
        public string Signature;
        public string Summary;
        public List<UnitSnap> Units;
    }

    internal static int Tier(int sevenCount) => sevenCount >= 4 ? 2 : sevenCount >= 2 ? 1 : 0;

    internal static BattleSnap ReadBattleSnapshot()
    {
        var snap = new BattleSnap { Units = new List<UnitSnap>() };
        var unitType = FindType("BattleUnitModel");
        var bomType = FindType("BattleObjectManager");
        if (unitType is null || bomType is null) return snap;

        var inst = StaticMember(bomType, "Instance") ?? StaticMember(bomType, "instance") ?? StaticMember(bomType, "_instance");
        if (inst is null) return snap;

        var factionType = FindType("UNIT_FACTION");
        if (factionType is null) return snap;

        var fill = bomType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .FirstOrDefault(m => m.Name == "LimtoFillModels" && m.GetParameters().Length == 3);
        if (fill is null) return snap;

        object list;
        try
        {
            var listType = fill.GetParameters()[0].ParameterType;
            list = Activator.CreateInstance(listType);
            var player = Enum.Parse(factionType, "PLAYER");
            fill.Invoke(inst, new[] { list, player, (object)false });
        }
        catch
        {
            return snap;
        }

        snap.Found = true;
        var units = new List<object>();
        foreach (var u in ListValues(list)) if (u != null) units.Add(u);

        var parts = new List<string>();
        foreach (var u in units)
        {
            var s = DescribeUnit(u);
            if (s is null) continue;
            snap.Units.Add(s);
            if (s.IsSeven) snap.Count++;
            parts.Add((s.IsSeven ? "7:" : "-:") + (s.PersonalityId ?? s.UnitId ?? "?") + "/" + s.Association);
        }
        snap.Tier = Tier(snap.Count);
        snap.Summary = string.Join(" | ", parts);
        snap.Signature = string.Join(";", snap.Units.OrderBy(x => x.Association).ThenBy(x => x.UnitId?.ToString())
            .Select(x => $"{x.UnitId}:{x.Association}:{x.IsSeven}"));
        LastCount = snap.Count;
        return snap;
    }

    private static UnitSnap DescribeUnit(object unit)
    {
        var s = new UnitSnap { Type = unit.GetType().FullName, IsSeven = false };
        try
        {
            s.UnitId = InvokeNoArg(unit, "GetUnitID");
            s.CharacterId = InvokeNoArg(unit, "GetCharacterID");
            s.Association = AssociationString(unit);

            var dataModel = Member(unit, "UnitDataModel", "_unitDataModel");
            if (dataModel is not null)
            {
                var pid = Member(dataModel, "PersonalityId", "_personalityId");
                if (pid is not null) { s.PersonalityId = pid; s.HasPersonalityId = true; }
                if (string.IsNullOrEmpty(s.Association)) s.Association = AssociationString(dataModel);
            }
            s.IsSeven = HasSevenAssociation(unit) || (dataModel is not null && HasSevenAssociation(dataModel));
        }
        catch { }
        return s;
    }

    internal static string AssociationString(object obj)
    {
        var list = Member(obj, "AssociationList", "_associationList");
        if (list is null && !ReferenceEquals(obj, null))
        {
            var dataModel = Member(obj, "UnitDataModel", "_unitDataModel");
            if (dataModel is not null) list = Member(dataModel, "AssociationList", "_associationList");
        }
        var vals = new List<string>();
        foreach (var x in ListValues(list)) if (x != null) vals.Add(x.ToString());
        return string.Join(",", vals);
    }

    internal static bool HasSevenAssociation(object obj)
    {
        var list = Member(obj, "AssociationList", "_associationList");
        foreach (var x in ListValues(list))
        {
            if (x is null) continue;
            try { if (Convert.ToInt64(x) == SevenKeywordValue) return true; } catch { }
            if (string.Equals(x.ToString(), "SEVEN", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    internal static List<object> ListValues(object list)
    {
        var values = new List<object>();
        if (list is null || list is string) return values;
        if (list is IEnumerable en)
        {
            foreach (var x in en) values.Add(x);
            return values;
        }
        try
        {
            var t = list.GetType();
            var countObj = Member(list, "Count", "size", "_size");
            int count = countObj is null ? 0 : Convert.ToInt32(countObj);
            var getItem = t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .FirstOrDefault(m => m.Name == "get_Item" && m.GetParameters().Length == 1);
            if (getItem is null) return values;
            for (var i = 0; i < count; i++)
                values.Add(getItem.Invoke(list, new object[] { i }));
        }
        catch { }
        return values;
    }

    internal static void WriteState(BattleSnap snap)
    {
        try
        {
            var path = Path.Combine(Paths.BepInExRootPath, "seven-synergy-v2-state.json");
            var doc = new
            {
                timestamp = DateTimeOffset.Now.ToString("o"),
                sevenCount = snap.Count,
                tier = snap.Tier,
                units = snap.Units.Select(u => new
                {
                    type = u.Type,
                    unitId = u.UnitId?.ToString(),
                    characterId = u.CharacterId?.ToString(),
                    association = u.Association,
                    isSeven = u.IsSeven,
                }).ToList(),
            };
            File.WriteAllText(path, JsonSerializer.Serialize(doc, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    internal static Type FindType(string name)
    {
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            try
            {
                var t = asm.GetType(name, false);
                if (t is not null) return t;
            }
            catch { }
        }
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            try
            {
                foreach (var t in asm.GetTypes())
                    if (t.Name == name) return t;
            }
            catch { }
        }
        return null;
    }

    internal static object Member(object obj, params string[] names)
    {
        if (obj is null) return null;
        var t = obj.GetType();
        for (var cur = t; cur is not null; cur = cur.BaseType)
        {
            foreach (var n in names)
            {
                try
                {
                    var p = cur.GetProperty(n, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                    if (p is not null) return p.GetValue(obj);
                    var f = cur.GetField(n, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                    if (f is not null) return f.GetValue(obj);
                }
                catch { }
            }
        }
        return null;
    }

    internal static object StaticMember(Type t, params string[] names)
    {
        for (var cur = t; cur is not null; cur = cur.BaseType)
        {
            foreach (var n in names)
            {
                try
                {
                    var p = cur.GetProperty(n, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly);
                    if (p is not null) return p.GetValue(null);
                    var f = cur.GetField(n, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly);
                    if (f is not null) return f.GetValue(null);
                }
                catch { }
            }
        }
        return null;
    }

    internal static object InvokeNoArg(object obj, string name)
    {
        try
        {
            var m = obj.GetType().GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .FirstOrDefault(x => x.Name == name && x.GetParameters().Length == 0);
            return m?.Invoke(obj, null);
        }
        catch { return null; }
    }
}
