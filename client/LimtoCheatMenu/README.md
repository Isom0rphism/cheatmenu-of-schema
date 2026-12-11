# 安装并启用作弊菜单（M1-2）

把 `LimtoCheatMenu.dll` 放进 BepInEx 插件目录即可，**不需要**改游戏文件。

---

## 一、安装

```powershell
cd D:\LetheLauncher-Distribution-7
New-Item -ItemType Directory -Force -Path "BepInEx\plugins\LimtoCheatMenu" | Out-Null
Copy-Item "D:\逆向工程习题解\lc-schemacraft\mod\M1-CheatMenu\bin\Release\LimtoCheatMenu.dll" `
          "BepInEx\plugins\LimtoCheatMenu\" -Force
```

或直接跑仓库里的脚本：

```powershell
cd D:\逆向工程习题解\lc-schemacraft
.\mod\M1-CheatMenu\Install-CheatMenu.ps1
```

默认安装到 `D:\LetheLauncher-Distribution-7\BepInEx\plugins\LimtoCheatMenu\`，
可用 `-GameDir` 指定别的游戏目录。

---

## 二、使用

1. 先启动私服（本地服或 Lethe 版），确认 `/_cheat` 可访问
2. 启动游戏，进入图式构筑（Schemacraft）
3. 按 **F8** 呼出面板

面板内容：

| 控件 | 作用 |
|---|---|
`取消手动配队限制` | 经费 6 → **99**；6 费人格最多 1 → **4** |
`启用全卡包随机` | 卡包回到完全随机（默认 = 官服概率模型） |
`应用` | `POST /_cheat`，即时生效（**下一局开局**读取） |
`刷新` | `GET /_cheat` 回读当前状态 |

面板顶部会显示服务端回显：

```
当前：经费 99 / 高费人格上限 4 / 卡包 official
```

---

## 三、配置

首次启动会生成：

```
BepInEx\config\limto.cheatmenu.cfg
```

```ini
[General]
ServerUrl = http://127.0.0.1:8080
```

- 本地服（Local）默认 `8080`
- Lethe 版（sidecar）改 `8081`
- 社区版插件后端按它的端口改

改完重启游戏生效。

---

## 四、协议（服务端需实现）

```http
GET /_cheat
→ {"unlockManualTeam":true,"fullRandomPacks":false,
   "manualBudget":99,"manualTopCostMaxCount":4,"packModel":"official"}

POST /_cheat
{"unlockManualTeam":false,"fullRandomPacks":true}
→ 同上结构
```

> 实验室 Host（自研版）已实现；社区版插件需把这两个端点加进它的路由表
> （实现可直接搬 `Core/CheatState.cs`）。

---

## 五、排错

| 现象 | 原因 / 处理 |
|---|---|
按 F8 没反应 | 看 `BepInEx\LogOutput.log` 是否有 `Schemacraft 作弊菜单已加载` |
面板显示"服务端未连接" | 服务端没起 / 端口不对 / 防火墙；先浏览器访问 `http://127.0.0.1:8080/_cheat` |
应用后开局没变化 | 开关在**下一局开局**读取；当前这局的中途改动不会改已下发的编队预算 |
卡包行为没变 | 确认 `卡包 official`（随机模型需 `random`），且卡包在下一次开包时生效 |

---

## 六、开发说明

| 文件 | 作用 |
|---|---|
`Plugin.cs` | `BasePlugin` 入口、注册 MonoBehaviour、读配置 |
`CheatWindow.cs` | IMGUI 面板（F8、两个 Toggle、应用/刷新） |
`CheatClient.cs` | `/_cheat` 的 GET/POST，2 秒超时 |
`NullableShim.cs` | 兼容 Il2Cppmscorlib 缺 `NullableAttribute` 的编译问题 |

构建：

```powershell
cd D:\逆向工程习题解\lc-schemacraft
.\toolchain\dotnet-sdk\dotnet.exe build .\mod\M1-CheatMenu\CheatMenu.csproj -c Release
```

输出：`mod\M1-CheatMenu\bin\Release\LimtoCheatMenu.dll`

> 目标框架必须是 **net6.0**（游戏运行时是 .NET 6.0.7）；
> 引用的是本机 `BepInEx\core` 与 `BepInEx\interop` 的程序集，换机器改 csproj 的
> `GameDir`/`BepInExDir` 或传 `-p:BepInExDir=...`。

---

## 调试模式（定向配队）

F8 打开 → 勾选「调试模式：定向选择人格 / EGO」：

- 12 个罪人按钮；
- 选中罪人后，人格列表（id + 名字 + cost）、EGO 列表（id + 名字 + grade）；
- 「写入当前局」→ `POST /_probe/roster`，只改当前 run 的槽位；
- 详细说明见 `docs/作弊菜单-调试模式.md`。

> 当前客户端 DLL 由 `tools/deploy_client_plugins.ps1` 部署；游戏运行中会锁文件。
