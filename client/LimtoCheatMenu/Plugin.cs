using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;

namespace LimtoCheatMenu;

/// <summary>
/// BepInEx 6（IL2CPP）插件入口。
///
/// <para>职责只有两件：</para>
/// <list type="number">
///   <item>注册 <see cref="CheatWindow"/> 到 IL2CPP 域并挂到常驻对象上；</item>
///   <item>读配置：服务端地址、热键、是否常显。</item>
/// </list>
///
/// <para>安装：把 <c>LimtoCheatMenu.dll</c> 放进**实际运行实例**的
/// <c>BepInEx\plugins\</c>（本机是 <c>lc-schemacraft\testinstance\BepInEx\plugins\</c>）。</para>
/// </summary>
[BepInPlugin(Guid, "Schemacraft Cheat Menu", Version)]
public sealed class CheatMenuPlugin : BasePlugin
{
    public const string Guid = "limto.cheatmenu";
    public const string Version = "1.1.2";

    internal static ManualLogSource LogSource = null!;

    private ConfigEntry<string> _serverUrl = null!;
    private ConfigEntry<string> _hotkey = null!;
    private ConfigEntry<bool> _autoShow = null!;

    public override void Load()
    {
        LogSource = Log;

        _serverUrl = Config.Bind(
            "General", "ServerUrl", "http://127.0.0.1:8080",
            "私服地址（含端口）。作弊菜单会请求 {ServerUrl}/_cheat。");

        _hotkey = Config.Bind(
            "General", "Hotkey", "F8",
            "呼出/隐藏面板的热键（Unity KeyCode 名称，如 F8、F9、Insert）。");

        _autoShow = Config.Bind(
            "General", "AutoShow", false,
            "true = 面板常显（用于排查热键失效）。");

        Log.LogInfo("Schemacraft 作弊菜单：开始注册类型…");

        try
        {
            ClassInjector.RegisterTypeInIl2Cpp<CheatWindow>();
            Log.LogInfo("ClassInjector 注册 CheatWindow 成功");
        }
        catch (System.Exception ex)
        {
            Log.LogWarning("ClassInjector 注册失败（可能重复注册）：" + ex.Message);
        }

        try
        {
            var window = AddComponent<CheatWindow>();
            window.Init(_serverUrl.Value, _hotkey.Value, _autoShow.Value, "zh");
            Log.LogInfo($"作弊菜单已加载；服务端 = {_serverUrl.Value}；热键 = {_hotkey.Value}；常显 = {_autoShow.Value}");
        }
        catch (System.Exception ex)
        {
            Log.LogError("AddComponent<CheatWindow> 失败：" + ex);
        }
    }
}
