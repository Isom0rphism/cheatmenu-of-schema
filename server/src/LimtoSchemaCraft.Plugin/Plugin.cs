#if HAVE_HOST
using LimtoSchemaCraft.Game;
using LimtoSchemaCraft.Store;
using LimtoSchemaCraft.Static;
using LimtoSchemaCraft.Wire;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenLethe.Plugins;

namespace LimtoSchemaCraft.Plugin;

/// <summary>
/// The DLL plugin: registers the engine with the host container and maps the 15 Limtochess
/// endpoints. Every route is a NEW path (the host maps 94 static packets and none of them
/// are Limto), so this can never collide with a built-in endpoint.
/// </summary>
public sealed class LimtoSchemaCraftPlugin : IPlugin
{
    public string Id => "limto-schemacraft";

    public void ConfigureServices(IServiceCollection services, IConfiguration cfg)
    {
        var contentRoot = cfg["contentRoot"];
        if (string.IsNullOrWhiteSpace(contentRoot)) contentRoot = AppContext.BaseDirectory;

        var staticRoot = FirstExisting(
            Environment.GetEnvironmentVariable("STATIC_DATA_DIR"),
            cfg["StaticDataDir"],
            Path.Combine(contentRoot, "static"));
        var dataDir = FirstExisting(
            Environment.GetEnvironmentVariable("LIMTO_DATA_DIR"),
            Path.Combine(contentRoot, "data", "limto"));

        // 作弊菜单状态：随插件一起载入（持久化在 data/limto/cheat.json）
        LimtoSchemaCraft.Game.CheatState.Attach(dataDir);

        var tables = StaticBundle.Load(staticRoot);
        services.AddSingleton(tables);
        services.AddSingleton(new RunStore(dataDir));
        services.AddSingleton<IRewardSink, AccountRewardSink>();
        services.AddSingleton(sp => new LimtoEngine(
            sp.GetRequiredService<StaticBundle>(),
            sp.GetRequiredService<RunStore>(),
            sp.GetRequiredService<IRewardSink>()));
    }

    /// <summary>First candidate that exists, else the first non-empty one, else a non-null
    /// fallback so a missing directory degrades to a path instead of a crash.</summary>
    private static string FirstExisting(params string?[] candidates) =>
        candidates.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c) && Directory.Exists(c))
        ?? candidates.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c))
        ?? AppContext.BaseDirectory;

    private static readonly System.Text.Json.JsonSerializerOptions ProbeJsonOptions =
        new() { IncludeFields = true };

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        // ---- 作弊菜单控制面 ----
        app.MapGet("/_cheat", () =>
            Results.Json(LimtoSchemaCraft.Game.CheatState.Snapshot()));

        app.MapPost("/_cheat", async (HttpContext ctx) =>
        {
            using var reader = new StreamReader(ctx.Request.Body);
            string body = await reader.ReadToEndAsync();
            bool? unlock = null, random = null, vision = null, noHardship = null, noDistort = null;
            string? lang = null;
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(
                    string.IsNullOrWhiteSpace(body) ? "{}" : body);
                var r = doc.RootElement;
                bool? B(string k) => r.TryGetProperty(k, out var v) &&
                    (v.ValueKind == System.Text.Json.JsonValueKind.True ||
                     v.ValueKind == System.Text.Json.JsonValueKind.False)
                        ? v.GetBoolean() : (bool?)null;
                unlock = B("unlockManualTeam");
                random = B("fullRandomPacks");
                vision = B("fullVision");
                noHardship = B("disableHardship");
                noDistort = B("disableDistortion");
                if (r.TryGetProperty("language", out var l) &&
                    l.ValueKind == System.Text.Json.JsonValueKind.String)
                {
                    lang = l.GetString();
                }
            }
            catch
            {
                return Results.BadRequest(new { error = "invalid json" });
            }

            return Results.Json(LimtoSchemaCraft.Game.CheatState.Set(
                unlock, random, vision, noHardship, noDistort, lang));
        });

        // ---- 探针（P0/S0 调试；不参与正常流程） ----
        app.MapGet("/_probe/catalog", () =>
        {
            var root = Environment.GetEnvironmentVariable("STATIC_DATA_DIR");
            if (string.IsNullOrWhiteSpace(root))
                return Results.Json(new { error = "STATIC_DATA_DIR not set" });
            var dataDir = Path.Combine(root, "StaticData", "static-data");
            var locDir = Path.Combine(root, "Localize", "en");
            if (!Directory.Exists(dataDir))
                return Results.Json(new { error = "static-data not found", path = dataDir });

            Dictionary<int, string> LoadNames(string file, string arrayKey)
            {
                var map = new Dictionary<int, string>();
                var p = Path.Combine(locDir, file);
                if (!File.Exists(p)) return map;
                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(p));
                    if (!doc.RootElement.TryGetProperty(arrayKey, out var arr)) return map;
                    foreach (var e in arr.EnumerateArray())
                    {
                        if (e.TryGetProperty("id", out var id) && id.TryGetInt32(out var n)
                            && e.TryGetProperty("name", out var name))
                            map[n] = name.GetString() ?? "";
                    }
                }
                catch { }
                return map;
            }

            // 人格显示用 title（人格名）+ name（罪人名），而不是只有罪人名。
            Dictionary<int, string> LoadPersonalityNames()
            {
                var map = new Dictionary<int, string>();
                var p = Path.Combine(locDir, "EN_Personalities.json");
                if (!File.Exists(p)) return map;
                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(p));
                    if (!doc.RootElement.TryGetProperty("dataList", out var arr)) return map;
                    foreach (var e in arr.EnumerateArray())
                    {
                        if (!e.TryGetProperty("id", out var id) || !id.TryGetInt32(out var n)) continue;
                        var title = e.TryGetProperty("title", out var t) ? (t.GetString() ?? "") : "";
                        var name = e.TryGetProperty("name", out var nm) ? (nm.GetString() ?? "") : "";
                        title = title.Replace("\n", " ").Trim();
                        map[n] = title.Length > 0 ? (title + " · " + name) : name;
                    }
                }
                catch { }
                return map;
            }

            var pNames = LoadPersonalityNames();
            var eNames = LoadNames("EN_Egos.json", "dataList");

            var personalities = new List<object>();
            var seenPersonality = new HashSet<int>();
            // 人格分散在 personality-01..12 与活动/剧情表（personality-a1c8p1 等）。
            // 不能只扫 01..12，否则 Heishou Faust 10212 / Heishou Rodion 10912 等会缺失。
            foreach (var f in Directory.GetFiles(dataDir, "personality-*.json"))
            {
                var leaf = Path.GetFileName(f).ToLowerInvariant();
                if (leaf.StartsWith("personality-skill-")
                    || leaf.StartsWith("personality-passive-")
                    || leaf == "personality-cg-thumbnail.json"
                    || leaf == "personality-companion.json"
                    || leaf == "personality-voice.json")
                    continue;
                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(f));
                    if (!doc.RootElement.TryGetProperty("list", out var arr)) continue;
                    foreach (var e in arr.EnumerateArray())
                    {
                        var id = e.TryGetProperty("id", out var ide) && ide.TryGetInt32(out var v) ? v : 0;
                        if (id <= 0 || !seenPersonality.Add(id)) continue;
                        var cid = e.TryGetProperty("characterId", out var ce) && ce.TryGetInt32(out var cv) ? cv : 0;
                        if (cid < 1 || cid > 12) cid = (id / 100) % 100;
                        if (cid < 1 || cid > 12) continue;
                        pNames.TryGetValue(id, out var name);
                        var rank = e.TryGetProperty("rank", out var rk) && rk.TryGetInt32(out var r) ? r : 0;
                        var season = e.TryGetProperty("season", out var sn) && sn.TryGetInt32(out var sv) ? sv : 0;
                        personalities.Add(new
                        {
                            id,
                            characterId = cid,
                            name = string.IsNullOrWhiteSpace(name) ? ("#" + id) : name,
                            rank,
                            season,
                        });
                    }
                }
                catch { }
            }

            // 本地化里已经出现、但当前 static 表尚未落盘的最新人格（例如 Heishou Meursault）。
            // 先让调试目录可见；真正写入 run 仍由 _probe/roster 处理。
            foreach (var kv in pNames)
            {
                if (kv.Key < 10000 || kv.Key >= 20000 || !seenPersonality.Add(kv.Key)) continue;
                var cid = (kv.Key / 100) % 100;
                if (cid < 1 || cid > 12) continue;
                personalities.Add(new
                {
                    id = kv.Key,
                    characterId = cid,
                    name = kv.Value,
                    rank = 0,
                    season = 0,
                });
            }

            var egos = new List<object>();
            var seenEgo = new HashSet<int>();
            foreach (var f in Directory.GetFiles(dataDir, "ego-*.json"))
            {
                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(f));
                    if (!doc.RootElement.TryGetProperty("list", out var arr)) continue;
                    foreach (var e in arr.EnumerateArray())
                    {
                        var id = e.TryGetProperty("id", out var ide) && ide.TryGetInt32(out var v) ? v : 0;
                        if (id < 20000 || id >= 30000 || !seenEgo.Add(id)) continue;
                        var cid = e.TryGetProperty("characterId", out var ce) && ce.TryGetInt32(out var cv) ? cv : 0;
                        if (cid < 1 || cid > 12) continue;
                        eNames.TryGetValue(id, out var name);
                        var grade = e.TryGetProperty("egoType", out var g) ? g.GetString() : null;
                        egos.Add(new
                        {
                            id,
                            characterId = cid,
                            name = string.IsNullOrWhiteSpace(name) ? ("#" + id) : name,
                            grade = string.IsNullOrWhiteSpace(grade) ? "?" : grade,
                        });
                    }
                }
                catch { }
            }
            // 本地化里已出现、但 static ego 表尚未落盘的最新 EGO（例如 20811 Tarnished Blood Ishmael）。
            foreach (var kv in eNames)
            {
                if (kv.Key < 20000 || kv.Key >= 30000 || !seenEgo.Add(kv.Key)) continue;
                var cid = (kv.Key / 100) % 100;
                if (cid < 1 || cid > 12) continue;
                egos.Add(new
                {
                    id = kv.Key,
                    characterId = cid,
                    name = kv.Value,
                    grade = "?",
                });
            }

            egos = egos.OrderBy(x => ((dynamic)x).id).ToList();

            return Results.Json(new { personalities, egos });
        });

        app.MapGet("/_probe/state", async (RunStore store) =>
        {
            var snap = await store.LoadAsync();
            var run = snap.run;
            return Results.Json(new
            {
                hasRun = run != null,
                status = run?.status,
                section = run?.section,
                currentRoomId = run?.currentRoomId,
                gifts = (run?.gifts ?? new List<WireGiftSlot>()).Select(g => new { giftId = g.giftId, enhance = g.enhance }).ToList(),
                pendingKind = run?.pending?.kind,
                giftIds = run?.pending?.giftIds ?? new List<int>(),
                optionTypes = run?.pending?.rewardOptions?.Select(o => o.type).ToList(),
            });
        });

        app.MapPost("/_probe/reset", async (RunStore store) =>
        {
            var snap = await store.LoadAsync();
            snap.run = null;
            await store.SaveAsync(snap);
            return Results.Json(new { ok = true });
        });

        app.MapPost("/_probe/start", async (LimtoEngine engine) =>
        {
            var reply = await engine.StartAsync(new ReqStart
            {
                runningId = 1,
                isAutoSelect = false,
                startPersonalityIds = new List<int> { 10101, 10201, 10301, 10401 },
            });
            return Results.Json(new { ok = reply.Ok, error = reply.ErrorMessage });
        });

        app.MapPost("/_probe/pending-gifts", async (HttpContext ctx, RunStore store) =>
        {
            var ids = new List<int>();
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(
                    await new StreamReader(ctx.Request.Body).ReadToEndAsync());
                if (doc.RootElement.TryGetProperty("giftIds", out var arr)
                    && arr.ValueKind == System.Text.Json.JsonValueKind.Array)
                    foreach (var e in arr.EnumerateArray()) ids.Add(e.GetInt32());
            }
            catch { return Results.BadRequest(new { error = "invalid json" }); }
            if (ids.Count == 0) ids.AddRange(new[] { 9001, 9002, 9003, 9004 });

            var snap = await store.LoadAsync();
            if (snap.run is null) return Results.BadRequest(new { error = "no run; call /_probe/start first" });
            snap.run.pending = new WirePendingChoice
            {
                kind = LimtoChoiceKind.SectionBossReward,
                roomId = snap.run.currentRoomId,
                giftIds = ids,
                rewardOptions = new List<WireRewardOption>(),
            };
            await store.SaveAsync(snap);
            return Results.Json(new { ok = true, giftIds = ids });
        });

        app.MapGet("/_probe/giftcatalog", (StaticBundle tables) =>
            Results.Json(GiftCatalogProbe.Build(tables), ProbeJsonOptions));

        app.MapGet("/_probe/gifts", async (RunStore store) =>
        {
            var snap = await store.LoadAsync();
            var run = snap.run;
            return Results.Json(new
            {
                hasRun = run != null,
                gifts = (run?.gifts ?? new List<WireGiftSlot>())
                    .Select(g => new { giftId = g.giftId, enhance = g.enhance }).ToList(),
            });
        });

        app.MapPost("/_probe/gifts", async (HttpContext ctx, RunStore store) =>
        {
            var ids = new List<int>();
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(
                    await new StreamReader(ctx.Request.Body).ReadToEndAsync());
                if (doc.RootElement.TryGetProperty("giftIds", out var arr)
                    && arr.ValueKind == System.Text.Json.JsonValueKind.Array)
                    foreach (var e in arr.EnumerateArray()) ids.Add(e.GetInt32());
            }
            catch { return Results.BadRequest(new { error = "invalid json" }); }

            var snap = await store.LoadAsync();
            if (snap.run is null) return Results.BadRequest(new { error = "no run; call /_probe/start first" });
            snap.run.gifts = ids.Select(id => new WireGiftSlot { giftId = id, enhance = 0 }).ToList();
            await store.SaveAsync(snap);
            return Results.Json(new { ok = true, gifts = snap.run.gifts.Select(g => new { giftId = g.giftId, enhance = g.enhance }).ToList() });
        });

        app.MapPost("/_probe/roster", async (HttpContext ctx, RunStore store) =>
        {
            int sinnerId = 0, personalityId = 0, egoId = 0, sync = 1, egoLevel = 5;
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(
                    await new StreamReader(ctx.Request.Body).ReadToEndAsync());
                var r = doc.RootElement;
                int I(string k, int d) => r.TryGetProperty(k, out var v) && v.TryGetInt32(out var n) ? n : d;
                sinnerId = I("sinnerId", 0);
                personalityId = I("personalityId", 0);
                egoId = I("egoId", 0);
                sync = I("sync", 1);
                egoLevel = I("egoLevel", 5);
            }
            catch { return Results.BadRequest(new { error = "invalid json" }); }

            var snap = await store.LoadAsync();
            if (snap.run is null) return Results.BadRequest(new { error = "no run; call /_probe/start first" });
            var slot = snap.run.sinners.FirstOrDefault(x => x.sinnerId == sinnerId);
            if (slot is null)
            {
                slot = new WireSinnerSlot { sinnerId = sinnerId };
                snap.run.sinners.Add(slot);
            }

            if (personalityId <= 0)
            {
                slot.personalityId = 0;
                slot.sync = 0;
                slot.order = 0;
                slot.egos = new List<WireEgoSlot>();
            }
            else
            {
                slot.personalityId = personalityId;
                slot.sync = Math.Max(1, sync);
                if (slot.order == 0)
                    slot.order = snap.run.sinners.Count(x => x.order > 0) + 1;
                var baseEgo = 20000 + sinnerId * 100 + 1;
                slot.egos = new List<WireEgoSlot>
                {
                    new() { egoId = baseEgo, level = 3 },
                };
                if (egoId > 0 && egoId != baseEgo)
                    slot.egos.Add(new WireEgoSlot { egoId = egoId, level = Math.Max(1, egoLevel) });
            }

            await store.SaveAsync(snap);
            return Results.Json(new
            {
                ok = true,
                sinnerId,
                personalityId,
                sync = slot.sync,
                egoIds = slot.egos.Select(e => e.egoId).ToList(),
            });
        });

        app.MapPost("/api/GetLimtoChessInfo", (HttpContext ctx, LimtoEngine engine) =>
            Dispatch<ReqGetInfo>(ctx, engine, (e, r, ct) => e.GetInfoAsync(r, ct)));

        app.MapPost("/api/RollLimtoChessAutoSelect", (HttpContext ctx, LimtoEngine engine) =>
            Dispatch<ReqRollAutoSelect>(ctx, engine, (e, r, ct) => e.RollAutoSelectAsync(r, ct)));

        app.MapPost("/api/StartLimtoChess", (HttpContext ctx, LimtoEngine engine) =>
            Dispatch<ReqStart>(ctx, engine, (e, r, ct) => e.StartAsync(r, ct)));

        app.MapPost("/api/RollLimtoChessDice", (HttpContext ctx, LimtoEngine engine) =>
            Dispatch<ReqRollDice>(ctx, engine, (e, r, ct) => e.RollDiceAsync(r, ct)));

        app.MapPost("/api/MoveLimtoChessRoom", (HttpContext ctx, LimtoEngine engine) =>
            Dispatch<ReqMove>(ctx, engine, (e, r, ct) => e.MoveAsync(r, ct)));

        app.MapPost("/api/EndLimtoChessBattle", (HttpContext ctx, LimtoEngine engine) =>
            Dispatch<ReqEndBattle>(ctx, engine, (e, r, ct) => e.EndBattleAsync(r, ct)));

        app.MapPost("/api/SelectLimtoChessChoice", (HttpContext ctx, LimtoEngine engine) =>
            Dispatch<ReqSelectChoice>(ctx, engine, (e, r, ct) => e.SelectChoiceAsync(r, ct)));

        app.MapPost("/api/SelectLimtoChessSectionBossReward", (HttpContext ctx, LimtoEngine engine) =>
            Dispatch<ReqSelectSectionBossReward>(ctx, engine,
                (e, r, ct) => e.SelectSectionBossRewardAsync(r, ct)));

        app.MapPost("/api/SelectLimtoChessTemptation", (HttpContext ctx, LimtoEngine engine) =>
            Dispatch<ReqSelectTemptation>(ctx, engine, (e, r, ct) => e.SelectTemptationAsync(r, ct)));

        app.MapPost("/api/UseLimtoChessUniversalShard", (HttpContext ctx, LimtoEngine engine) =>
            Dispatch<ReqUseUniversalShard>(ctx, engine, (e, r, ct) => e.UseUniversalShardAsync(r, ct)));

        app.MapPost("/api/RerollLimtoChessPack", (HttpContext ctx, LimtoEngine engine) =>
            Dispatch<ReqRerollPack>(ctx, engine, (e, r, ct) => e.RerollPackAsync(r, ct)));

        app.MapPost("/api/RerollLimtoChessPackCard", (HttpContext ctx, LimtoEngine engine) =>
            Dispatch<ReqRerollPackCard>(ctx, engine, (e, r, ct) => e.RerollPackCardAsync(r, ct)));

        app.MapPost("/api/GiveUpLimtoChess", (HttpContext ctx, LimtoEngine engine) =>
            Dispatch<ReqGiveUp>(ctx, engine, (e, r, ct) => e.GiveUpAsync(r, ct)));

        app.MapPost("/api/GetLimtoChessReport", (HttpContext ctx, LimtoEngine engine) =>
            Dispatch<ReqGetReport>(ctx, engine, (e, r, ct) => e.GetReportAsync(r, ct)));

        app.MapPost("/api/AcquireLimtoChessReward", (HttpContext ctx, LimtoEngine engine) =>
            Dispatch<ReqAcquireReward>(ctx, engine, (e, r, ct) => e.AcquireRewardAsync(r, ct)));
    }

    private static async Task<IResult> Dispatch<TReq>(
        HttpContext ctx,
        LimtoEngine engine,
        Func<LimtoEngine, TReq, CancellationToken, Task<Reply>> op)
        where TReq : class, new()
    {
        TReq? request;
        try
        {
            request = await RequestBody.ReadAsync<TReq>(ctx).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            await Envelope.WriteErrorAsync(ctx, LimtoError.ConfigError, "unreadable parameters: " + e.Message)
                .ConfigureAwait(false);
            return Results.Empty;
        }

        // A missing `parameters` subtree is legal on these endpoints (the official client
        // always sends it, but a probe should still get a shaped answer, not a 400).
        request ??= new TReq();

        Reply reply;
        try
        {
            reply = await op(engine, request, ctx.RequestAborted).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            await Envelope.WriteErrorAsync(ctx, LimtoError.ConfigError, e.GetType().Name + ": " + e.Message)
                .ConfigureAwait(false);
            return Results.Empty;
        }

        if (reply.Ok)
            await Envelope.WriteOkAsync(ctx, reply.Result!).ConfigureAwait(false);
        else
            await Envelope.WriteErrorAsync(ctx, reply.ErrorCode, reply.ErrorMessage ?? "").ConfigureAwait(false);
        return Results.Empty;
    }
}
#endif
