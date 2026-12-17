# LimtoSevenSynergyV2（0.3.4：W2-v2 + W3，已实机验收并部署）

状态：**0.3.4 已通过 W3 的 E3/E4/E5 单项与最终 mode=all 联测，当前正式部署为 0.3.4（mode=all）。**  
W1 保留在 `mod/M6-SevenSynergy` 及 `BepInEx/plugins/LimtoSevenSynergy.dll.w1-backup`，可一键回退。  
W2-v1 的失败源码/DLL/崩溃记录留档在 `lc-schemacraft/archive/W2-SevenSynergy-20261217/`。

> W2-v2 基线 0.2.4 DLL 留档：`docs/probe/seven/w2v2-phaseC-20261217/passed-0.2.4-modeall.dll`。下面是 W2-v2 0.2.4 的三阶段验收记录；W3 追加内容见文末「W3 0.3.4」。

## 0.2.4 成品

- DLL：`bin\Release\LimtoSevenSynergyV2.dll`
- 大小：30,720 B
- SHA-256：`EBAFFD418F5B4A93EB0833BF2E2324A42D6AFE759BF11F0D2483601BAC98D685`
- 已部署：`BepInEx\plugins\LimtoSevenSynergyV2.dll`
- 运行配置 `BepInEx\seven-w2v2.ini`：`mode=all`
- Plugin GUID：`limto.sevensynergy.v2`；名称 `Limto Seven Synergy V2`；版本 `0.2.4`

## 最终结构

- `Plugin.cs`：插件入口；只读探针 `SevenV2ProbeHost` 保持 W1 的 `LimtoFillModels(PLAYER)` + `AssociationList` 计数，写 `[SevenV2] count=... tier=...` 与 `BepInEx\seven-synergy-v2-state.json`。
- `SevenV2Config.cs`：启动时读一次 `BepInEx\seven-w2v2.ini` 的 `mode`：`off | e1 | e2 | all`。**未启用功能完全不安装其 Harmony patch。**
- `SevenV2Probe.cs`：W1 式反射只读快照，不读 BuffDetail。
- `SevenBattleV2.cs`：强类型 Harmony，引用 `BepInEx\interop\Assembly-CSharp.dll`，不使用 `object[] __args` / `object[] __result`。

### E1（2+ 场上 Seven）

- 开战：`BattleObjectManager.OnStageStart_Model(BATTLE_EVENT_TIMING)` Postfix，随机 1 名存活敌人施加 `WeaknessAnalysis` 1 层/1 回合。
- 每回合重上：`BattleUnitModel.OnRoundStart_After_Event(BATTLE_EVENT_TIMING)` Postfix。**这是实测真正每回合都会触发的入口**。
  - 只处理存活且 `IncludedInAssociation(UNIT_KEYWORD.SEVEN)` 的我方单位；
  - 每次回调写 trace；首个 Seven 的命中负责整队一次 E1，随后同回合的其他 Seven 命中在 900ms 去重窗口内记 `DUPLICATE ... skipped`；
  - 保留 `BattleObjectManager.OnRoundStart_Model_Before/After_Event` 两个 typed 观察回调（用于日志/首回合跳过标记）；实测它们只在开战首回合调用，后续回合靠 `BattleUnitModel` hook。
- 参数：强类型调用 `target.TryAddBuff_NonGiver(BUFF_UNIQUE_KEYWORD.WeaknessAnalysis, 1, 1, 0, ABILITY_SOURCE_TYPE.PASSIVE, timing, null, out addedKeyword, out addedStack, out addedTurn)`。
- 真实 trace 每次均返回 `ok=True addedKeyword=WeaknessAnalysis addedStack=1`（`addedTurn=0` 为游戏对该 out 的语义；用户实际看到每回合重新出现预测分析图标）。

### E2（2+ 场上 Seven）

- 只装两个 typed Postfix：
  - `SkillModel.GetGiveBuffStackAdder(BattleActionModel, CoinModel, BattleUnitModel, BUFF_UNIQUE_KEYWORD, int)`
  - `SkillModel.GetGiveBuffTurnAdder(BattleActionModel, BattleUnitModel, BUFF_UNIQUE_KEYWORD, int)`
- 命中条件：`keyword == Burst(41)`；`IsSchemaCraftBattle()` 为真（`LimtoBattleLauncher.IsPending` 或 `_run != null`）；typed `CountLiveSevenPlayers() >= 2`；`action.Model` 是存活且 `IncludedInAssociation(SEVEN)` 的我方单位。
- 命中后仅 `__result += 2`。每命中写 BepInEx 日志与 `BepInEx\seven-w2v2-trace.log`：
  - `[E2-CHECK] STACK/TURN skillHit ... schema=True liveSeven=2/3 giverSeven=True`
  - `[E2] STACK +2 ... baseAdder=0 newAdder=2`、`[E2] TURN +2 ... baseAdder=0 newAdder=2`
- 非 Seven 单位只出现 `[E2-CHECK] ... giverSeven=False`，不修改 `__result`。
- 没有 `BattleUnitModel.GetGiveBuffStackAdder/TurnAdder`、`TryAddBuff_NonGiver` 观察补丁或 `RightAfterAnyUnitGiveBuffBySkill` 观察补丁。

## 实机验收记录（用户画面观测 + trace）

1. **阶段 A / A-2 定位过程**
   - 0.2.1（仅 E1 两个 BOM 回合同步）：进入 TURN 1 稳定不闪退，开战预测分析可见；但后续回合不重上。
   - 0.2.2（加 BOM `OnRoundStart_Model_Before`）：两个 BOM 回合钩子仅首回合调用；你确认后续看到的预测分析是 Seven 奥提斯自身效果，不是协同。
   - 0.2.3（加 `BattleUnitModel.OnRoundStart_After_Event`）：trace 在 TURN 2、3、4、5 每回合都出现 `UnitRoundStart`，每回合一次 `E1 phase=roundStart/Unit(10402) ok=True`；你确认“每个新回合开始都看到协同预测分析重新出现/换目标，全程不闪退”。**阶段 A 通过。**
2. **阶段 B（0.2.4，mode=e2，仅 E2）**
   - 只安装两个 SkillModel Postfix。
   - trace：38 条 E2-CHECK、24 条 +2 修改（Seven 10706/11104 被修改；非 Seven 10212/10106 只 CHECK）。
   - 你实测对照反馈：“Seven 单位有 Rupture 施加加成且符合预期，其他单位没有加成。实验很成功。”**阶段 B 通过。**
3. **阶段 C（0.2.4，mode=all，E1+E2）**
   - six typed hooks 全部安装，进程全程稳定。
   - E1：开战 1 次 + TURN 2/3/4 各 1 次 `ok=True`；同回合其他 Seven 均 `DUPLICATE skipped`，无重复施加。
   - E2：Seven 10706/11104 的 STACK/TURN 成对 +2（共 36 条修改），非 Seven 未改。
   - 你反馈：“E1每回合重上与 E2 Rupture 加成均符合预期，全程稳定。”**阶段 C 通过。**

证据归档：

- `docs/probe/seven/w2v2-phaseA3-20261217/`：0.2.3 通过 trace、state、日志、TURN1 截图。
- `docs/probe/seven/w2v2-phaseB-20261217/`：0.2.4 E2-only trace/state/log。
- `docs/probe/seven/w2v2-phaseC-20261217/`：0.2.4 mode=all 通过 trace/state/log/TURN1 截图/配置。
- `docs/probe/seven/w2v2-phaseA2-20261217/`：0.2.2 只首回合的 trace。

## 构建

```powershell
$Root='D:\逆向工程习题解\lc-schemacraft'
$env:TEMP='D:\逆向工程习题解\.tmpbuild'; $env:TMP=$env:TEMP
& "$Root\toolchain\dotnet-sdk9\dotnet.exe" build "$Root\mod\M6-SevenSynergy-v2\LimtoSevenSynergyV2.csproj" `
  -c Release --no-restore -p:GameDir='D:\Steam\steamapps\common\Limbus Company'
```

## 一键回退 W1

停游戏后：删除/移走 `BepInEx\plugins\LimtoSevenSynergyV2.dll`，把 `BepInEx\plugins\LimtoSevenSynergy.dll.w1-backup` 改回 `LimtoSevenSynergy.dll`（W1 16,896 B，SHA-256 `B3EEB77D...157F7F0`），重启即可。W1 不使用 `seven-w2v2.ini`。

---

## W3 0.3.4（E3/E4/E5，2026-12-18 已验收）

- DLL：`bin\Release\LimtoSevenSynergyV2.dll`，39,936 B，SHA-256 `86427E72C481D1E29510F916F5844F188272E263B8BDB1993C1D1B7724E91145`。
- 配置 `mode=all`：安装 E1/E2 + E3/E4/E5；亦支持单测模式 `e3` / `e4` / `e5`、`e1e5`，以及回归模式 `w2` / `w3`。
- 文件：`SevenW3Battle.cs`（强 typed Harmony，E3/E4/E5）。

### E3（4+ Seven）

- 仅对存活且场上 `IncludedInAssociation(SEVEN)` 的我方 giver、非 EGO 且 `IsAttack()||IsAttackOrCounter()||IsDefense()` 的技能生效。
- `SkillModel.GetCoinScaleAdder(action, coin, oppo)` Postfix：`__result += 2`。实测守备技能10206与攻击技能10402/11104/10706均命中。
- `SkillModel.GetAttackDmgMultiplier(...)` Postfix：该层是加算 bonus（默认0），故 `__result += 0.20f`（不是乘）。实测 `baseBonus=0.0000 → newBonus=0.2000 delta=0.2000`，用户确认伤害确实更高。
- 证据：`docs/probe/seven/w3-e3-20261217/passed-0.3.1-e3-trace.log`（COIN31次、DMG28次）。

### E4（4+ Seven，按用户 2026-12-18 修订）

- 触发改为 **Clash Win 后**：`BattleActionModel.OnWinDuel(opponentAction, parryingCount, ..., timing)` typed Postfix。
- 仅当赢方 `action.Model` 是存活场上 Seven、live Seven>=4；对 `opponentAction.Model`（败方当前阶段/部位）调用 typed `TryAddBuff_NonGiver(DefenseDown, 3, 1, 0, PASSIVE, timing, action, out...)`。
- 去重：每 `ActionInstanceID + 目标当前 InstanceID` 只触发一次；开战清空字典。不依赖命中回调，因此 Boss 进入第二阶段后的当前对手模型同样可施加。
- 实测：0.3.2 用户确认拼点胜利+3可见、Boss两阶段均成功；trace 10次拼点胜利全部 `ok=True addedKeyword=DefenseDown addedStack=3`，覆盖不同阶段单位；最终0.3.4联测再有6次 APPLY 全成功。
- 证据：`docs/probe/seven/w3-e4-20261217/passed-0.3.2-e4-clashwin-trace.log`。

### E5（4+ Seven）

- 对带 active `WeaknessAnalysis` 的敌人，在 `BattleUnitModel.GetAtkResistValueByType(ATK_BEHAVIOUR,bool)` 及 `BattleUnitModel_Abnormality_Part` 覆写的 Postfix 中，把 SLASH(0)/PENETRATE(1)/HIT(2) 的最终值强制 `__result=2.0f`。
- 实测普通敌人（带E1辅助）：`SLASH oldValue=0.7500→2.0000`、`PENETRATE oldValue=1.0000→2.0000`，同时也能将高于2.0的旧值（如2.5000）覆盖回2.0000；用户确认预测分析与物理抗性变化已生效。
- 证据：`docs/probe/seven/w3-e5-20261217/passed-0.3.3-e1e5-normal-trace.log`。

### E1 多部位修订（0.3.4）

- 按用户要求：多部位敌人时随机对 **一个存活部位** 施加预测分析。`LivingEnemies()` 展开 `BattleUnitModel_Abnormality.GetAlivePartList(true)`，按 InstanceID 去重，parent 有活部位时只把部位作为候选，不再把整体/全部位作为目标。
- 最终 all-mode trace：开战 `candidates=2 targetInst=6 targetType=BattleUnitModel`；第2回合 `candidates=2 targetInst=5`；第3回合 `candidates=3 targetInst=7 unit=800901 targetType=BattleUnitModel_Abnormality_Part`，每回合只发出一次 `[E1] phase=... ok=True addedStack=1`。用户确认 E1 随机单一部位符合预期。

### mode=all 最终联测（0.3.4）

证据：`docs/probe/seven/w3-all-20261218/passed-0.3.4-modeall-trace.log`。

- 12个 typed hooks 安装；全程稳定（用户确认“全程稳定；E1随机单一部位、E3硬币/伤害、E4拼点+3均符合预期”）。
- trace 统计：E1 applied 3次；E2 STACK/TURN 各14次+2；E3 COIN30次、DMG20次；E4 CLASH-WIN APPLY6次均 ok；E5 RESIST85次。
- 当前部署：`BepInEx\plugins\LimtoSevenSynergyV2.dll` 39,936 B，SHA-256 与构建产物一致；`BepInEx\seven-w2v2.ini` = `mode=all`。

### 测试模板说明

- W3单测均用原始4Seven模板（10206 Faust / 10402 Ryoshu→sinner4 / 10706 Heathcliff / 11104 Outis）；探针实际 ID 与结算名单 CPU 均核对无误。E1+E5普通遭遇测试用由2Seven模板补入10206/10402 的临时4Seven普通模板（`docs/probe/seven/w3-e5-20261217/e1e5-4Seven-normal-template.json`）。“良秀串到李箱”为早期模板 sinnerId 写错记录，已按 `Seven-数据审计与修复-20261217.md` 核对；本插件不改人格/队伍数据。
