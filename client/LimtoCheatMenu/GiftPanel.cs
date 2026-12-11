using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;

namespace LimtoCheatMenu;

/// <summary>
/// E.G.O 饰品（独立菜单，不依赖调试模式）。
///
/// - 启用后设置 LimtoScenarioDials.MaxGifts / BossGiftSlots；
/// - 目录来自 /_probe/giftcatalog（380 条，带名字/tier/keyword；旧服务端回退 /dashboard/md/giftcatalog）；
/// - 当前持有来自 /_probe/gifts，支持逐件移除 / 按 tier 筛选后添加；
/// - 写入只改当前 Schemacraft run。
/// </summary>
internal sealed class GiftPanel
{
    private string _baseUrl = "http://127.0.0.1:8080";
    private bool _enabled;
    private int _maxGifts = 4;
    private int _appliedMax = -1;
    private int _tierFilter; // 0=All, 1..5
    private bool _catalogLoading;
    private bool _catalogLoaded;
    private bool _catalogFailed;
    private float _nextRetry;
    private bool _heldLoading;
    private bool _busy;
    private string _status = "";
    private List<CheatClient.GiftInfo> _catalog = new();
    private List<CheatClient.GiftEntry> _held = new();
    private Vector2 _scrollHeld;
    private Vector2 _scrollCatalog;

    internal void Draw(string baseUrl, bool zh)
    {
        _baseUrl = baseUrl;
        EnsureCatalog(zh);
        EnsureHeld(zh);

        _enabled = GUILayout.Toggle(_enabled,
            zh ? " 启用 E.G.O 饰品（调试写入当前局）" : " Enable E.G.O gifts (debug)");
        if (_enabled && _appliedMax != _maxGifts)
        {
            ApplyMaxGifts(zh);
        }

        GUILayout.BeginHorizontal();
        GUILayout.Label((zh ? "最大持有数量：" : "Max gifts: ") + _maxGifts, GUILayout.Width(160f));
        var newMax = Mathf.RoundToInt(GUILayout.HorizontalSlider(_maxGifts, 1f, 12f));
        if (newMax != _maxGifts)
        {
            _maxGifts = newMax;
            if (_enabled) ApplyMaxGifts(zh);
        }
        GUILayout.EndHorizontal();

        GUILayout.Space(4f);
        GUILayout.Label(zh ? "当前持有（名称 / id）" : "Held (name / id)");
        _scrollHeld = GUILayout.BeginScrollView(_scrollHeld, GUILayout.Height(100f));
        if (_held.Count == 0)
            GUILayout.Label(zh ? "当前没有 E.G.O 饰品" : "no E.G.O gifts on you");
        foreach (var g in _held.ToList())
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(GiftName(g.giftId) + "  #" + g.giftId, GUILayout.ExpandWidth(true));
            if (GUILayout.Button(zh ? "移除" : "Remove", GUILayout.Width(64f)))
                Remove(g.giftId, zh);
            GUILayout.EndHorizontal();
        }
        GUILayout.EndScrollView();

        GUILayout.Space(4f);
        GUILayout.Label(zh ? "饰品目录（滚轮翻找 / 按稀有度筛选）" : "Catalog (wheel to scroll / tier filter)");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(zh ? "全部" : "All", GUILayout.Width(56f))) _tierFilter = 0;
        for (var t = 1; t <= 5; t++)
        {
            if (GUILayout.Button("T" + t, GUILayout.Width(48f)))
                _tierFilter = t;
        }
        if (GUILayout.Button(zh ? "刷新目录" : "Reload", GUILayout.Width(90f)))
            RefreshCatalog(zh);
        GUILayout.EndHorizontal();
        GUILayout.Label(_tierFilter == 0
            ? (zh ? "稀有度：全部" : "Tier: All")
            : (zh ? "稀有度：T" : "Tier: T") + _tierFilter);

        var list = _catalog
            .Where(x => _tierFilter == 0 || x.tier == _tierFilter)
            .OrderBy(x => x.tier)
            .ThenBy(x => x.id)
            .ToList();

        _scrollCatalog = GUILayout.BeginScrollView(_scrollCatalog, GUILayout.Height(240f));
        if (_catalogLoading)
            GUILayout.Label(zh ? "饰品目录读取中…" : "loading gift catalog…");
        else if (_catalogFailed || (_catalog.Count == 0 && !_catalogLoading))
            GUILayout.Label(zh ? "目录为空/读取失败，点「刷新目录」重试" : "catalog empty/failed; press Reload");
        else if (list.Count == 0)
            GUILayout.Label(zh ? "该稀有度没有饰品" : "no gifts in this tier");
        foreach (var g in list)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(GiftLine(g), GUILayout.ExpandWidth(true));
            if (GUILayout.Button(zh ? "添加" : "Add", GUILayout.Width(56f)))
                Add(g.id, zh);
            GUILayout.EndHorizontal();
        }
        GUILayout.EndScrollView();

        GUILayout.BeginHorizontal();
        if (GUILayout.Button(zh ? "清空全部" : "Wipe gifts", GUILayout.Width(90f)))
            PostGifts(new List<int>(), zh);
        if (GUILayout.Button(zh ? "刷新状态" : "Refresh", GUILayout.Width(90f)))
        {
            RefreshHeld(zh);
            ApplyMaxGifts(zh);
        }
        GUILayout.EndHorizontal();
        if (!string.IsNullOrEmpty(_status))
            GUILayout.Label(_status);
    }

    private static string GiftLine(CheatClient.GiftInfo g)
    {
        var kw = string.IsNullOrWhiteSpace(g.keyword) || g.keyword.Equals("None", StringComparison.OrdinalIgnoreCase)
            ? "Keywordless"
            : g.keyword;
        return $"{g.name} [T{g.tier}] [#{g.id}] [{kw}]";
    }

    private string GiftName(int id)
    {
        var g = _catalog.FirstOrDefault(x => x.id == id);
        return g is null || string.IsNullOrWhiteSpace(g.name) ? ("#" + id) : g.name;
    }

    private void EnsureCatalog(bool zh)
    {
        if (_catalogLoaded || _catalogLoading) return;
        if (Time.unscaledTime < _nextRetry) return;
        _catalogLoading = true;
        _catalogFailed = false;
        var url = _baseUrl;
        _ = Task.Run(async () =>
        {
            var list = await CheatClient.GetGiftCatalogAsync(url);
            _catalogLoading = false;
            if (list is null)
            {
                _catalogFailed = true;
                _catalogLoaded = false;
                _nextRetry = Time.unscaledTime + 3f;
                _status = zh ? "饰品目录读取失败（服务端 /dashboard/md/giftcatalog）" : "gift catalog fetch failed";
                return;
            }
            _catalog = list;
            _catalogLoaded = true;
            _catalogFailed = false;
            _status = (zh ? "饰品目录：" : "catalog: ") + list.Count;
        });
    }

    private void RefreshCatalog(bool zh)
    {
        _catalogLoaded = false;
        _catalogFailed = false;
        _catalogLoading = false;
        _nextRetry = 0f;
        _catalog.Clear();
        EnsureCatalog(zh);
    }

    private void EnsureHeld(bool zh)
    {
        if (_heldLoading) return;
        RefreshHeld(zh);
    }

    private void RefreshHeld(bool zh)
    {
        if (_heldLoading) return;
        _heldLoading = true;
        var url = _baseUrl;
        _ = Task.Run(async () =>
        {
            var state = await CheatClient.GetGiftsAsync(url);
            _held = state?.gifts ?? new List<CheatClient.GiftEntry>();
            _heldLoading = false;
        });
    }

    private void Add(int giftId, bool zh)
    {
        if (!_enabled || _busy) return;
        var ids = _held.Select(x => x.giftId).ToList();
        if (!ids.Contains(giftId)) ids.Add(giftId);
        PostGifts(ids, zh);
    }

    private void Remove(int giftId, bool zh)
    {
        if (!_enabled || _busy) return;
        var ids = _held.Select(x => x.giftId).Where(x => x != giftId).ToList();
        PostGifts(ids, zh);
    }

    private void PostGifts(List<int> ids, bool zh)
    {
        if (_busy) return;
        _busy = true;
        _status = zh ? "写入中…" : "applying…";
        var url = _baseUrl;
        _ = Task.Run(async () =>
        {
            var result = await CheatClient.PostGiftIdsAsync(url, ids);
            _busy = false;
            _status = result ?? (zh ? "服务端未响应" : "server no response");
            var state = await CheatClient.GetGiftsAsync(url);
            _held = state?.gifts ?? new List<CheatClient.GiftEntry>();
        });
    }

    private void ApplyMaxGifts(bool zh)
    {
        try
        {
            var t = FindType("Limtochess.LimtoScenarioDials");
            if (t is null) { _status = zh ? "找不到 LimtoScenarioDials" : "LimtoScenarioDials not found"; return; }
            var f = t.GetField("MaxGifts", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (f is not null)
            {
                f.SetValue(null, _maxGifts);
                _appliedMax = _maxGifts;
            }
            else
            {
                var p = t.GetProperty("MaxGifts", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (p is not null && p.CanWrite)
                {
                    p.SetValue(null, _maxGifts);
                    _appliedMax = _maxGifts;
                }
                else
                {
                    _status = zh ? "找不到 MaxGifts 字段" : "MaxGifts not found";
                    return;
                }
            }

            var r = FindType("Limtochess.LimtoRewardDials");
            var rf = r?.GetField("BossGiftSlots", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (rf is not null) rf.SetValue(null, true);
            _status = (zh ? "已启用：MaxGifts=" : "enabled: MaxGifts=") + _maxGifts;
        }
        catch (Exception e)
        {
            _status = (zh ? "MaxGifts 设置失败：" : "MaxGifts failed: ") + e.Message;
        }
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
}
