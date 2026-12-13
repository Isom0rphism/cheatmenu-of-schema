# Schemacraft 调试 + E.G.O 饰品 + 镜牢控制台 v1.1.5（PortableLethe 全量包）

面向 **PortableLethe（OpenLethe 服务端）** 的 Schemacraft（Limtochess）BepInEx 客户端补丁 + 服务端扩展。
本版本把“调试配队”和“E.G.O 饰品”做成两个**互相独立、可同时打开**的浮窗。

> 只改当前 Schemacraft run 的临时状态，不修改账号存档、不写入官方服务器。
> 适合本地/私服调试、内容测试、录像演示。

---

## 1. 功能

### 原有作弊菜单

- 取消手动配队限制（经费 99 / 高费上限）
- 全卡包随机 / 点亮全图 / 禁用苦难 / 禁用图式歪曲
- 中英文切换

### 调试模式（独立浮窗）

- 12 个罪人按钮；
- 人格列表：`人格名 · 罪人名`（如 `The House of Spiders: The Index Nursefather · Yi Sang`），
  后置 `#id` 与 rank；
- EGO 列表：名字 + `#id` + grade；
- 局内同步等级按钮 **1–4**；
- 写入当前 run 的该罪人槽位；支持清空槽位。

### 镜牢控制台（MdPanel）

- 本全量包包含 `MdPanel.dll` + `MdGiftGate.dll` + `MdGiftIcon.dll` + `MdNotice.dll`；
- 默认 **隐藏**：按 **` / ~（BackQuote）** 呼出；
- 配置在 `BepInEx\config\rog.mdpanel.cfg`，`ServerRoot` 已默认 `http://127.0.0.1:5180`。

### E.G.O 饰品（独立浮窗）

- **启用 E.G.O 饰品**（设置客户端 `MaxGifts` / `BossGiftSlots`）；
- 最大持有数量滑块 **1–12**；
- 当前持有列表：`名称 #id`，逐件移除；
- 饰品目录 **373 条**：
  - 名称 + `[T1–T5]` + `[#id]` + `[关键词/Keywordless]`；
  - 按 T1–T5 / 全部筛选；
  - 鼠标滚轮翻找；
  - 逐条添加、清空全部、刷新目录/状态。
- 写入当前 run 的 `gifts`，不改账号。

---

## 2. 环境要求

- Windows + **PortableLethe**（OpenLethe 服务端，端口默认 5180）
- 游戏 BepInEx 6（IL2CPP, net6）已可加载插件
- `PortableLethe/static` 静态数据完整（含 `ego-gift-mirrordungeon*.json` 与 `EN_EGOgift...` 本地化）
- 游戏内已进入 Schemacraft，或先通过 `/_probe/start` 造一局（调试用）

---

## 3. 安装

### 方式 A：一键安装（推荐）

直接双击：

```text
一键安装.cmd
```

或右键 `Install-OneClick.ps1` → “使用 PowerShell 运行”。

它会自动寻找 Limbus Company、调用 `install.ps1`、复制客户端/服务端插件和镜牢静态表，
结束时暂停显示结果。需要手动指定游戏目录时：

```powershell
powershell -ExecutionPolicy Bypass -File .\一键安装.ps1 -GameDir "D:\Steam\steamapps\common\Limbus Company"
```

### 方式 B：高级脚本

```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1 -GameDir "D:\Steam\steamapps\common\Limbus Company"
```

脚本会：

1. 检查 `PortableLethe/server` 与 `BepInEx` 是否存在；
2. 备份同名旧文件到 `backup-v1.1.5-<时间>/`；
3. 复制客户端/服务端 DLL；
4. 打印安装结果。

### 方式 C：手动

把本包内容按目录覆盖到游戏根目录：

```
BepInEx/plugins/LimtoCheatMenu/LimtoCheatMenu.dll
BepInEx/plugins/LimtoGiftFix.dll
BepInEx/plugins/MdPanel.dll
BepInEx/plugins/MdGiftGate.dll
BepInEx/plugins/MdGiftIcon.dll
BepInEx/plugins/MdNotice.dll
PortableLethe/server/plugins/limto-schemacraft/*
PortableLethe/server/plugins/mdpanel-adapter/*
```

然后重启游戏（PortableLethe 会重启服务端）。

---

## 4. 使用

1. 启动游戏，进入 Schemacraft；
2. 按 **F8** 打开作弊菜单；
3. 勾选「调试模式」→ 出现独立配队浮窗；
4. 勾选「E.G.O 饰品」→ 出现独立饰品浮窗；
5. 两个可以同时打开，固定在主窗口下方/右侧。

### 镜牢控制台

- 启动游戏后按 **` / ~**；
- 若想启动时直接显示，把 `rog.mdpanel.cfg` 的 `ShowOnStart` 改为 `true`。

### 调试配队

- 选罪人 → 选人格/EGO → 选同步 1–4 →「写入当前局」；
- 写完后在游戏内触发一次状态刷新（切地图/重进本局界面）。

### E.G.O 饰品

- 勾选「启用」；
- 拖动最大数量；
- 目录按 T1–T5 筛选，滚轮翻找，点「添加」；
- 在「当前持有」里点「移除」；
- 「清空全部」清空当前 run 的 gifts。

---

## 5. 服务端接口（调试用）

| 接口 | 方法 | 说明 |
|---|---|---|
`/_probe/catalog` | GET | 191 人格 / 117 EGO，带名字/rank/grade |
`/_probe/roster` | POST | `{sinnerId,personalityId,egoId,sync,egoLevel}` |
`/_probe/gifts` | GET | 当前 run 的 gifts |
`/_probe/gifts` | POST | `{giftIds:[...]}` 整表替换 |
`/_probe/state` | GET | run 状态摘要 |
`/_probe/reset` / `/_probe/start` | POST | 调试造局 |
`/dashboard/md/giftcatalog` | GET | 373 条饰品目录（名称/tier/keyword） |

> `_probe/*` 不参与正常游戏流程；可保留用于调试，也可在 `Plugin.cs` 删除后重编译。

---

## 6. 已知限制

- 本地化只有 `en`，人格/EGO/饰品显示英文名；中文标题需补 CN 本地化或映射表；
- 尚未实现饰品**强化等级**修改（MdPanel 的 Change gift level 未平移）；
- 尚未实现 Boss 奖励自动塞礼物（服务端 `giftIds` 仍为空，可用 `_probe/pending-gifts` 测试）；
- 调试写入只影响当前 run，不是账号解锁；
- `LimtoGiftFix` 仅注入客户端目录/开关，不保证所有自定义礼物图标/描述完整；
- 官方未实装 EGO 同步 5，调试存档请谨慎使用。

---

## 7. 文件校验

见 `SHA256SUMS.txt`。

## 8. 致谢

- **Lethe / LetheLauncher** 团队：私服框架、Mod 加载与逆向资料；
- **OpenLethe / PortableLethe**：服务端框架与插件机制；
- **MdPanel（镜牢控制台）** 作者：**清欣_qingxin**；礼物目录/添加移除的交互参考；
- **Project Moon**：Limbus Company；
- 以及所有提供日志、测试与反馈的社区玩家。

---

License: 仅供学习/私服调试使用；游戏资源版权归 Project Moon 所有。

## English

Schemacraft **debug menu** and **E.G.O gift menu** for **PortableLethe**.
A BepInEx 6 IL2CPP client plugin (optional gift-catalog fix) plus OpenLethe server
`_probe/*` endpoints.

> Runtime platform: [HZBHZB1234/PortableLethe](https://github.com/HZBHZB1234/PortableLethe)
> Upstream Schemacraft server plugin: [HZBHZB1234/limto-schemacraft](https://github.com/HZBHZB1234/limto-schemacraft)

### Features

- **Debug team panel**
  - 12 sinners; personality list shows `identity title · sinner name` + `#id` / rank;
  - EGO list with name, `#id`, grade;
  - in-run sync level **1–4**;
  - writes the current Schemacraft run, or clears a slot.
- **E.G.O gift panel (independent)**
  - enable gifts (`MaxGifts` / `BossGiftSlots`);
  - max held count **1–12**;
  - held gifts list, remove one by one;
  - 373-entry catalog: `name [T1–T5] [#id] [keyword/Keywordless]`;
  - T1–T5 filter, mouse-wheel scroll, add / wipe / reload;
  - **the debug and gift panels are independent and can be open at the same time.**
- **Server probe endpoints**
  - `GET  /_probe/catalog` — 191 personalities / 117 EGOs;
  - `POST /_probe/roster` — write sinner / personality / EGO / sync into the current run;
  - `GET/POST /_probe/gifts` — read or replace the current run's gifts;
  - `GET  /_probe/state`, `POST /_probe/reset`, `POST /_probe/start` — debug run setup;
  - `GET  /dashboard/md/giftcatalog` — 373 gifts with names/tier/keyword.

### Install

Download `release/LimtoCheatMenu-MdPanel-v1.1.5-PortableLethe.zip`, extract, then run:

```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1 `
  -GameDir "D:\Steam\steamapps\common\Limbus Company"
```

Manual install:

```
BepInEx\plugins\LimtoCheatMenu\LimtoCheatMenu.dll
BepInEx\plugins\LimtoGiftFix.dll
PortableLethe\server\plugins\limto-schemacraft\
PortableLethe\server\plugins\mdpanel-adapter\
```

Press **F8** in game.

### Build

```powershell
dotnet build src\LimtoCheatMenu\CheatMenu.csproj -c Release `
  -p:GameDir="D:\Steam\steamapps\common\Limbus Company"
dotnet build src\LimtoGiftFix\LimtoGiftFix.csproj -c Release `
  -p:GameDir="D:\Steam\steamapps\common\Limbus Company"
```

Server patch:

```powershell
git clone https://github.com/HZBHZB1234/limto-schemacraft
cd limto-schemacraft
git apply ..\LimtoChess-CheatMenu\patches\limto-schemacraft-probe.patch
dotnet build src\LimtoSchemaCraft.Plugin\LimtoSchemaCraft.Plugin.csproj -c Release `
  -p:OpenLetheServerRoot="<PortableLethe>\OpenLethe-main\src"
```

### Notes

- Display names come from `PortableLethe/static/Localize/en`; only `en` is installed, so the UI shows English.
- The plugin does **not** read Lethe `custom_limbus_data` mod personalities/EGOs; the catalog is built from the server's base static tables.
- Gifts/enhance: enhancement editing, automatic boss-reward giftIds, and CN/KR localization are not implemented yet.
- Debug writes only affect the current run; account save editing is outside this plugin.
- The Mirror Dungeon console (MdPanel) is a separate mod; set `ShowOnStart = false` if you want it hidden by default.

See the full report: `docs/E.G.O饰品与调试模式-施工与技术报告.pdf`.

### Credits / License

- PortableLethe and limto-schemacraft by HZBHZB1234 and contributors;
- **MdPanel (Mirror Dungeon console)** by **清欣_qingxin** for gift catalog/add/remove interaction reference;
- Project Moon for Limbus Company.
Original code in this repository is MIT-licensed. Third-party components and upstream repositories are listed in `THIRD_PARTY_NOTICES.md`; game assets are not redistributed.




---

## v1.1.5 饰品目录修复

- MdPanel 的 `giftcatalog` 改为从**镜牢主题池**（`mirrordungeon-theme-floor*` 的
  `egoGiftPool` / `specificEgoGiftPool` / `fixedRewardEgoGifts`）生成，而不是只扫
  `ego-gift-mirrordungeon*`。
- 名称改为读取全部 `EN_EGOgift*.json`，包括活动/剧情礼物。
- 镜牢池 379 个；旧目录 378 个；补入池内遗漏 **79 个**，移除不在池内的 **78 个**旧项。
- 已补入示例：
  - `9822 Virtue - Zhi (智)`
  - `9271 Heishou Bolus - Mao`
  - `9243 Trial Extraction : A.B.S`
  - `9807 Sword Sharpened with Tears`
- 完整遗漏清单见 `docs/MdPanel-遗漏饰品清单.md`。


### 镜牢事件 / 商店

包内 `PortableLethe/static/StaticData/static-data` 已带同步后的镜牢表（18 个目录、154 个文件），
安装脚本会复制到游戏 `PortableLethe/static/StaticData/static-data`，修复事件/商店/主题/战斗表为空：

- `abnormality-event` / `event` / `dungeonEvent`
- `mirrordungeon`（含 07-extreme 商店/休息/强化）
- `mirrordungeon-constraint`（10 层约束）
- `mirrordungeon-theme-floor`（含 3001 事件主题）
- `battle-mirrordungeon` / encounterinfo / droppool / common-data
- `ego-gift-mirrordungeon`

安装后会保留原文件备份到 `backup-bundle-<时间>`。

### 主题卡包观测 v1.1.5

- MdPanel 的候选主题现在来自平铺 + `mirrordungeon-theme-floor/` 目录，共 **128** 个；
- 已加入：
  - `3001 The B.E.`（特殊主题，3F–10F）
  - `1122 Pilgrimage of Compassion`（特殊主题）
- 主题行显示为 `#id EnglishName`，由 `MdThemeNames.dll` 在 `SyncObserve` 后补名；
- 所有候选都来自镜牢主题表，`DetectThemeFloor` 可直接换入。


---

## 特殊主题

- **3001 The B.E.**：3F–10F，固定 4 节点；mirrordungeon-theme-floor/6.json。
- **1122 Pilgrimage of Compassion**：4F–5F/4F–10F（Removed content），6 nodes；mirrordungeon-theme-floor/1.json。
- 主题候选共 128，主题行显示 #id EnglishName（MdThemeNames.dll）。
