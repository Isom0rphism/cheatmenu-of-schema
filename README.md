# Schemacraft Cheat Menu

面向 **PortableLethe / OpenLethe** 私服的 Schemacraft（图式构筑 / Limtochess）作弊菜单与调试工具。

本仓库包含 **Schemacraft + 作弊菜单**，以及独立的 **MD / MdPanel** 和 **Gacha** 目录：

- BepInEx 客户端插件 `LimtoCheatMenu`
- 客户端 E.G.O 饰品修复 `LimtoGiftFix`
- 服务端 Schemacraft 引擎插件 `limto-schemacraft`
- 预构建的 cheat-only Release 包
- Schemacraft 协同效果 mod `LimtoSevenSynergyV2`（Seven E1–E5，见 [`Synergy/`](Synergy/)）
- 独立的 `MD/` 与 `Gacha/` 内容

MD / MdPanel / 镜牢静态表统一放在 [`MD/`](MD/)；抽卡修复源码和抓包工具放在 [`Gacha/`](Gacha/)；协同效果 mod 的源码、release DLL 与配置放在 [`Synergy/`](Synergy/)。

## 上游仓库

本项目基于以下上游项目的数据和接口：

- **PortableLethe**  
  <https://github.com/HZBHZB1234/PortableLethe>
- **OpenLethe**（PortableLethe 使用的服务端）  
  <https://github.com/HZBHZB1234/OpenLethe>

请优先阅读 PortableLethe 的安装与版本说明。本项目不是 PortableLethe 官方项目，也不代表上游立场。

## 功能

- 取消 Schemacraft 手动配队限制
- 全卡包随机 / 点亮全图 / 禁用苦难 / 禁用图式歪曲
- 调试配队：罪人、人格、EGO 列表写入当前 run
- E.G.O 饰品目录与当前持有管理（729 条；中文名优先；按关键词/tier 筛选）
- 中英文切换
- F8 打开/关闭作弊菜单

## 环境要求

- Windows
- 已安装 **PortableLethe**，服务端运行在 `http://127.0.0.1:5180`
- 游戏 BepInEx 6（IL2CPP, net6）可加载插件
- 游戏已进入 Schemacraft，或通过 `/_probe/start` 创建调试 run

## 安装

### 方式 A：使用 Release（推荐）

1. 完全退出游戏；
2. 备份游戏目录；
3. 下载：

   [`release/LimtoCheatMenu-v1.1.5-PortableLethe.zip`](release/LimtoCheatMenu-v1.1.5-PortableLethe.zip)

4. 解压到游戏根目录（与 `LimbusCompany.exe`、`BepInEx` 同级）；
5. 运行包内：

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\install.ps1
   ```

6. 启动 PortableLethe，再启动游戏；
7. 游戏内按 **F8**。

### 方式 B：手动

把 Release 包内容按目录复制：

```text
BepInEx/plugins/LimtoCheatMenu/LimtoCheatMenu.dll
BepInEx/plugins/LimtoGiftFix.dll
PortableLethe/server/plugins/limto-schemacraft/
  OpenLethe.LimtoSchemaCraft.dll
  LimtoSchemaCraft.Core.dll
  plugin.json
```

然后重启 PortableLethe 和游戏。

### 配置

作弊菜单配置：

```text
BepInEx/config/limto.cheatmenu.cfg
```

关键项：

```ini
[General]
ServerUrl = http://127.0.0.1:5180
Hotkey = F8
AutoShow = false
```

服务端插件通过 `PortableLethe/server/plugins/limto-schemacraft` 加载；装好后需要重启服务端。

## MD / MdPanel

MdPanel、MdPanelAdapter、MdThemeNames 和镜牢事件/商店静态表都在 [`MD/`](MD/)。
安装：

```powershell
powershell -ExecutionPolicy Bypass -File .\MD\install-md.ps1
```

## Gacha

抽卡修复源码、抓包/解密工具和说明在 [`Gacha/`](Gacha/)；不是本次 cheat-only Release 的组成部分。

## 使用

- F8：打开/关闭作弊菜单
- 服务端端点：
  - `/_probe/*`：调试与状态
  - `/_probe/giftcatalog`：E.G.O 饰品目录
  - `/api/*LimtoChess*`：Schemacraft 协议实现

## 从源码构建

### 客户端

```powershell
dotnet build .\client\LimtoCheatMenu\CheatMenu.csproj `
  -c Release `
  -p:GameDir="D:\Steam\steamapps\common\Limbus Company"
```

输出：

```text
client/LimtoCheatMenu/bin/Release/LimtoCheatMenu.dll
```

### 服务端

服务端插件依赖 OpenLethe 的插件 SDK。先准备 PortableLethe/OpenLethe 源码或引用目录，然后：

```powershell
dotnet build .\server\src\LimtoSchemaCraft.Plugin\LimtoSchemaCraft.Plugin.csproj `
  -c Release `
  -p:OpenLetheServerRoot="<OpenLethe.Server 编译输出目录>"
```

服务端 Release DLL 已包含在 Release 包内；只有需要修改引擎时才需要自行构建。

## 目录

```text
client/
  LimtoCheatMenu/       客户端作弊菜单源码
  LimtoGiftFix/         客户端 E.G.O 饰品修复
server/
  src/LimtoSchemaCraft.Core/
  src/LimtoSchemaCraft.Plugin/
  data/                 协议/校准数据
  tests/                服务端测试
  tools/                构建与验证工具
release/
  LimtoCheatMenu-v1.1.5-PortableLethe.zip
MD/
  BepInEx/                  MdPanel 客户端
  PortableLethe/            MdPanelAdapter / 镜牢静态表
  docs/                     镜牢与 MdPanel 文档
  src/                      MdPanelAdapter / MdThemeNames 源码
  tools/                    静态表同步
  install-md.ps1            单独安装 MdPanel
Gacha/
  src/Gacha.cs              抽卡修复源码
  docs/                     抽卡实现与官服抓包分析
  tools/                    抓包/提取/解密工具
```

## 版本

当前 Release：`v1.1.5`（不发布到 GitHub Release；完整自用包也在本地）。  
源码版本号以 `client/LimtoCheatMenu/CheatMenu.csproj` 为准。

## 免责声明

本项目仅用于本地私服/单机调试、内容测试与录像演示；不修改官方服务器，不提供官方游戏资源。  
Limbus Company 游戏资源版权归 **Project Moon** 所有。

## License

MIT，见 [LICENSE](LICENSE)。

## 致谢

见 [CREDITS.md](CREDITS.md)。
