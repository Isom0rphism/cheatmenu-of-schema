using LimtoSchemaCraft.Static;
using LimtoSchemaCraft.Wire;

namespace LimtoSchemaCraft.Game;

/// <summary>Projects the persisted run onto the wire shapes. Kept separate from the engine
/// so the wire contract has exactly one implementation and the engine stays testable on
/// its own model.</summary>
public static class Projection
{
    public static WireMap Map(RunMap map) => new()
    {
        rooms = map.rooms.Select(r => new WireRoom
        {
            id = r.id,
            section = r.section,
            x = r.x,
            y = r.y,
            type = r.type,
            enemySetId = r.enemySetId,
            packGrade = r.packGrade,
        }).ToList(),
        links = map.links.Select(l => new WireRoomLink { a = l.a, b = l.b }).ToList(),
        startRoomId = map.startRoomId,
        sectionBossRoomIds = new List<int>(map.sectionBossRoomIds),
        sectionAreas = map.sectionAreas.Select(a => new WireSectionArea
        {
            x = a.x, y = a.y, width = a.width, height = a.height, concept = a.concept,
        }).ToList(),
    };

    public static WireVision Vision(RunState run)
    {
        var vision = new WireVision();
        if (run.map is null) return vision;

        // 作弊菜单「点亮全图」：仅扩大下发范围，不改移动/掷骰规则
        var source = Game.CheatState.FullVision
            ? run.map.rooms.Select(r => r.id)
            : run.revealedRoomIds;

        foreach (var roomId in source)
        {
            var room = run.map.Room(roomId);
            if (room is null) continue;
            vision.rooms.Add(new WireVisionRoom
            {
                roomId = room.id,
                // A revealed room exposes its full pack list (verified: vision entries are
                // either empty or all 6), which is what lets the client preview offers.
                packs = room.packs.Select(Clone).ToList(),
            });
        }
        return vision;
    }

    private static WireRoomPack Clone(WireRoomPack p) => new()
    {
        packId = p.packId, grade = p.grade,
        personalityCards = p.personalityCards, personalityKeep = p.personalityKeep,
        egoCards = p.egoCards, egoKeep = p.egoKeep,
    };

    public static WireRunStateView State(RunState run) => new()
    {
        clientSeed = run.clientSeed == 0 ? null : run.clientSeed,
        status = run.status,
        seq = run.seq,
        section = run.section,
        currentRoomId = run.currentRoomId,
        visitedRoomIds = new List<int>(run.visitedRoomIds),
        rollCountInSection = run.rollCountInSection,
        reserveRoll = run.reserveRoll,
        reserveRollUsedInSection = run.reserveRollUsedInSection,
        lastRoll = run.lastRoll,
        rerollChance = run.rerollChance,
        rerollCountInBattle = run.rerollCountInBattle,
        normalWinCount = run.normalWinCount,
        eliteWinCount = run.eliteWinCount,
        bossWinCount = run.bossWinCount,
        universalShard = run.universalShard,
        isAutoSelect = run.isAutoSelect,
        sinners = run.sinners,
        pending = run.pending,
        currentBattle = run.currentBattle,
        temptation = run.temptation,
        gifts = run.gifts,
        hardships = run.hardships,
        rollPenalties = run.rollPenalties,
        finalBossKey = run.finalBossKey,
        bossChoice = run.bossChoice,
        bossClearsAtStart = run.bossClearsAtStart,
        bossStageUnlocked = run.bossStageUnlocked,
        bossDeclined = run.bossDeclined,
        sectionBossOverrides = run.sectionBossOverrides,
        sectionSetPoolKey = run.sectionSetPoolKey,
        // Only the segment-set pools (LERUSE) put these on the wire, and always as a pair.
        sectionSetPoolSection = run.sectionSetPoolKey is null ? null : run.sectionSetPoolSection,
        sectionRerollChance = run.sectionRerollChance,
        stats = run.stats,
        startDate = run.startDate,
    };


    public static WireRunInfo RunInfo(RunState run) => new()
    {
        map = run.map is null ? null : Map(run.map),
        state = State(run),
        vision = Vision(run),
    };

    public static WireRecordData Record(RunRecord record) => new()
    {
        playCount = record.playCount,
        clearCount = record.clearCount,
        bestSection = record.bestSection,
    };

    public static WireStartPersonalitySelect StartSelect(StaticBundle tables) => new()
    {
        // 作弊菜单「取消手动配队限制」：经费 99、高费人格最多 4 个
        manualBudget = CheatState.UnlockManualTeam ? 99 : 6,
        manualMaxCount = 4,
        manualTopCost = 6,
        manualTopCostMaxCount = CheatState.UnlockManualTeam ? 4 : 1,
        autoBudget = 10,
        autoMaxCount = 4,
    };

    /// <summary>
    /// `autoSelectPreview`。官服 4/4 样本里 `personalityIds` 恒有 4 个（即使 decks 为空），
    /// 客户端用它们初始化编队界面；旧实现空账号返回空数组，编队界面因此拿不到可显示的队伍，
    /// "To Battle" 点击不生效（切到简报页走的是另一条渲染路径，所以能点）。
    /// decks 为空时这里给一组合法默认队伍（4 个不同罪人、总费用 ≤ autoBudget）。
    /// </summary>
    public static WireAutoSelectPreview Preview(RunRecord record, StaticBundle tables) => new()
    {
        personalityIds = record.decks.Count > 0
            ? record.decks[^1].personalityIds.ToList()
            : DefaultPreviewTeam(tables),
        decks = record.decks,
    };

    private static List<int> DefaultPreviewTeam(StaticBundle tables)
    {
        var budget = tables.Dials?.Scenario?.AutoFormationBudget ?? 10;
        var pool = (tables.Catalog?.personalityList ?? new List<PersonalityRow>())
            .OrderBy(p => p.cost)
            .ThenBy(p => p.personalityId);
        var result = new List<int>();
        var sinners = new HashSet<int>();
        var total = 0;
        foreach (var p in pool)
        {
            if (result.Count >= 4) break;
            var sinner = p.personalityId / 100;
            if (sinners.Contains(sinner)) continue;
            if (total + p.cost > budget) continue;
            result.Add(p.personalityId);
            sinners.Add(sinner);
            total += p.cost;
        }
        return result;
    }
}
