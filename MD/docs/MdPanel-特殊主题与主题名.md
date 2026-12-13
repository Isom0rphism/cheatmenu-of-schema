# 特殊主题卡包：The B.E. / Pilgrimage of Compassion

日期：2026-12-10

## 数据位置

| 主题 | ID | 英文名 | 数据位置 | 位置/规则 |
|---|---|---|---|---|
The B.E. | 3001 | The B.E. | `mirrordungeon-theme-floor/6.json`（嵌套目录） | 3F–10F，固定 4 节点；`hiddenThemeRate=0.0002`；固定奖励 `9242 / 9083 / 9082 / 9081` |
Pilgrimage of Compassion | 1122 | Pilgrimage of Compassion | `mirrordungeon-theme-floor/1.json`（嵌套目录）；平铺 t2 也有同 ID | 4F–5F（Removed content）、4F–10F（Removed content）、6 nodes |

之前 MdPanel 只扫描平铺的 `mirrordungeon-theme-floor-t1..t6`，没有读嵌套目录：

```text
mirrordungeon-theme-floor/0.json ... 6.json
```

所以 3001 缺失；1122 虽在平铺 t2，但名称没有从全量本地化读取。

## 修复

- `PackObservation` 现在同时扫描：
  - 平铺 `mirrordungeon-theme-floor*.json`
  - 嵌套 `mirrordungeon-theme-floor/*.json`
- 候选主题数：**128**
- 已确认包含：
  - `3001 The B.E.`
  - `1122 Pilgrimage of Compassion`
- `/dashboard/md/packs` 返回 `names` 字典（ID → 英文名）。
- 新客户端插件 `MdThemeNames.dll` 在 `MdPanelBehaviour.SyncObserve` 后把：
  - 行文本 `#id` → `#id EnglishName`
  - “换掉/当前池”也带名称。

## 饰品

镜牢主题池的礼物已同步到 MdPanel：

- 镜牢池：379
- 旧目录：378
- 池内遗漏补入：79（完整清单见 `docs/probe/mdpanel-gift-missing.md`）
- 已包含 `9822 Virtue - Zhi`、`9271 Heishou Bolus - Mao` 等。

## 选择

主题候选来自主题表全集，MdPanel 的换入仍走 `DetectThemeFloor`；安装后可直接选择 3001 / 1122。
