#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using LimtoSchemaCraft.Game;
using LimtoSchemaCraft.Static;
using LimtoSchemaCraft.Wire;

namespace LimtoSchemaCraft.Gen;

/// <summary>
/// 官图**段块拼接**：把官方地图按段切成块，按位置锁定重组。
///
/// <para>为什么需要它：社区版自带的地图生成器是"统计等价"（分布像官服但不是原图）。
/// 我们自研版验证过另一条路——直接复用官图段块，布局 100% 原样：
/// 段内连边/房型/敌人集/精英效果/卡包等级/事件房位置全部来自官图，
/// 跨段只做"Boss 与下一段入口正交相邻"的拼接。</para>
///
/// <para>块文件由 <c>tools/extract_section_blocks.py</c> 生成，放在
/// <c>{LIMTO_DATA_DIR}/blocks/segN/*.json</c>（或 <c>LIMTO_BLOCK_DIR</c>）。</para>
///
/// <para>开关：<c>LIMTO_MAP_MODE=splice</c>（默认，有块时）/ <c>generate</c>（强制生成器）。</para>
/// </summary>
public sealed class BlockSplicer
{
    private sealed class BlockRoom
    {
        public int dx { get; set; }
        public int dy { get; set; }
        public string type { get; set; } = LimtoRoomType.Normal;
        public string? enemySetId { get; set; }
        public int? packGrade { get; set; }
        public List<WireEliteEffect>? eliteEffects { get; set; }
        public int? eventStage { get; set; }
    }

    private sealed class Block
    {
        public int section { get; set; }
        public List<BlockRoom> rooms { get; set; } = new();
        public List<List<int>> links { get; set; } = new();
        public int bossIndex { get; set; }
        public int entryIndex { get; set; }
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private readonly StaticBundle _tables;
    private readonly MapGenerator _generator;
    private readonly Dictionary<int, List<Block>> _bySection = new();

    public BlockSplicer(StaticBundle tables, MapGenerator generator, string? blocksDir = null)
    {
        _tables = tables;
        _generator = generator;
        Directory = ResolveDirectory(blocksDir);
        if (Directory is null) return;

        foreach (var segDir in System.IO.Directory.EnumerateDirectories(Directory, "seg*"))
        {
            if (!int.TryParse(Path.GetFileName(segDir).AsSpan(3), out var section)) continue;
            var list = new List<Block>();
            foreach (var file in System.IO.Directory.GetFiles(segDir, "*.json"))
            {
                try
                {
                    var block = JsonSerializer.Deserialize<Block>(File.ReadAllText(file), JsonOptions);
                    if (block is null || block.rooms.Count == 0) continue;
                    if (block.bossIndex < 0 || block.bossIndex >= block.rooms.Count) continue;
                    block.section = section;
                    list.Add(block);
                }
                catch
                {
                    // 单块损坏不影响其它块
                }
            }
            if (list.Count > 0) _bySection[section] = list;
        }
    }

    public string? Directory { get; }

    public int BlockCount => _bySection.Values.Sum(v => v.Count);

    public int ReadySections
    {
        get
        {
            var n = 0;
            while (_bySection.ContainsKey(n + 1)) n++;
            return n;
        }
    }

    public bool Available => ReadySections >= 5;

    /// <summary>尝试拼一张 5 段地图；失败返回 null（调用方回退生成器）。</summary>
    public RunMap? TryBuild(Rng rng, int sections = 5)
    {
        if (ReadySections < sections) return null;

        for (var attempt = 0; attempt < 3000; attempt++)
        {
            var picked = new List<Block>(sections);
            for (var s = 1; s <= sections; s++)
            {
                var pool = _bySection[s];
                picked.Add(pool[rng.NextInt(pool.Count)]);
            }

            var map = Build(rng, picked);
            if (map is not null && Validate(map, sections)) return map;
        }
        return null;
    }

    private RunMap? Build(Rng rng, List<Block> blocks)
    {
        var offsets = new (int ox, int oy)[blocks.Count];
        var occupied = new HashSet<(int x, int y)>();

        for (var i = 0; i < blocks.Count; i++)
        {
            var block = blocks[i];
            if (i == 0)
            {
                offsets[i] = (0, 0);
            }
            else
            {
                var prev = blocks[i - 1];
                var prevBoss = prev.rooms[Math.Clamp(prev.bossIndex, 0, prev.rooms.Count - 1)];
                var bossX = prevBoss.dx + offsets[i - 1].ox;
                var bossY = prevBoss.dy + offsets[i - 1].oy;
                var entry = block.rooms[Math.Clamp(block.entryIndex, 0, block.rooms.Count - 1)];

                long bestCost = long.MaxValue;
                (int ox, int oy) best = (0, 0);
                var found = false;
                foreach (var want in new[] { (1, 0), (0, 1), (0, -1), (-1, 0) })
                {
                    var ox = bossX + want.Item1 - entry.dx;
                    var oy = bossY + want.Item2 - entry.dy;
                    if (block.rooms.Any(r => occupied.Contains((r.dx + ox, r.dy + oy)))) continue;

                    var cost = BoundingCost(block, ox, oy, occupied);
                    if (cost < bestCost)
                    {
                        bestCost = cost;
                        best = (ox, oy);
                        found = true;
                    }
                }
                if (!found)
                {
                    if (Environment.GetEnvironmentVariable("LIMTO_DEBUG_SPLICE") == "1")
                        Console.WriteLine($"[splice] block {i} placement failed (boss {bossX},{bossY})");
                    return null;
                }
                offsets[i] = best;
            }

            foreach (var room in block.rooms)
                occupied.Add((room.dx + offsets[i].ox, room.dy + offsets[i].oy));
        }

        var map = new RunMap();
        var baseId = new int[blocks.Count];
        var nextId = 0;

        for (var i = 0; i < blocks.Count; i++)
        {
            var block = blocks[i];
            baseId[i] = nextId;

            foreach (var room in block.rooms)
            {
                map.rooms.Add(new RunRoom
                {
                    id = nextId++,
                    section = i + 1,
                    x = room.dx + offsets[i].ox,
                    y = room.dy + offsets[i].oy,
                    type = room.type,
                    enemySetId = room.enemySetId,
                    packGrade = room.packGrade,
                    eliteEffects = room.eliteEffects,
                    eventStage = room.eventStage,
                });
            }

            foreach (var link in block.links)
            {
                if (link.Count < 2) continue;
                var a = link[0];
                var b = link[1];
                if (a < 0 || a >= block.rooms.Count || b < 0 || b >= block.rooms.Count) continue;
                map.links.Add(new RunLink { a = baseId[i] + a, b = baseId[i] + b });
            }

            map.sectionBossRoomIds.Add(baseId[i] + Math.Clamp(block.bossIndex, 0, block.rooms.Count - 1));
        }

        // 跨段：上一段 Boss → 本段 entryIndex（拼接时已保证正交相邻）
        for (var i = 1; i < blocks.Count; i++)
        {
            var prevBossId = baseId[i - 1] + Math.Clamp(blocks[i - 1].bossIndex, 0, blocks[i - 1].rooms.Count - 1);
            var entryId = baseId[i] + Math.Clamp(blocks[i].entryIndex, 0, blocks[i].rooms.Count - 1);
            map.links.Add(new RunLink { a = prevBossId, b = entryId });
        }

        // 全局归一化到 (0,0)
        var minX = map.rooms.Min(r => r.x);
        var minY = map.rooms.Min(r => r.y);
        foreach (var room in map.rooms)
        {
            room.x -= minX;
            room.y -= minY;
        }

        map.startRoomId = map.rooms.First(r => r.type == LimtoRoomType.Start).id;

        // 最终 Boss：默认 Boss 的 key/enemySet（段块本身已带 enemySetId）
        var finalBossId = map.sectionBossRoomIds[^1];
        var finalBoss = map.Room(finalBossId);
        var defaultBoss = _tables.DefaultFinalBoss();
        if (finalBoss is not null && defaultBoss is not null)
        {
            finalBoss.bossKey = defaultBoss.key;
            finalBoss.enemySetId ??= defaultBoss.enemySetId;
        }

        // 段内深度 + 段区域
        for (var s = 1; s <= blocks.Count; s++)
        {
            var rooms = map.rooms.Where(r => r.section == s).ToList();
            var entryId = baseId[s - 1] + Math.Clamp(blocks[s - 1].entryIndex, 0, blocks[s - 1].rooms.Count - 1);
            var dist = DistancesWithin(map, rooms, entryId);
            foreach (var room in rooms)
                room.depth = dist.TryGetValue(room.id, out var d) ? d : 0;

            map.sectionAreas.Add(new RunSectionArea
            {
                x = rooms.Min(r => r.x),
                y = rooms.Min(r => r.y),
                width = rooms.Max(r => r.x) - rooms.Min(r => r.x) + 1,
                height = rooms.Max(r => r.y) - rooms.Min(r => r.y) + 1,
                concept = null,
            });
        }

        _generator.FillRoomPacks(map, rng);
        return map;
    }

    private static Dictionary<int, int> DistancesWithin(RunMap map, List<RunRoom> rooms, int from)
    {
        var ids = rooms.Select(r => r.id).ToHashSet();
        var dist = new Dictionary<int, int> { [from] = 0 };
        if (!ids.Contains(from)) return dist;
        var queue = new Queue<int>();
        queue.Enqueue(from);
        while (queue.Count > 0)
        {
            var cur = queue.Dequeue();
            foreach (var next in map.Neighbours(cur))
            {
                if (!ids.Contains(next) || dist.ContainsKey(next)) continue;
                dist[next] = dist[cur] + 1;
                queue.Enqueue(next);
            }
        }
        return dist;
    }

    private static bool Validate(RunMap map, int sections)
    {
        if (map.rooms.Count == 0) return false;
        for (var s = 1; s <= sections; s++)
        {
            var rooms = map.rooms.Where(r => r.section == s).ToList();
            if (rooms.Count == 0) return false;
            if (rooms.Count(r => r.type == LimtoRoomType.Rest) != 1)
            {
                if (Environment.GetEnvironmentVariable("LIMTO_DEBUG_SPLICE") == "1")
                    Console.WriteLine($"[splice] validate sec{s}: REST count = {rooms.Count(r => r.type == LimtoRoomType.Rest)}");
                return false;
            }
            var bossId = map.sectionBossRoomIds[s - 1];
            var boss = map.Room(bossId);
            if (boss is null) return false;

            var rest = rooms.FirstOrDefault(r => r.type == LimtoRoomType.Rest);
            if (rest is null || !map.Neighbours(bossId).Contains(rest.id)) return false;

            if (s < sections)
            {
                // 入口 = 本段 Boss 连出去的那一间（entryIndex 可能在块中部，不能取最小 id）
                var nextEntry = map.Neighbours(bossId)
                    .Select(map.Room)
                    .FirstOrDefault(r => r is not null && r.section == s + 1);
                if (nextEntry is null) return false;
                if (Math.Abs(boss.x - nextEntry.x) + Math.Abs(boss.y - nextEntry.y) != 1)
                {
                    if (Environment.GetEnvironmentVariable("LIMTO_DEBUG_SPLICE") == "1")
                        Console.WriteLine($"[splice] validate sec{s}: cross d={Math.Abs(boss.x - nextEntry.x) + Math.Abs(boss.y - nextEntry.y)}");
                    return false;
                }
            }
        }
        if (map.rooms.Count(r => r.type == LimtoRoomType.Start) != 1) return false;
        return true;
    }

    private static long BoundingCost(Block block, int ox, int oy, HashSet<(int x, int y)> occupied)
    {
        int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        if (occupied.Count > 0)
        {
            foreach (var (x, y) in occupied)
            {
                if (x < minX) minX = x;
                if (y < minY) minY = y;
                if (x > maxX) maxX = x;
                if (y > maxY) maxY = y;
            }
        }
        foreach (var room in block.rooms)
        {
            var x = room.dx + ox;
            var y = room.dy + oy;
            if (x < minX) minX = x;
            if (y < minY) minY = y;
            if (x > maxX) maxX = x;
            if (y > maxY) maxY = y;
        }
        var w = (long)maxX - minX + 1;
        var h = (long)maxY - minY + 1;
        if (w > 22 || h > 12) return long.MaxValue;
        return w * h * 2 + h * 3;
    }

    private static string? ResolveDirectory(string? explicitDir)
    {
        if (!string.IsNullOrWhiteSpace(explicitDir) && System.IO.Directory.Exists(explicitDir))
            return explicitDir;

        foreach (var candidate in new[]
                 {
                     Environment.GetEnvironmentVariable("LIMTO_BLOCK_DIR"),
                     Combine(Environment.GetEnvironmentVariable("LIMTO_DATA_DIR"), "blocks"),
                     Combine(AppContext.BaseDirectory, "data", "limto", "blocks"),
                     Combine(AppContext.BaseDirectory, "blocks"),
                 })
        {
            if (!string.IsNullOrWhiteSpace(candidate) && System.IO.Directory.Exists(candidate))
                return candidate;
        }
        return null;
    }

    private static string? Combine(string? root, params string[] parts)
        => string.IsNullOrWhiteSpace(root) ? null : Path.Combine(new[] { root }.Concat(parts).ToArray());
}
