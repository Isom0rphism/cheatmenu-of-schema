# Synergy — LimtoSevenSynergyV2（Seven 协同效果 mod）

面向 Limbus Company / Schemacraft（图式构筑）的 **BepInEx 6（IL2CPP，net6）客户端插件**。在 Schemacraft run 的战斗中读取场上 SEVEN（`10008`）我方单位数量，按 2 人 / 4 人档位实现已验收的 E1–E5 协同效果，不改人格、阵营或静态数据。

当前正式版本：**0.3.4**（`mode=all`）。最终 `mode=all` 实机联测通过：全程稳定，E1 随机单一部位、E2 数值、E3 硬币/伤害、E4 拼点后 +3、E5 物理抗性变化均符合预期；E1–E5 单测/回归亦通过。

## 已实现效果

| 档位 | 编号 | 触发与效果 |
|---|---|---|
| 2+ 存活场上 Seven | **E1** | 开战一次，此后每个新回合开始：随机对 **1 名存活敌人**（多部位异常体则随机 1 个存活部位）施加 `WeaknessAnalysis` 1 层 / 1 回合；同回合 900ms 去重，每回合整队只施加一次。 |
| 2+ 存活场上 Seven | **E2** | Seven 我方单位对敌人施加 `Rupture`（游戏内部关键字 `Burst 41`）时，该次施加的 **层数 +2、回合数 +2**；非 Seven 单位不变。 |
| 4+ 存活场上 Seven | **E3** | 存活且在场上的 Seven 我方单位的**非 EGO** 攻击 / 保留攻击 / 防御技能：硬币威力 `+2`，技能伤害最终加算 `+0.20`（20%）。 |
| 4+ 存活场上 Seven | **E4** | **Clash Win 后**，对败方当前阶段 / 部位施加 `DefenseDown` **3 层 / 1 回合**；按“我方行动实例 + 目标当前实例”每场只触发一次；Boss 一、二阶段均生效。 |
| 4+ 存活场上 Seven | **E5** | 带有 `WeaknessAnalysis` 的敌人，其 `SLASH / PENETRATE / HIT` 三类攻击抗性最终值强制为 `2.0`（可覆盖原 0.75/1.0/2.5）。 |

> 0.3.4 的范围是 E1–E5；首批设计表中的 Faust 专属效果属后续 W4，不包含在此版本。
> 所有效果只对 Schemacraft 战斗生效，且只统计存活且在场上的 SEVEN 我方单位。

## 模式

`BepInEx/seven-w2v2.ini` 的 `mode`（启动时读取一次）：

| mode | 启用效果 |
|---|---|
| `off` | 全关；不安装 Harmony patch |
| `e1` / `e2` | 单测对应效果 |
| `e3` / `e4` / `e5` | 单测对应效果（`e3`、`e4` 仍检查场上 Seven 人数） |
| `w2` | E1 + E2 |
| `w3` | E3 + E4 + E5 |
| `e1e5` | E1 + E5（配合普通敌人测试抗性） |
| `all` | **E1–E5 全部（当前正式配置）** |

示例配置见 [`config/seven-w2v2.ini`](config/seven-w2v2.ini)（内容为 `mode=all`）。

## 安装

1. 完全退出游戏。
2. 将 [`release/LimtoSevenSynergyV2.dll`](release/LimtoSevenSynergyV2.dll) 复制到游戏的 `BepInEx/plugins/LimtoSevenSynergyV2.dll`。
3. 将 [`config/seven-w2v2.ini`](config/seven-w2v2.ini) 放到游戏的 `BepInEx/seven-w2v2.ini`。
4. 启动游戏；确认 BepInEx 日志出现 SevenV2 插件加载信息后进入 Schemacraft。

最终 DLL：39,936 字节，SHA-256 `86427E72C481D1E29510F916F5844F188272E263B8BDB1993C1D1B7724E91145`。校验和见 [`release/SHA256SUMS.txt`](release/SHA256SUMS.txt)。

环境：Windows、BepInEx 6 IL2CPP（net6）、已进入 Schemacraft run；运行依赖 BepInEx 自带的 `BepInEx.Unity.IL2CPP`、`0Harmony`、`Il2CppInterop.Runtime`、`Assembly-CSharp.dll` 等互操作程序集。

## 构建

需要 .NET SDK 与游戏生成的 `BepInEx/interop`、`BepInEx/core` 程序集：

```powershell
dotnet build src/LimtoSevenSynergyV2.csproj -c Release `
  -p:GameDir='D:\Steam\steamapps\common\Limbus Company'
```

输出为 `bin/Release/LimtoSevenSynergyV2.dll`。`GameDir` 是项目默认路径，按本机安装位置覆盖即可；其余引用均相对 `GameDir`。

## 目录

| 路径 | 内容 |
|---|---|
| `src/Plugin.cs` | 插件入口；只读探针（`LimtoFillModels(PLAYER)` + AssociationList 计数，写 `BepInEx/seven-synergy-v2-state.json`） |
| `src/SevenV2Config.cs` | 模式解析与开关 |
| `src/SevenV2Probe.cs` | 只读计数与状态快照 |
| `src/SevenBattleV2.cs` | 强类型 Harmony：E1、E2 |
| `src/SevenW3Battle.cs` | 强类型 Harmony：E3、E4、E5；`OnWinDuel` 后施加 `DefenseDown` |
| `src/LimtoSevenSynergyV2.csproj` | 构建工程（`Version 0.3.4`，net6.0） |
| `src/README.md` | 原施工详细记录（0.2.4 基线 + W3 0.3.4 续记；含 trace 字段与验收过程） |
| `release/LimtoSevenSynergyV2.dll` | 0.3.4 已验收发布二进制 |
| `config/seven-w2v2.ini` | 正式配置 |

## 实现要点

- **强类型 Harmony**：引用 `BepInEx/interop/Assembly-CSharp.dll`，不使用 `object[] __args` / `object[] __result` 反射调用；避免先前 W2-v1 的反射崩溃路线。
- **E1**：开战 `BattleObjectManager.OnStageStart_Model`，每回合 `BattleUnitModel.OnRoundStart_After_Event`；`LivingEnemies()` 对多部位异常体展开 `GetAlivePartList(true)` 并按 InstanceID 去重，只选一个部位作为目标。`TryAddBuff_NonGiver(WeaknessAnalysis, 1, 1, 0, PASSIVE, ...)`；同回合按 900ms 窗口去重。
- **E2**：只挂 `SkillModel.GetGiveBuffStackAdder` / `GetGiveBuffTurnAdder`，Seven 为 giver 且 `keyword == Burst` 时各 `+2`。
- **E3**：`GetCoinScaleAdder` +2；`GetAttackDmgMultiplier` 是**加算 bonus**，故 `+= 0.20f`（不是乘 1.2）。
- **E4**：`BattleActionModel.OnWinDuel` 后，以胜方 `action.Model` 为 Seven、败方 `opponentAction.Model` 为目标调用 `TryAddBuff_NonGiver(DefenseDown, 3, 1, 0, PASSIVE, timing, action, ...)`；去重键为行动实例 + 目标当前 InstanceID。
- **E5**：Postfix `BattleUnitModel.GetAtkResistValueByType` 及 `BattleUnitModel_Abnormality_Part` 覆写；满足 active `WeaknessAnalysis`、sevenCount ≥ 4、类型为 SLASH/PENETRATE/HIT 时 `__result = 2.0f`。
- **0.3.4 最终联测 trace 统计**：E1 applied 3；E2 STACK/TURN 各 14 次 +2；E3 COIN 30 / DMG 20；E4 APPLY 6（均成功）；E5 RESIST 85。
- **已知不包含**：E.G.O 技能加成、Faust 专属效果（W4）、运行时协同 UI（客户端后续）、Seven 以外的协同套装。W1 只做了协同计数探针，其源码留在主工程 `mod/M6-SevenSynergy`，本目录发布的是其演进的最终效果版 0.2.x→0.3.4。
