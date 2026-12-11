using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;

namespace LimtoCheatMenu;

/// <summary>
/// 调试模式：12 罪人 → 选择人格 / EGO（带名字、费用/等级），写回服务端当前 run。
/// UI 参考镜牢控制台：上方罪人按钮，下方人格/EGO 列表 + 应用。
/// </summary>
internal sealed class RosterPanel
{
    private sealed class PInfo
    {
        public int Id;
        public int Sinner;
        public string Name;
        public int Rank;
    }

    private sealed class EInfo
    {
        public int Id;
        public int Sinner;
        public string Name;
        public string Grade;
    }

    private static readonly string[][] Sinners =
    {
        new[] { "1 李箱", "1 Yi Sang" },
        new[] { "2 浮士德", "2 Faust" },
        new[] { "3 唐吉诃德", "3 Don Quixote" },
        new[] { "4 良秀", "4 Ryōshū" },
        new[] { "5 默尔索", "5 Meursault" },
        new[] { "6 鸿璐", "6 Hong Lu" },
        new[] { "7 希斯克利夫", "7 Heathcliff" },
        new[] { "8 以实玛利", "8 Ishmael" },
        new[] { "9 罗佳", "9 Rodion" },
        new[] { "10 辛克莱", "10 Sinclair" },
        new[] { "11 奥提斯", "11 Outis" },
        new[] { "12 格里高尔", "12 Gregor" },
    };

    private List<PInfo> _personalities = new();
    private List<EInfo> _egos = new();
    private bool _loaded;
    private bool _loading;
    private bool _loadFailed;
    private int _sinner = 1;
    private int _personality;
    private int _ego;
    private int _sync = 1;
    private Vector2 _scrollP;
    private Vector2 _scrollE;
    private string _baseUrl = "http://127.0.0.1:8080";
    private bool _busy;
    private string _status = "";

    internal void Draw(string baseUrl, bool zh)
    {
        _baseUrl = baseUrl;
        EnsureCatalog(zh);

        GUILayout.Label(zh ? "调试模式：选择罪人 → 人格 / EGO" : "Debug: sinner -> personality / EGO");
        GUILayout.Space(3f);

        // 12 个罪人按钮，4 个一行
        for (var row = 0; row < 3; row++)
        {
            GUILayout.BeginHorizontal();
            for (var col = 0; col < 4; col++)
            {
                var idx = row * 4 + col;
                var old = GUI.backgroundColor;
                if (_sinner == idx + 1) GUI.backgroundColor = new Color(0.4f, 0.9f, 1f);
                if (GUILayout.Button(Sinners[idx][zh ? 0 : 1], GUILayout.Height(24f)))
                {
                    _sinner = idx + 1;
                    _personality = 0;
                    _ego = 0;
                    _scrollP = Vector2.zero;
                    _scrollE = Vector2.zero;
                }
                GUI.backgroundColor = old;
            }
            GUILayout.EndHorizontal();
        }

        GUILayout.Space(4f);
        GUILayout.Label(zh ? "人格（名字 / 费用）" : "Personality (name / cost)");
        _scrollP = GUILayout.BeginScrollView(_scrollP, GUILayout.Height(150f));
        var pList = _personalities.Where(x => x.Sinner == _sinner).ToList();
        if (_loading)
            GUILayout.Label(zh ? "目录读取中…" : "loading catalog…");
        else if (pList.Count == 0)
            GUILayout.Label(zh ? "该罪人没有可用人格（目录未加载？）" : "no personalities (catalog?)");
        foreach (var p in pList)
        {
            var old = GUI.backgroundColor;
            if (_personality == p.Id) GUI.backgroundColor = new Color(0.6f, 1f, 0.6f);
            if (GUILayout.Button($"{p.Name}   #{p.Id}  R{p.Rank}"))
                _personality = p.Id;
            GUI.backgroundColor = old;
        }
        GUILayout.EndScrollView();

        GUILayout.Space(3f);
        GUILayout.Label(zh ? "EGO（名字 / 等级）" : "EGO (name / grade)");
        _scrollE = GUILayout.BeginScrollView(_scrollE, GUILayout.Height(120f));
        var eList = _egos.Where(x => x.Sinner == _sinner).ToList();
        if (_loading)
            GUILayout.Label(zh ? "目录读取中…" : "loading catalog…");
        else if (eList.Count == 0)
            GUILayout.Label(zh ? "该罪人没有可用 EGO" : "no EGOs");
        foreach (var e in eList)
        {
            var old = GUI.backgroundColor;
            if (_ego == e.Id) GUI.backgroundColor = new Color(0.6f, 0.8f, 1f);
            if (GUILayout.Button($"{e.Name}   #{e.Id}  [{e.Grade}]"))
                _ego = e.Id;
            GUI.backgroundColor = old;
        }
        GUILayout.EndScrollView();

        var pName = _personalities.FirstOrDefault(x => x.Id == _personality)?.Name ?? "-";
        var eName = _egos.FirstOrDefault(x => x.Id == _ego)?.Name ?? "-";
        GUILayout.Label((zh ? "当前：" : "Selected: ")
            + $"S{_sinner}  {pName}  /  {eName}");

        GUILayout.Label(zh ? "局内同步等级（最低 1，最高 4）" : "In-run sync (1-4)");
        GUILayout.BeginHorizontal();
        for (var i = 1; i <= 4; i++)
        {
            var oldBg = GUI.backgroundColor;
            if (_sync == i) GUI.backgroundColor = new Color(1f, 0.9f, 0.4f);
            if (GUILayout.Button(i.ToString(), GUILayout.Width(40f), GUILayout.Height(24f)))
                _sync = i;
            GUI.backgroundColor = oldBg;
        }
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        if (GUILayout.Button(_busy ? "..." : (zh ? "写入当前局" : "Apply to run"), GUILayout.Height(26f)))
        {
            Apply(zh);
        }
        if (GUILayout.Button(zh ? "清空该槽" : "Clear slot", GUILayout.Width(100f), GUILayout.Height(26f)))
        {
            _personality = 0;
            _ego = 0;
            Apply(zh);
        }
        GUILayout.EndHorizontal();
        if (!string.IsNullOrEmpty(_status))
            GUILayout.Label(_status);
    }

    private void Apply(bool zh)
    {
        if (_busy) return;
        _busy = true;
        _status = zh ? "提交中…" : "Applying…";
        var sinner = _sinner;
        var personality = _personality;
        var ego = _ego;
        _ = Task.Run(async () =>
        {
            var result = await CheatClient.PostRosterAsync(
                _baseUrl, sinner, personality, ego, _sync, 5);
            _busy = false;
            _status = result ?? (zh ? "服务端未响应" : "server no response");
        });
    }

    private void EnsureCatalog(bool zh)
    {
        if (_loaded || _loading) return;
        _loading = true;
        _status = zh ? "目录读取中…" : "loading catalog…";
        var url = _baseUrl;
        _ = Task.Run(async () =>
        {
            var cat = await CheatClient.GetCatalogAsync(url);
            if (cat is null)
            {
                _loading = false;
                _status = zh ? "目录读取失败（服务端 /_probe/catalog）" : "catalog fetch failed";
                return;
            }
            var ps = new List<PInfo>();
            foreach (var x in cat.personalities ?? new List<CheatClient.RosterPersonality>())
            {
                if (x.id <= 0) continue;
                var sinner = x.characterId > 0 ? x.characterId : (x.id / 100) % 100;
                ps.Add(new PInfo
                {
                    Id = x.id,
                    Sinner = sinner,
                    Name = string.IsNullOrWhiteSpace(x.name) ? ("#" + x.id) : x.name,
                    Rank = x.rank,
                });
            }
            var es = new List<EInfo>();
            foreach (var x in cat.egos ?? new List<CheatClient.RosterEgo>())
            {
                if (x.id <= 0) continue;
                var sinner = x.characterId > 0 ? x.characterId : (x.id / 100) % 100;
                es.Add(new EInfo
                {
                    Id = x.id,
                    Sinner = sinner,
                    Name = string.IsNullOrWhiteSpace(x.name) ? ("#" + x.id) : x.name,
                    Grade = string.IsNullOrWhiteSpace(x.grade) ? "?" : x.grade,
                });
            }
            _personalities = ps;
            _egos = es;
            _loaded = true;
            _loading = false;
            _status = (zh ? "目录：" : "catalog: ") + $"{ps.Count} personalities / {es.Count} EGO";
        });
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

    private static object StaticMember(Type t, string name)
    {
        var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        if (p != null) { try { return p.GetValue(null); } catch { } }
        var f = t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        if (f != null) { try { return f.GetValue(null); } catch { } }
        return null;
    }

    private static int IntMember(object o, string name)
    {
        try
        {
            var t = o.GetType();
            var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (p != null) return Convert.ToInt32(p.GetValue(o));
            var f = t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (f != null) return Convert.ToInt32(f.GetValue(o));
        }
        catch { }
        return 0;
    }

    private static string StrMember(object o, string name)
    {
        try
        {
            var t = o.GetType();
            var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (p != null) return p.GetValue(o)?.ToString();
            var f = t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (f != null) return f.GetValue(o)?.ToString();
        }
        catch { }
        return null;
    }
}
