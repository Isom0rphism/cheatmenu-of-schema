''## v1.1.5（2026-12-10）

### MdPanel 主题

- 主题候选加入嵌套目录，128 个，含 3001 The B.E. / 1122 Pilgrimage of Compassion；
- 新增 `MdThemeNames.dll`，主题行显示 `#id EnglishName`。



### 安装

- 新增 `一键安装.cmd` / `Install-OneClick.ps1` / `一键安装.ps1`，自动找游戏并调用安装器。
'

### 镜牢

- 包内加入 18 个镜牢静态表目录（154 文件），修复事件/商店/主题/战斗表为空；
- 安装脚本自动复制到 `PortableLethe/static/StaticData/static-data`。
'

### 修复

- MdPanel 饰品目录改为镜牢主题池 + 全礼物表/全本地化；补 79 个池内遗漏（含 9822、9271），
  移除 78 个不在镜牢池的旧项；
- 服务端 `MdPanelAdapter.dll` 更新（26,112 B）；
- 组合包同时包含 Schemacraft 作弊菜单与 MdPanel。

## v1.1.2 Full Bundle（2026-12-08）

- 新发布形态：同时打包 Schemacraft 作弊菜单 + 镜牢控制台（MdPanel）；
- 包含 MdPanel.dll / MdGiftGate.dll / MdGiftIcon.dll / MdNotice.dll；
- 默认配置：limto.cheatmenu.cfg ServerUrl=5180；rog.mdpanel.cfg ServerRoot=5180、ShowOnStart=false、ToggleKey=BackQuote；
- 新增 install.ps1（自动找游戏、备份、复制、修端口）与 docs/安装教程.pdf。

## v1.1.2（2026-12-08）

### 修正

- MdPanel（镜牢控制台）作者署名更正为 **清欣_qingxin**（README / THIRD_PARTY / 报告）；
- 报告版本号与客户端哈希更新到 v1.1.2。

## v1.1.1（2026-12-08）

### 修复 / 调整

- 作弊菜单补齐中英双语：罪人按钮、状态栏、异常提示、礼物错误信息；
- README 增加完整 English 章节；
- 镜牢控制台（MdPanel）默认隐藏说明（`ShowOnStart=false`，独立 mod）；
- 调试模式与 E.G.O 饰品为两个独立面板，可同时打开。

# Changelog

## v1.1.0（2026-12-08）

面向 PortableLethe 的 Schemacraft 调试/饰品菜单首个社区版。

### 新增

- **调试模式浮窗**
  - 12 罪人按钮；
  - 人格列表显示 `人格名 · 罪人名`（title + name），附 `#id` / rank；
  - EGO 列表显示名字、`#id`、grade；
  - 局内同步等级 1–4；
  - 写入当前 run / 清空槽位。
- **E.G.O 饰品浮窗**
  - 启用开关；
  - 最大持有数 1–12（客户端 MaxGifts / BossGiftSlots）；
  - 当前持有列表逐件移除；
  - 373 条饰品目录，名称 + T1–T5 + #id + 关键词/Keywordless；
  - T1–T5 / 全部筛选，滚轮翻找；
  - 添加 / 清空全部 / 刷新目录 / 刷新状态。
- **服务端调试端点**
  - `/_probe/catalog`（191 人格 / 117 EGO）；
  - `/_probe/roster`（罪人/人格/EGO/同步写入当前 run）；
  - `/_probe/gifts` GET/POST（当前 run 礼物表）；
  - `/_probe/state` / `_probe/reset` / `_probe/start`。

### 修复

- 礼物目录 `tier` 字段类型错误（数字被写成 string）导致目录永远为空；
- 调试模式与 E.G.O 饰品从“互斥页签”改为两个独立、可同时打开的浮窗；
- 饰品目录从搜索框改为 T1–T5 筛选 + 滚轮，避免搜索失败；
- 无关键词饰品统一显示 `[Keywordless]`；
- 饰品行显示名称/ID/关键词，不再只有 ID。

### 已知 / 未实现

- 中文/韩文本地化（当前仅 en）；
- 饰品强化等级修改；
- Boss 奖励自动注入 giftIds；
- 账号级 EGO 同步/物品修改（本版本只改当前 run）。

### 兼容

- 客户端：BepInEx 6 IL2CPP / net6；
- 服务端：PortableLethe（OpenLethe）`limto-schemacraft` 插件；
- 与 `mdpanel-adapter` 的 `/dashboard/md/giftcatalog` 配合。
