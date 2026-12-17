using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace LimtoSevenSynergyV2;

/// <summary>
/// W3 tier-2 (4+ live Seven) effects, strongly typed, installed only for modes containing the feature:
///   E3: Seven on-field attack/defense skills (not EGO): coin power adder +2, attack dmg multiplier x1.20.
///   E4: after a clash win (BattleActionModel.OnWinDuel), apply 3 stacks DefenseDown to the defeated
///       opponent target (current phase model), once per (action instance, enemy).
///   E5: enemies with active WeaknessAnalysis: SLASH/PENETRATE/HIT final resist value forced to 2.0 (Fatal).
/// No E.G.O/Faust effects here (W4).
/// </summary>
internal static class SevenW3Battle
{
    private const int Tier2Count = 4;
    private const int CoinPowerBonus = 2;
    private const float SkillDamageBonus = 0.20f;
    private const int DefenseDownStacks = 3;
    private const int DefenseDownTurn = 1;

    private static Harmony _harmony;
    private static int _e3CoinHits, _e3DamageHits;
    private static int _e4Applied, _e4DuplicateSkips;
    private static int _e5Hits;
    private static readonly Dictionary<int, HashSet<int>> E4Seen = new();

    internal static void Install(string mode)
    {
        try
        {
            if (!SevenV2Config.EnableE3 && !SevenV2Config.EnableE4 && !SevenV2Config.EnableE5)
            {
                if (mode == "off") SevenBattleV2.Trace("[init] mode=off: no Harmony patches installed; read-only probe only");
                return;
            }

            _harmony = new Harmony(SevenSynergyV2Plugin.Guid + ".w3." + mode);

            if (SevenV2Config.EnableE3)
            {
                PatchTyped(
                    AccessTools.Method(typeof(SkillModel), nameof(SkillModel.GetCoinScaleAdder),
                        new[] { typeof(BattleActionModel), typeof(CoinModel), typeof(BattleActionModel) }),
                    "E3 SkillModel.GetCoinScaleAdder", nameof(E3CoinScaleAdderPostfix));
                PatchTyped(
                    AccessTools.Method(typeof(SkillModel), nameof(SkillModel.GetAttackDmgMultiplier),
                        new[] { typeof(BattleActionModel), typeof(CoinModel), typeof(BattleUnitModel), typeof(bool), typeof(bool) }),
                    "E3 SkillModel.GetAttackDmgMultiplier", nameof(E3AttackDmgMultiplierPostfix));
            }

            if (SevenV2Config.EnableE4)
            {
                PatchTyped(
                    AccessTools.Method(typeof(BattleObjectManager), nameof(BattleObjectManager.OnStageStart_Model), new[] { typeof(BATTLE_EVENT_TIMING) }),
                    "E4 BattleObjectManager.OnStageStart_Model", nameof(E4StageStartPostfix));
                var onWinDuel = AccessTools.GetDeclaredMethods(typeof(BattleActionModel))
                    .FirstOrDefault(m => m.Name == nameof(BattleActionModel.OnWinDuel) && m.GetParameters().Length == 6);
                PatchTyped(onWinDuel, "E4 BattleActionModel.OnWinDuel", nameof(E4OnWinDuelPostfix));
            }

            if (SevenV2Config.EnableE5)
            {
                PatchE5Resist(typeof(BattleUnitModel));
                var part = typeof(BattleUnitModel).Assembly.GetType("BattleUnitModel_Abnormality_Part");
                if (part is not null) PatchE5Resist(part);
                else SevenBattleV2.Trace("[init][E5] BattleUnitModel_Abnormality_Part type not found (base getter still patched)");
            }

            var flags = $"e3={SevenV2Config.EnableE3} e4={SevenV2Config.EnableE4} e5={SevenV2Config.EnableE5}";
            SevenBattleV2.Trace($"[init] W3 hooks installed mode={mode} {flags}");
            SevenSynergyV2Plugin.Log2.LogInfo($"[SevenW3] W3 hooks installed mode={mode} {flags}");
        }
        catch (Exception e)
        {
            SevenSynergyV2Plugin.Log2.LogWarning("[SevenW3] hook install failed: " + e);
            SevenBattleV2.Trace("[init][W3] hook install EX: " + e);
        }
    }

    private static void PatchTyped(MethodInfo method, string label, string postfixName)
    {
        try
        {
            if (method is null)
            {
                SevenSynergyV2Plugin.Log2.LogWarning("[SevenW3] method missing: " + label);
                SevenBattleV2.Trace("[init][W3] method missing: " + label);
                return;
            }
            var postfix = new HarmonyMethod(typeof(SevenW3Battle).GetMethod(postfixName, BindingFlags.NonPublic | BindingFlags.Static));
            _harmony.Patch(method, postfix: postfix);
            SevenSynergyV2Plugin.Log2.LogInfo("[SevenW3] patched " + label);
            SevenBattleV2.Trace("[init][W3] patched " + label);
        }
        catch (Exception e)
        {
            SevenSynergyV2Plugin.Log2.LogWarning($"[SevenW3] patch {label} failed: {e.Message}");
            SevenBattleV2.Trace($"[init][W3] patch {label} failed: {e}");
        }
    }

    private static void PatchE5Resist(Type unitType)
    {
        var m = AccessTools.Method(unitType, "GetAtkResistValueByType", new[] { typeof(ATK_BEHAVIOUR), typeof(bool) });
        PatchTyped(m, "E5 " + unitType.Name + ".GetAtkResistValueByType", nameof(E5AtkResistValueByTypePostfix));
    }

    // ---------------- E3 ----------------

    private static bool IsE3Skill(SkillModel skill)
    {
        if (skill is null) return false;
        try
        {
            if (skill.IsEgoSkill()) return false;
            return skill.IsAttack() || skill.IsAttackOrCounter() || skill.IsDefense();
        }
        catch (Exception e) { SevenBattleV2.LogError("IsE3Skill", e); return false; }
    }

    private static void E3CoinScaleAdderPostfix(SkillModel __instance, BattleActionModel action, CoinModel coin, BattleActionModel oppoActionOrNull, ref int __result)
    {
        try
        {
            if (!SevenBattleV2.IsSchemaCraftBattle()) return;
            if (!IsE3Skill(__instance)) return;
            var giver = action is null ? null : action.Model;
            if (!SevenBattleV2.IsLiveSeven(giver)) return;
            int sevenCount = SevenBattleV2.CountLiveSevenPlayers();
            if (sevenCount < Tier2Count) return;

            int old = __result;
            __result = old + CoinPowerBonus;
            _e3CoinHits++;
            if (_e3CoinHits <= 30 || _e3CoinHits % 25 == 0)
            {
                var msg = $"[E3] COIN +{CoinPowerBonus} hit={_e3CoinHits} giverInst={giver.InstanceID} giverUnit={SevenBattleV2.UnitId(giver)} sevenCount={sevenCount} baseAdder={old} newAdder={__result} ego={__instance.IsEgoSkill()} attack={__instance.IsAttack()} attackOrCounter={__instance.IsAttackOrCounter()} defense={__instance.IsDefense()}";
                SevenBattleV2.Trace(msg);
                SevenSynergyV2Plugin.Log2.LogInfo("[SevenW3] " + msg);
            }
        }
        catch (Exception e) { SevenBattleV2.LogError("E3CoinScaleAdderPostfix", e); }
    }

    private static void E3AttackDmgMultiplierPostfix(SkillModel __instance, BattleActionModel action, CoinModel coin, BattleUnitModel target, bool isWinDuel, bool isCritical, ref float __result)
    {
        try
        {
            if (!SevenBattleV2.IsSchemaCraftBattle()) return;
            if (!IsE3Skill(__instance)) return;
            var giver = action is null ? null : action.Model;
            if (!SevenBattleV2.IsLiveSeven(giver)) return;
            int sevenCount = SevenBattleV2.CountLiveSevenPlayers();
            if (sevenCount < Tier2Count) return;

            // SkillModel/BattleUnitModel damage-multiplier methods return the additive bonus fraction
            // (0 = no bonus, caller forms 1 + sum). Observed base 0.0000 in the first E3 run, so a
            // multiplicative postfix was a no-op; add +0.20 instead for the approved +20% skill damage.
            float old = __result;
            __result = old + SkillDamageBonus;
            _e3DamageHits++;
            if (_e3DamageHits <= 30 || _e3DamageHits % 25 == 0)
            {
                var msg = $"[E3] DMG +0.20 hit={_e3DamageHits} giverInst={giver.InstanceID} giverUnit={SevenBattleV2.UnitId(giver)} sevenCount={sevenCount} targetUnit={SevenBattleV2.UnitId(target)} baseBonus={old:F4} newBonus={__result:F4} delta={(__result - old):F4} isCritical={isCritical}";
                SevenBattleV2.Trace(msg);
                SevenSynergyV2Plugin.Log2.LogInfo("[SevenW3] " + msg);
            }
        }
        catch (Exception e) { SevenBattleV2.LogError("E3AttackDmgMultiplierPostfix", e); }
    }

    // ---------------- E4 ----------------

    private static void E4StageStartPostfix(BattleObjectManager __instance, BATTLE_EVENT_TIMING timing)
    {
        try
        {
            E4Seen.Clear();
            _e4DuplicateSkips = 0;
            SevenBattleV2.Trace($"[E4] stageStart reset per-skill dedup map timing={timing}");
        }
        catch (Exception e) { SevenBattleV2.LogError("E4StageStartPostfix", e); }
    }

    /// <summary>
    /// Revised approved trigger: only when the Seven action WINS a clash, apply 3 DefenseDown stacks to the
    /// opponent of that clash. opponentAction.Model is the current phase/target (so phase 2 is not missed).
    /// </summary>
    private static void E4OnWinDuelPostfix(BattleActionModel __instance, BattleActionModel opponentAction, int parryingCount, int remainedOwenrCoin, int remainedOpponentCoin, BATTLE_EVENT_TIMING timing)
    {
        try
        {
            if (!SevenBattleV2.IsSchemaCraftBattle()) return;
            if (__instance is null || opponentAction is null || opponentAction.Model is null) return;
            var giver = __instance.Model;
            if (!SevenBattleV2.IsLiveSeven(giver)) return;
            int sevenCount = SevenBattleV2.CountLiveSevenPlayers();
            if (sevenCount < Tier2Count) return;

            var target = opponentAction.Model;
            int actionId = __instance.ActionInstanceID;
            int targetId = target.InstanceID;
            if (_e4Applied + _e4DuplicateSkips <= 20)
            {
                SevenBattleV2.Trace($"[E4] CLASH-WIN actionId={actionId} giverInst={giver.InstanceID} giverUnit={SevenBattleV2.UnitId(giver)} sevenCount={sevenCount} opponentInst={targetId} opponentUnit={SevenBattleV2.UnitId(target)} parryingCount={parryingCount} remainingGiverCoin={remainedOwenrCoin} remainingOpponentCoin={remainedOpponentCoin} timing={timing}({(int)timing})");
            }
            if (!E4Seen.TryGetValue(actionId, out var targets))
            {
                targets = new HashSet<int>();
                E4Seen[actionId] = targets;
            }
            if (!targets.Add(targetId))
            {
                _e4DuplicateSkips++;
                if (_e4DuplicateSkips <= 12 || _e4DuplicateSkips % 50 == 0)
                {
                    var dup = $"[E4] SKIP duplicate clash-win actionId={actionId} giverUnit={SevenBattleV2.UnitId(giver)} targetInst={targetId} targetUnit={SevenBattleV2.UnitId(target)} (target already received E4 from this action) skips={_e4DuplicateSkips}";
                    SevenBattleV2.Trace(dup);
                }
                return;
            }

            bool ok = target.TryAddBuff_NonGiver(
                BUFF_UNIQUE_KEYWORD.DefenseDown,
                DefenseDownStacks,
                DefenseDownTurn,
                0,
                ABILITY_SOURCE_TYPE.PASSIVE,
                timing,
                __instance,
                out BUFF_UNIQUE_KEYWORD addedKeyword,
                out int addedStack,
                out int addedTurn);
            _e4Applied++;
            var msg = $"[E4] CLASH-WIN APPLY actionId={actionId} giverInst={giver.InstanceID} giverUnit={SevenBattleV2.UnitId(giver)} sevenCount={sevenCount} targetInst={targetId} targetUnit={SevenBattleV2.UnitId(target)} parryingCount={parryingCount} timing={timing}({(int)timing}) requestedStacks={DefenseDownStacks} requestedTurn={DefenseDownTurn} ok={ok} addedKeyword={addedKeyword} addedStack={addedStack} addedTurn={addedTurn}";
            SevenBattleV2.Trace(msg);
            SevenSynergyV2Plugin.Log2.LogInfo("[SevenW3] " + msg);
        }
        catch (Exception e) { SevenBattleV2.LogError("E4OnSucceedAttackPostfix", e); }
    }

    // ---------------- E5 ----------------

    private static void E5AtkResistValueByTypePostfix(BattleUnitModel __instance, ATK_BEHAVIOUR type, bool checkBreak, ref float __result)
    {
        try
        {
            if ((int)type > 2) return; // SLASH=0, PENETRATE=1, HIT=2 only
            if (__instance is null) return;
            if (!SevenBattleV2.IsSchemaCraftBattle()) return;
            if (!__instance.HasBuff(BUFF_UNIQUE_KEYWORD.WeaknessAnalysis)) return;
            int sevenCount = SevenBattleV2.CountLiveSevenPlayers();
            if (sevenCount < Tier2Count) return;

            float old = __result;
            __result = 2.0f;
            _e5Hits++;
            if (_e5Hits <= 40 || _e5Hits % 30 == 0)
            {
                var msg = $"[E5] RESIST type={type}({(int)type}) targetInst={__instance.InstanceID} targetUnit={SevenBattleV2.UnitId(__instance)} sevenCount={sevenCount} oldValue={old:F4} newValue={__result:F4} checkBreak={checkBreak} hasWeaknessAnalysis=True";
                SevenBattleV2.Trace(msg);
                SevenSynergyV2Plugin.Log2.LogInfo("[SevenW3] " + msg);
            }
        }
        catch (Exception e) { SevenBattleV2.LogError("E5AtkResistValueByTypePostfix", e); }
    }
}
