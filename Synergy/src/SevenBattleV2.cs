using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace LimtoSevenSynergyV2;

/// <summary>
/// W2-v2 combat hooks. Strongly typed against the generated Assembly-CSharp interop; no object[] __args.
/// Mode selects which patch groups are installed (disabled groups install nothing).
///   e1: BattleObjectManager.OnStageStart_Model / OnRoundStart_Model_After_Event
///   e2: SkillModel.GetGiveBuffStackAdder / GetGiveBuffTurnAdder only
/// </summary>
internal static class SevenBattleV2
{
    private const int Addition = 2;
    private const int Rupture = 41;      // BUFF_UNIQUE_KEYWORD.Burst (EN Rupture)
    private const int Weakness = 162;    // BUFF_UNIQUE_KEYWORD.WeaknessAnalysis

    private static Harmony _harmony;
    private static readonly System.Random Rng = new(unchecked((int)DateTime.UtcNow.Ticks));
    private static readonly object TraceGate = new();
    private static bool _skipFirstRoundStartAfterStage;
    private static bool _schemaBattleActive;
    private static DateTime _lastRoundHandledUtc = DateTime.MinValue;
    private const double SameRoundDedupWindowMs = 900.0;
    private static int _battleSeq;
    private static int _traceSeq;
    private static int _e2StackHits;
    private static int _e2TurnHits;
    private static string _lastError;
    private static bool _launcherTypeResolved;
    private static PropertyInfo _pendingProperty;
    private static FieldInfo _pendingField;
    private static FieldInfo _runField;

    internal static string TracePath
    {
        get
        {
            try { return Path.Combine(BepInEx.Paths.BepInExRootPath, "seven-w2v2-trace.log"); }
            catch { return "seven-w2v2-trace.log"; }
        }
    }

    internal static void Install(string mode)
    {
        try
        {
            lock (TraceGate)
            {
                File.AppendAllText(TracePath,
                    $"# --- LimtoSevenSynergyV2 W2-v2 trace process started {DateTimeOffset.Now:o} pid={Environment.ProcessId} mode={mode} ---\r\n");
            }

            if (!SevenV2Config.EnableE1 && !SevenV2Config.EnableE2)
            {
                // W3-only modes are handled by SevenW3Battle; all-off still logs from Plugin.Load.
                return;
            }

            _harmony = new Harmony(SevenSynergyV2Plugin.Guid + "." + mode);

            if (SevenV2Config.EnableE1)
            {
                PatchTyped(
                    AccessTools.Method(typeof(BattleObjectManager), nameof(BattleObjectManager.OnStageStart_Model), new[] { typeof(BATTLE_EVENT_TIMING) }),
                    "BattleObjectManager.OnStageStart_Model", nameof(StageStartPostfix));
                PatchTyped(
                    AccessTools.Method(typeof(BattleObjectManager), nameof(BattleObjectManager.OnRoundStart_Model_Before), new[] { typeof(BATTLE_EVENT_TIMING) }),
                    "BattleObjectManager.OnRoundStart_Model_Before", nameof(RoundStartBeforePostfix));
                PatchTyped(
                    AccessTools.Method(typeof(BattleObjectManager), nameof(BattleObjectManager.OnRoundStart_Model_After_Event), new[] { typeof(BATTLE_EVENT_TIMING) }),
                    "BattleObjectManager.OnRoundStart_Model_After_Event", nameof(RoundStartAfterEventPostfix));
                PatchTyped(
                    AccessTools.Method(typeof(BattleUnitModel), nameof(BattleUnitModel.OnRoundStart_After_Event), new[] { typeof(BATTLE_EVENT_TIMING) }),
                    "BattleUnitModel.OnRoundStart_After_Event", nameof(UnitRoundStartAfterEventPostfix));
            }

            if (SevenV2Config.EnableE2)
            {
                PatchTyped(
                    AccessTools.Method(typeof(SkillModel), nameof(SkillModel.GetGiveBuffStackAdder), new[]
                    {
                        typeof(BattleActionModel), typeof(CoinModel), typeof(BattleUnitModel), typeof(BUFF_UNIQUE_KEYWORD), typeof(int)
                    }),
                    "SkillModel.GetGiveBuffStackAdder", nameof(GiveBuffStackAdderPostfix));
                PatchTyped(
                    AccessTools.Method(typeof(SkillModel), nameof(SkillModel.GetGiveBuffTurnAdder), new[]
                    {
                        typeof(BattleActionModel), typeof(BattleUnitModel), typeof(BUFF_UNIQUE_KEYWORD), typeof(int)
                    }),
                    "SkillModel.GetGiveBuffTurnAdder", nameof(GiveBuffTurnAdderPostfix));
            }

            Trace($"[init] W2-v2 hooks installed mode={mode} e1={SevenV2Config.EnableE1} e2={SevenV2Config.EnableE2}");
            SevenSynergyV2Plugin.Log2.LogInfo($"[SevenV2] W2-v2 hooks installed mode={mode} e1={SevenV2Config.EnableE1} e2={SevenV2Config.EnableE2}");
        }
        catch (Exception e)
        {
            SevenSynergyV2Plugin.Log2.LogWarning("[SevenV2] hook install failed: " + e);
            Trace("[init] hook install EX: " + e);
        }
    }

    private static void PatchTyped(MethodInfo method, string label, string postfixName)
    {
        try
        {
            if (method is null)
            {
                SevenSynergyV2Plugin.Log2.LogWarning("[SevenV2] method missing: " + label);
                Trace("[init] method missing: " + label);
                return;
            }
            var postfix = new HarmonyMethod(typeof(SevenBattleV2).GetMethod(postfixName, BindingFlags.NonPublic | BindingFlags.Static));
            _harmony.Patch(method, postfix: postfix);
            SevenSynergyV2Plugin.Log2.LogInfo("[SevenV2] patched " + label);
            Trace("[init] patched " + label);
        }
        catch (Exception e)
        {
            SevenSynergyV2Plugin.Log2.LogWarning($"[SevenV2] patch {label} failed: {e.Message}");
            Trace($"[init] patch {label} failed: {e}");
        }
    }

    // ---------------- shared typed helpers ----------------

    internal static bool IsSchemaCraftBattle()
    {
        // The Schemacraft launcher type is not exposed in the trimmed Assembly-CSharp interop surface,
        // so read its simple static IsPending property via reflection (no game-method invocation).
        try
        {
            if (!_launcherTypeResolved)
            {
                _launcherTypeResolved = true;
                var t = SevenV2Probe.FindType("LimtoBattleLauncher");
                if (t is not null)
                {
                    _pendingProperty = t.GetProperty("IsPending", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    _pendingField = t.GetField("_pending", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    _runField = t.GetField("_run", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                }
            }
            if (_pendingProperty is not null && Convert.ToBoolean(_pendingProperty.GetValue(null))) return true;
            if (_pendingField is not null && Convert.ToBoolean(_pendingField.GetValue(null))) return true;
            return _runField is not null && _runField.GetValue(null) is not null;
        }
        catch (Exception e) { LogError("IsSchemaCraftBattle", e); return false; }
    }

    internal static bool IsLiveSeven(BattleUnitModel unit)
    {
        if (unit is null) return false;
        try { return unit.IsAliveOnBattleField() && unit.IncludedInAssociation(UNIT_KEYWORD.SEVEN); }
        catch (Exception e) { LogError("IsLiveSeven", e); return false; }
    }

    internal static int CountLiveSevenPlayers()
    {
        try
        {
            var bom = BattleObjectManager.Instance;
            if (bom is null) return 0;
            var units = bom.GetModelList(UNIT_FACTION.PLAYER, false);
            if (units is null) return 0;
            int count = 0;
            foreach (var unit in units) if (IsLiveSeven(unit)) count++;
            return count;
        }
        catch (Exception e) { LogError("CountLiveSevenPlayers", e); return 0; }
    }

    private static List<BattleUnitModel> LivingEnemies()
    {
        var result = new List<BattleUnitModel>();
        var seen = new HashSet<int>();
        try
        {
            var bom = BattleObjectManager.Instance;
            if (bom is null) return result;
            var units = bom.GetModelList(UNIT_FACTION.ENEMY, false);
            if (units is null) return result;
            foreach (var unit in units)
            {
                if (unit is null) continue;
                // Approved 2026-12-18 clarification: for a multi-part abnormality, E1 picks ONE random
                // living part rather than the shared main body. Raw enemy lists may contain either the
                // abnormality parent, its parts, or both; expand the parent and dedupe by instance ID.
                if (unit is BattleUnitModel_Abnormality abno)
                {
                    bool addedPart = false;
                    var parts = abno.GetAlivePartList(true);
                    if (parts is not null)
                    {
                        foreach (var part in parts)
                        {
                            if (part is null || !part.IsAliveOnBattleField()) continue;
                            if (seen.Add(part.InstanceID)) result.Add(part);
                            addedPart = true;
                        }
                    }
                    if (addedPart) continue;
                }
                if (unit.IsAliveOnBattleField() && seen.Add(unit.InstanceID)) result.Add(unit);
            }
        }
        catch (Exception e) { LogError("LivingEnemies", e); }
        return result;
    }

    internal static int UnitId(BattleUnitModel unit)
    {
        try { return unit is null ? -1 : unit.GetUnitID(); } catch { return -1; }
    }

    // ---------------- E1 typed hooks ----------------

    private static void StageStartPostfix(BattleObjectManager __instance, BATTLE_EVENT_TIMING timing)
    {
        try
        {
            _battleSeq++;
            _skipFirstRoundStartAfterStage = false;
            _lastRoundHandledUtc = DateTime.MinValue;
            var schema = IsSchemaCraftBattle();
            Trace($"[battle #{_battleSeq}] E1 stageStart timing={timing}({(int)timing}) schemacraft={schema}");
            _schemaBattleActive = schema;
            if (!schema) return;
            int count = CountLiveSevenPlayers();
            SevenV2Probe.LastCount = count;
            Trace($"[battle #{_battleSeq}] E1 stageStart sevenCount={count}");
            if (count < 2) return;
            if (ApplyWeakness(count, "stageStart", timing)) _skipFirstRoundStartAfterStage = true;
        }
        catch (Exception e) { LogError("StageStartPostfix", e); }
    }

    private static void RoundStartBeforePostfix(BattleObjectManager __instance, BATTLE_EVENT_TIMING timing)
    {
        HandleRoundStart("Model_Before", timing);
    }

    private static void RoundStartAfterEventPostfix(BattleObjectManager __instance, BATTLE_EVENT_TIMING timing)
    {
        HandleRoundStart("After_Event", timing);
    }

    /// <summary>
    /// v2.2 evidence: BattleObjectManager's two round callbacks were invoked only for the opening round (TURN 1),
    /// never for TURN 2..5. The per-unit round-start dispatcher is the candidate that keeps firing every round.
    /// Restrict to live Seven player units; the first such callback applies once and the same-round dedup window
    /// suppresses the remaining Seven units for that turn.
    /// </summary>
    private static void UnitRoundStartAfterEventPostfix(BattleUnitModel __instance, BATTLE_EVENT_TIMING timing)
    {
        try
        {
            if (!_schemaBattleActive && !IsSchemaCraftBattle()) return;
            if (!IsLiveSeven(__instance)) return;
            HandleRoundStart("Unit(" + UnitId(__instance) + ")", timing);
        }
        catch (Exception e) { LogError("UnitRoundStartAfterEventPostfix", e); }
    }

    /// <summary>
    /// v2.1 evidence: the original After_Event-only hook produced only the initial roundStart in a TURN5 run.
    /// v2.2 observes both the early and post-event callbacks for every round, using a session flag captured at
    /// stageStart and a short same-round dedup window so exactly one application happens per turn.
    /// </summary>
    private static void HandleRoundStart(string source, BATTLE_EVENT_TIMING timing)
    {
        try
        {
            bool schemaNow = IsSchemaCraftBattle();
            var now = DateTime.UtcNow;
            double since = (now - _lastRoundHandledUtc).TotalMilliseconds;
            Trace($"[battle #{_battleSeq}] E1 roundStart ENTER source={source} timing={timing}({(int)timing}) schemaNow={schemaNow} schemaActive={_schemaBattleActive} sinceLastHandledMs={since:F0}");
            if (!schemaNow && !_schemaBattleActive) return;
            if (_skipFirstRoundStartAfterStage)
            {
                _skipFirstRoundStartAfterStage = false;
                _lastRoundHandledUtc = now;
                Trace($"[battle #{_battleSeq}] E1 roundStart source={source} SKIPPED (turn 1 already received the stageStart application)");
                return;
            }
            if (since >= 0 && since < SameRoundDedupWindowMs)
            {
                Trace($"[battle #{_battleSeq}] E1 roundStart source={source} DUPLICATE within same turn ({since:F0} ms) -> skipped");
                return;
            }
            int count = CountLiveSevenPlayers();
            SevenV2Probe.LastCount = count;
            if (count < 2)
            {
                _lastRoundHandledUtc = now;
                Trace($"[battle #{_battleSeq}] E1 roundStart source={source} gate closed sevenCount={count}");
                return;
            }
            bool ok = ApplyWeakness(count, "roundStart/" + source, timing);
            _lastRoundHandledUtc = now;
            Trace($"[battle #{_battleSeq}] E1 roundStart source={source} handled applied={ok}");
        }
        catch (Exception e) { LogError("HandleRoundStart/" + source, e); }
    }

    private static bool ApplyWeakness(int sevenCount, string phase, BATTLE_EVENT_TIMING timing)
    {
        try
        {
            var enemies = LivingEnemies();
            if (enemies.Count == 0)
            {
                Trace($"[E1] {phase} no living enemies; not applied");
                return false;
            }
            int pick = Rng.Next(enemies.Count);
            var target = enemies[pick];
            int activeRound = 0;
            const int stack = 1;
            const int turn = 1;
            bool ok = target.TryAddBuff_NonGiver(
                BUFF_UNIQUE_KEYWORD.WeaknessAnalysis,
                stack,
                turn,
                activeRound,
                ABILITY_SOURCE_TYPE.PASSIVE,
                timing,
                null,
                out BUFF_UNIQUE_KEYWORD addedKeyword,
                out int addedStack,
                out int addedTurn);
            var msg = $"[E1] phase={phase} sevenCount={sevenCount} candidates={enemies.Count} pickedIndex={pick} targetInst={target.InstanceID} targetUnit={UnitId(target)} targetType={target.GetType().Name} stack={stack} turn={turn} activeRound={activeRound} source={ABILITY_SOURCE_TYPE.PASSIVE} timing={timing}({(int)timing}) ok={ok} addedKeyword={addedKeyword} addedStack={addedStack} addedTurn={addedTurn}";
            Trace(msg);
            SevenSynergyV2Plugin.Log2.LogInfo("[SevenV2] " + msg);
            return ok;
        }
        catch (Exception e) { LogError("ApplyWeakness", e); return false; }
    }

    // ---------------- E2 typed hooks (SkillModel only) ----------------

    private static void GiveBuffStackAdderPostfix(SkillModel __instance, BattleActionModel action, CoinModel coinOrNull, BattleUnitModel target, BUFF_UNIQUE_KEYWORD keyword, int stack, ref int __result)
    {
        try
        {
            if ((int)keyword != Rupture) return;
            bool schema = IsSchemaCraftBattle();
            int sevenCount = CountLiveSevenPlayers();
            var giver = action is null ? null : action.Model;
            bool giverSeven = IsLiveSeven(giver);
            int baseAdderBefore = __result;
            Trace($"[E2-CHECK] STACK skillHit giverInst={(giver is null ? -1 : giver.InstanceID)} giverUnit={UnitId(giver)} targetUnit={UnitId(target)} keyword={keyword}({(int)keyword}) incomingStack={stack} baseAdder={baseAdderBefore} schema={schema} liveSeven={sevenCount} giverSeven={giverSeven} actionNull={action is null}");
            if (!schema || sevenCount < 2 || !giverSeven) return;

            int oldAdder = __result;
            __result = oldAdder + Addition;
            _e2StackHits++;
            var msg = $"[E2] STACK +{Addition} hit={_e2StackHits} giverInst={giver.InstanceID} giverUnit={UnitId(giver)} targetUnit={UnitId(target)} keyword={keyword}({(int)keyword}) incomingStack={stack} baseAdder={oldAdder} newAdder={__result}";
            Trace(msg);
            SevenSynergyV2Plugin.Log2.LogInfo("[SevenV2] " + msg);
        }
        catch (Exception e) { LogError("GiveBuffStackAdderPostfix", e); }
    }

    private static void GiveBuffTurnAdderPostfix(SkillModel __instance, BattleActionModel action, BattleUnitModel target, BUFF_UNIQUE_KEYWORD keyword, int turn, ref int __result)
    {
        try
        {
            if ((int)keyword != Rupture) return;
            bool schema = IsSchemaCraftBattle();
            int sevenCount = CountLiveSevenPlayers();
            var giver = action is null ? null : action.Model;
            bool giverSeven = IsLiveSeven(giver);
            int baseAdderBefore = __result;
            Trace($"[E2-CHECK] TURN skillHit giverInst={(giver is null ? -1 : giver.InstanceID)} giverUnit={UnitId(giver)} targetUnit={UnitId(target)} keyword={keyword}({(int)keyword}) incomingTurn={turn} baseAdder={baseAdderBefore} schema={schema} liveSeven={sevenCount} giverSeven={giverSeven} actionNull={action is null}");
            if (!schema || sevenCount < 2 || !giverSeven) return;

            int oldAdder = __result;
            __result = oldAdder + Addition;
            _e2TurnHits++;
            var msg = $"[E2] TURN +{Addition} hit={_e2TurnHits} giverInst={giver.InstanceID} giverUnit={UnitId(giver)} targetUnit={UnitId(target)} keyword={keyword}({(int)keyword}) incomingTurn={turn} baseAdder={oldAdder} newAdder={__result}";
            Trace(msg);
            SevenSynergyV2Plugin.Log2.LogInfo("[SevenV2] " + msg);
        }
        catch (Exception e) { LogError("GiveBuffTurnAdderPostfix", e); }
    }

    // ---------------- diagnostics ----------------

    internal static void LogError(string where, Exception e)
    {
        var root = e.GetBaseException();
        var msg = $"[SevenV2] {where} EX {root.GetType().Name}: {root.Message}";
        if (_lastError == msg) return;
        _lastError = msg;
        try { SevenSynergyV2Plugin.Log2.LogWarning(msg); } catch { }
        Trace(msg);
    }

    internal static void Trace(string message)
    {
        try
        {
            lock (TraceGate)
            {
                _traceSeq++;
                File.AppendAllText(TracePath, $"{DateTimeOffset.Now:HH:mm:ss.fff} [{_traceSeq:D5}] {message}\r\n");
            }
        }
        catch { }
    }
}
