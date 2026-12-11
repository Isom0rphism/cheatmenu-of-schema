using System;
using System.Threading.Tasks;
using UnityEngine;

namespace LimtoCheatMenu;

/// <summary>
/// 作弊菜单面板（IMGUI 覆盖层）。
///
/// <para>修复记录（M1-3）：</para>
/// <list type="bullet">
///   <item><b>无法隐藏</b>：旧版 <c>OnGUI</c> 里 <c>if (!_visible &amp;&amp; !_autoShow) return;</c>
///         让 AutoShow 永久压过 <c>_visible</c>，按钮/F8 都失效。
///         现在 AutoShow 只决定**初始**可见性，之后完全由 <c>_visible</c> 控制。</item>
///   <item><b>F8 双通道互相抵消</b>：旧版同时用 legacy Input 和 IMGUI 事件切换，
///         一次按下可能切两次（=没变）。现在只在一条通道生效：
///         legacy 可用就走 Update，不可用才回落到 IMGUI 事件。</item>
/// </list>
///
/// <para>功能：两个既有开关 + 点亮全图 + 禁用图式歪曲 + 中英文切换。</para>
/// </summary>
public sealed class CheatWindow : MonoBehaviour
{
    private KeyCode _toggleKey = KeyCode.F8;
    private bool _autoShow;
    private bool _visible;

    private string _baseUrl = "http://127.0.0.1:8080";
    private bool _busy;
    private string _status = "";

    // 本地待提交值
    private bool _unlock;
    private bool _random;
    private bool _vision;
    private bool _noDistort;
    private bool _noHardship;
    private bool _zh = true;
    private bool _debugMode;
    private bool _giftMode;
    private Rect _debugRect = new Rect(20f, 350f, 700f, 640f);
    private Rect _giftRect = new Rect(740f, 350f, 700f, 690f);
    private readonly RosterPanel _roster = new();
    private readonly GiftPanel _giftPanel = new();

    // 服务端回显
    private int _serverBudget;
    private int _serverTopCost;
    private string _serverPackModel = "?";

    private readonly System.Collections.Concurrent.ConcurrentQueue<Action> _mainThread
        = new();

    private bool _legacyInputBroken;

    public void Init(string baseUrl, string hotkey, bool autoShow, string language)
    {
        _baseUrl = string.IsNullOrWhiteSpace(baseUrl) ? _baseUrl : baseUrl.Trim();
        _autoShow = autoShow;
        _visible = autoShow;
        _zh = !string.Equals(language, "en", StringComparison.OrdinalIgnoreCase);

        if (Enum.TryParse<KeyCode>(hotkey, ignoreCase: true, out var key))
        {
            _toggleKey = key;
        }

        Refresh();
    }

    private void Update()
    {
        if (!_legacyInputBroken)
        {
            try
            {
                if (Input.GetKeyDown(_toggleKey))
                {
                    ToggleVisible();
                }
            }
            catch (Exception ex)
            {
                _legacyInputBroken = true;
                _status = T("legacy Input 不可用（", "legacy Input unavailable (") + ex.GetType().Name
                + T("），已切到 IMGUI 事件通道", "); using IMGUI events");
            }
        }

        while (_mainThread.TryDequeue(out var action))
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                _status = T("UI 异常: ", "UI error: ") + ex.Message;
            }
        }
    }

    private void ToggleVisible()
    {
        _visible = !_visible;
        if (_visible)
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        if (_busy)
        {
            return;
        }

        _busy = true;
        _status = _zh ? "读取中…" : "Loading…";
        string url = _baseUrl;
        _ = Task.Run(async () =>
        {
            var st = await CheatClient.GetAsync(url);
            _mainThread.Enqueue(() =>
            {
                _busy = false;
                if (st == null)
                {
                    _status = (_zh ? "服务端未连接：" : "Server unreachable: ") + url;
                    return;
                }

                Adopt(st);
                _status = (_zh ? "已读取 " : "Loaded ") + DateTime.Now.ToString("HH:mm:ss");
            });
        });
    }

    private void Apply()
    {
        if (_busy)
        {
            return;
        }

        _busy = true;
        _status = _zh ? "提交中…" : "Applying…";
        string url = _baseUrl;
        bool unlock = _unlock;
        bool random = _random;
        bool vision = _vision;
        bool noDistort = _noDistort;
        bool noHardship = _noHardship;
        string lang = _zh ? "zh" : "en";
        _ = Task.Run(async () =>
        {
            var st = await CheatClient.PostAsync(url, unlock, random, vision, noDistort, noHardship, lang);
            _mainThread.Enqueue(() =>
            {
                _busy = false;
                if (st == null)
                {
                    _status = _zh ? "提交失败：服务端未连接或拒绝" : "Apply failed: server unreachable";
                    return;
                }

                Adopt(st);
                _status = (_zh ? "已应用 " : "Applied ") + DateTime.Now.ToString("HH:mm:ss");
            });
        });
    }

    private void Adopt(CheatClient.State st)
    {
        _unlock = st.unlockManualTeam;
        _random = st.fullRandomPacks;
        _vision = st.fullVision;
        _noDistort = st.disableDistortion;
        _noHardship = st.disableHardship;
        _zh = !string.Equals(st.language, "en", StringComparison.OrdinalIgnoreCase);
        _serverBudget = st.manualBudget;
        _serverTopCost = st.manualTopCostMaxCount;
        _serverPackModel = st.packModel ?? "?";
    }

    private string T(string zh, string en) => _zh ? zh : en;

    private void OnGUI()
    {
        // 仅当 legacy Input 不可用时，才用 IMGUI 事件切热键（避免双通道互相抵消）
        var ev = Event.current;
        if (_legacyInputBroken && ev != null && ev.type == EventType.KeyDown && ev.keyCode == _toggleKey)
        {
            ToggleVisible();
            ev.Use();
        }

        if (!_visible)
        {
            return;
        }

        const float w = 430f;
        const float h = 330f;
        var area = new Rect(20f, 20f, w, h);
        GUI.Box(area, T("Schemacraft 作弊菜单", "Schemacraft Cheat Menu"));

        GUILayout.BeginArea(new Rect(area.x + 12f, area.y + 26f, w - 24f, area.height - 34f));

        GUILayout.Label(T("服务端：", "Server: ") + _baseUrl);
        GUILayout.Label(T("当前：经费 ", "Now: budget ") + _serverBudget
                        + T(" / 高费上限 ", " / top-cost cap ") + _serverTopCost
                        + T(" / 卡包 ", " / packs ") + _serverPackModel);

        var debugNow = GUILayout.Toggle(_debugMode,
            T(" 调试模式：定向选择人格 / EGO / 同步",
              " Debug: pick personality / EGO / sync"));
        if (debugNow != _debugMode)
        {
            _debugMode = debugNow;
        }

        var giftNow = GUILayout.Toggle(_giftMode,
            T(" E.G.O 饰品（独立菜单：启用 / 最大数量 / 添加 / 移除）",
              " E.G.O Gifts (enable / max / add / remove)"));
        if (giftNow != _giftMode)
        {
            _giftMode = giftNow;
        }

        GUILayout.Space(6f);
        _unlock = GUILayout.Toggle(_unlock,
            T(" 取消手动配队限制（经费 99 / 6 费最多 4 个）",
              " Unlock manual team (budget 99 / up to 4 high-cost)"));
        _random = GUILayout.Toggle(_random,
            T(" 启用全卡包随机（关闭官服概率模型）",
              " Fully random packs (disable official odds)"));
        _vision = GUILayout.Toggle(_vision,
            T(" 点亮全图（仅可视，移动仍需掷骰）",
              " Reveal full map (visual only; rolls still required)"));
        _noHardship = GUILayout.Toggle(_noHardship,
            T(" 禁用苦难（事件选项不再附带苦难）",
              " Disable hardships (event options carry none)"));
        _noDistort = GUILayout.Toggle(_noDistort,
            T(" 禁用图式歪曲（预留：服务端尚未生成歪曲）",
              " Disable schema distortion (reserved)"));

        GUILayout.Space(8f);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(_busy ? "…" : T("应用", "Apply"), GUILayout.Height(26f)))
        {
            Apply();
        }

        if (GUILayout.Button(T("刷新", "Refresh"), GUILayout.Height(26f)))
        {
            Refresh();
        }

        if (GUILayout.Button(T("隐藏 (F8)", "Hide (F8)"), GUILayout.Height(26f)))
        {
            _visible = false;
        }

        if (GUILayout.Button(T("EN", "中文"), GUILayout.Width(56f), GUILayout.Height(26f)))
        {
            _zh = !_zh;
            Apply();
        }

        GUILayout.EndHorizontal();

        GUILayout.Space(4f);
        GUILayout.Label(_status);
        GUILayout.Label(T("注：卡包/全图立即生效；编队经费从下一局开局生效。",
                         "Note: packs/vision apply immediately; team budget applies next run."));
        GUILayout.EndArea();

        if (_debugMode)
        {
            DrawDebugPanel();
        }

        if (_giftMode)
        {
            DrawGiftPanel();
        }
    }

    private void DrawDebugPanel()
    {
        GUI.Box(_debugRect, T("调试模式：配队 / 同步", "Debug: team / sync"));
        GUILayout.BeginArea(new Rect(_debugRect.x + 8f, _debugRect.y + 24f,
            _debugRect.width - 16f, _debugRect.height - 32f));
        _roster.Draw(_baseUrl, _zh);
        GUILayout.EndArea();
    }

    private void DrawGiftPanel()
    {
        if (Screen.width < 1500 && _giftRect.x == 740f) _giftRect.x = 20f;
        if (_giftRect.x < 0f || _giftRect.x > Screen.width - 100f) _giftRect.x = 20f;
        GUI.Box(_giftRect, T("E.G.O 饰品", "E.G.O Gifts"));
        GUILayout.BeginArea(new Rect(_giftRect.x + 8f, _giftRect.y + 24f,
            _giftRect.width - 16f, _giftRect.height - 32f));
        _giftPanel.Draw(_baseUrl, _zh);
        GUILayout.EndArea();
    }
}
