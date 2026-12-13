using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenLethe.Plugins;

namespace MdPanelAdapter;

/// <summary>
/// 把 MdPanel（镜牢控制台）缺的两个 dashboard 端点补齐到 OpenLethe：
///   GET  /dashboard/md/giftcatalog  → [{id,name,tier,keyword,price}]
///   POST /dashboard/md/packs        → {current:[], candidates:[]}
///   GET  /dashboard/changelog       → {version, zh, en}
///
/// 已有的 /dashboard/md/get|update、/auth/login 由 OpenLethe 自带，不需要本插件。
/// 数据直接从 PortableLethe/static 读取，不依赖 StaticData 初始化顺序。
/// </summary>
public sealed class MdPanelAdapterPlugin : IPlugin
{
    public string Id => "mdpanel-adapter";

    public void ConfigureServices(IServiceCollection services, IConfiguration cfg)
    {
    }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapGet("/dashboard/md/giftcatalog", () => Results.Json(GiftCatalog.Build()));

        // MdPanel 的「Observe packs」读当前 tfps 池与全部主题卡包。
        // 旧实现返回空数组，导致 MdPanel 的「观测卡包」永远空白。
        app.MapPost("/dashboard/md/packs", (HttpContext ctx) =>
        {
            try { return Results.Json(PackObservation.Build(ctx).GetAwaiter().GetResult()); }
            catch (Exception e) { return Results.Json(new { error = e.ToString() }); }
        });

        app.MapGet("/dashboard/changelog", () => Results.Json(new
        {
            version = "PortableLethe",
            zh = "PortableLethe 镜牢控制台适配（mdpanel-adapter）",
            en = "PortableLethe Mirror Dungeon console adapter (mdpanel-adapter)",
        }));

        // 调试用：确认 OpenLethe 镜牢静态表实际读到了多少（反射，避免编译期依赖）。
        app.MapGet("/debug/mddata", () => Results.Json(MdDataProbe.Snapshot()));
    }
}

internal static class GiftCatalog
{
    internal sealed class GiftRow
    {
        public long id { get; set; }
        public List<string>? tag { get; set; }
        public string? keyword { get; set; }
        public long price { get; set; }
    }

    internal sealed class GiftFile
    {
        public List<GiftRow>? list { get; set; }
    }

    internal sealed class LocaleFile
    {
        public List<LocaleRow>? dataList { get; set; }
    }

    internal sealed class LocaleRow
    {
        public long id { get; set; }
        public string? name { get; set; }
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    internal sealed class GiftDto
    {
        public long id { get; set; }
        public string name { get; set; } = "";
        public int tier { get; set; }
        public string keyword { get; set; } = "None";
        public long price { get; set; }
    }

    private static List<GiftDto>? _cache;

    internal static List<GiftDto> Build()
    {
        if (_cache is not null) return _cache;

        var root = FindStaticRoot();
        if (root is null) return _cache = new List<GiftDto>();

        var dataDir = Path.Combine(root, "StaticData", "static-data");
        if (!Directory.Exists(dataDir)) dataDir = Path.Combine(root, "static-data");
        if (!Directory.Exists(dataDir)) return _cache = new List<GiftDto>();

        var names = LoadNames(root);
        var byId = new Dictionary<long, GiftDto>();

        // The catalog is the union of every Mirror Dungeon gift family:
        //   ego-gift-mirrordungeon*  - general/themed/EXTREME/cursed + fusion gifts
        //   ego-gift-story-*         - story/BokGak themed packs incl. Pilgrimage
        //   ego-gift-walpu*          - Walpurgis themed packs
        // Fusion-only and curse-only gifts are not in any theme pool, which is
        // why a pool filter used to hide Bloody Mist / Baleful Hwando / Extreme gifts.
        foreach (var path in Directory.EnumerateFiles(dataDir, "*ego-gift*.json"))
        {
            var fn = Path.GetFileName(path);
            if (!(fn.StartsWith("ego-gift-mirrordungeon", StringComparison.OrdinalIgnoreCase)
                  || fn.StartsWith("ego-gift-story", StringComparison.OrdinalIgnoreCase)
                  || fn.StartsWith("ego-gift-walpu", StringComparison.OrdinalIgnoreCase)))
                continue;
            GiftFile? doc;
            try { doc = JsonSerializer.Deserialize<GiftFile>(File.ReadAllText(path), Options); }
            catch { continue; }
            if (doc?.list is null) continue;
            foreach (var row in doc.list)
            {
                if (row.id <= 0) continue;
                var tier = 0;
                foreach (var tag in row.tag ?? new List<string>())
                {
                    if (tag.StartsWith("TIER_", StringComparison.OrdinalIgnoreCase)
                        && int.TryParse(tag.AsSpan(5), out var t))
                    {
                        tier = t;
                        break;
                    }
                }
                byId[row.id] = new GiftDto
                {
                    id = row.id,
                    name = names.TryGetValue(row.id, out var n) ? n : ("#" + row.id),
                    tier = tier,
                    keyword = string.IsNullOrWhiteSpace(row.keyword) ? "None" : row.keyword!,
                    price = row.price,
                };
            }
        }

        return _cache = byId.Values.OrderBy(g => g.id).ToList();
    }

    private static HashSet<long> LoadPool(string dataDir)
    {
        var result = new HashSet<long>();
        var paths = new List<string>();
        paths.AddRange(Directory.EnumerateFiles(dataDir, "mirrordungeon-theme-floor*.json"));
        var nested = Path.Combine(dataDir, "mirrordungeon-theme-floor");
        if (Directory.Exists(nested)) paths.AddRange(Directory.EnumerateFiles(nested, "*.json"));
        foreach (var path in paths.Distinct())
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                if (!doc.RootElement.TryGetProperty("list", out var list)) continue;
                foreach (var row in list.EnumerateArray())
                {
                    foreach (var key in new[] { "egoGiftPool", "specificEgoGiftPool", "fixedRewardEgoGifts" })
                    {
                        if (!row.TryGetProperty(key, out var arr) || arr.ValueKind != JsonValueKind.Array) continue;
                        foreach (var e in arr.EnumerateArray())
                            if (e.TryGetInt64(out var id) && id > 0) result.Add(id);
                    }
                }
            }
            catch { }
        }
        return result;
    }

    private static Dictionary<long, string> LoadNames(string root)
    {
        var result = new Dictionary<long, string>();
        var dir = Path.Combine(root, "Localize", "en");
        if (!Directory.Exists(dir)) return result;
        foreach (var path in Directory.EnumerateFiles(dir, "EN_EGOgift*.json"))
        {
            LocaleFile? doc;
            try { doc = JsonSerializer.Deserialize<LocaleFile>(File.ReadAllText(path), Options); }
            catch { continue; }
            if (doc?.dataList is null) continue;
            foreach (var row in doc.dataList)
            {
                if (row.id > 0 && !string.IsNullOrWhiteSpace(row.name))
                    result[row.id] = row.name!;
            }
        }
        return result;
    }

    internal static string? FindStaticRoot()
    {
        // server 目录 → PortableLethe/static
        var candidates = new[]
        {
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "static")),
            Path.Combine(AppContext.BaseDirectory, "static"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "static")),
        };
        foreach (var c in candidates)
        {
            if (Directory.Exists(Path.Combine(c, "StaticData", "static-data")))
                return c;
        }
        return candidates.FirstOrDefault(Directory.Exists);
    }
}

internal static class PackObservation
{
    internal sealed class Result
    {
        public List<long> current { get; set; } = new();
        public List<long> candidates { get; set; } = new();
        public int currentCount => current.Count;
        public int candidateCount => candidates.Count;
        public Dictionary<long, string> names { get; set; } = new();
        public string? root { get; set; }
        public string? dataDir { get; set; }
        public int themeFiles { get; set; }
    }

    internal static async Task<Result> Build(HttpContext ctx)
    {
        var result = new Result();
        try
        {
            var root = GiftCatalog.FindStaticRoot();
            result.root = root;
            if (root is not null)
            {
                var dataDir = Path.Combine(root, "StaticData", "static-data");
                if (!Directory.Exists(dataDir)) dataDir = Path.Combine(root, "static-data");
                result.dataDir = dataDir;
                result.themeFiles = Directory.Exists(dataDir)
                    ? Directory.GetFiles(dataDir, "mirrordungeon-theme-floor*.json").Length : -1;
                var themePaths = new List<string>();
                themePaths.AddRange(Directory.EnumerateFiles(dataDir, "mirrordungeon-theme-floor*.json"));
                var nested = Path.Combine(dataDir, "mirrordungeon-theme-floor");
                if (Directory.Exists(nested))
                    themePaths.AddRange(Directory.EnumerateFiles(nested, "*.json"));
                foreach (var path in themePaths.Distinct())
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(File.ReadAllText(path));
                        if (!doc.RootElement.TryGetProperty("list", out var list)) continue;
                        foreach (var row in list.EnumerateArray())
                            if (row.TryGetProperty("id", out var id) && id.TryGetInt64(out var v) && v > 0)
                                result.candidates.Add(v);
                    }
                    catch { }
                }
                result.names = ThemeNames(root);
                foreach (var id in result.names.Keys)
                    if (id > 0 && !result.candidates.Contains(id)) result.candidates.Add(id);
            }
            result.candidates = result.candidates.Distinct().OrderBy(x => x).ToList();

            var save = await ReadMdSave(ctx);
            if (!string.IsNullOrWhiteSpace(save))
            {
                using var doc = JsonDocument.Parse(save);
                if (doc.RootElement.TryGetProperty("currentInfo", out var ci)
                    && ci.TryGetProperty("tfps", out var tfps)
                    && tfps.ValueKind == JsonValueKind.Array)
                {
                    foreach (var t in tfps.EnumerateArray())
                        if (t.TryGetProperty("tfid", out var id) && id.TryGetInt64(out var v) && v > 0)
                            result.current.Add(v);
                }
            }
        }
        catch { }
        result.current = result.current.Distinct().ToList();
        return result;
    }

    private static Dictionary<long, string> ThemeNames(string root)
    {
        var result = new Dictionary<long, string>();
        var dir = Path.Combine(root, "Localize", "en");
        if (!Directory.Exists(dir)) return result;
        foreach (var f in Directory.EnumerateFiles(dir, "EN_MirrorDungeonTheme*.json"))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(f));
                if (!doc.RootElement.TryGetProperty("dataList", out var list)) continue;
                foreach (var row in list.EnumerateArray())
                {
                    if (!row.TryGetProperty("id", out var idEl) || !idEl.TryGetInt64(out var id)) continue;
                    var name = row.TryGetProperty("name", out var n) ? n.GetString() : null;
                    if (id > 0 && !string.IsNullOrWhiteSpace(name)) result[id] = name!;
                }
            }
            catch { }
        }
        return result;
    }

    private static async Task<string?> ReadMdSave(HttpContext ctx)
    {
        try
        {
            var storeType = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("OpenLethe.Data.AccountStore", false))
                .FirstOrDefault(t => t is not null);
            var localType = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("OpenLethe.Server.Auth.LocalUser", false))
                .FirstOrDefault(t => t is not null);
            if (storeType is null || localType is null) return null;

            var store = ctx.RequestServices.GetService(storeType);
            var local = ctx.RequestServices.GetService(localType);
            if (store is null || local is null) return null;

            var userId = localType.GetProperty("Id")?.GetValue(local) as string ?? "local";
            var method = storeType.GetMethods()
                .FirstOrDefault(m => m.Name == "GetOrCreateLocalAsync" && m.GetParameters().Length >= 1);
            if (method is null) return null;

            var args = method.GetParameters().Length == 1
                ? new object?[] { userId }
                : new object?[] { userId, CancellationToken.None };
            var task = method.Invoke(store, args) as Task;
            if (task is null) return null;
            await task.ConfigureAwait(false);
            var account = task.GetType().GetProperty("Result")?.GetValue(task);
            return account?.GetType().GetProperty("MdSaveInfo")?.GetValue(account) as string;
        }
        catch { return null; }
    }
}

internal static class MdDataProbe
{
    internal static object Snapshot()
    {
        var asm = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(a => a.GetName().Name == "OpenLethe.Server");
        if (asm is null) return new { error = "OpenLethe.Server not loaded" };

        object? InvokeStaticArgs(string typeName, string member, object?[] args)
        {
            var t = asm.GetType(typeName);
            if (t is null) return null;
            var m = t.GetMethod(member, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            if (m is null) return null;
            try { return m.Invoke(null, args); } catch { return null; }
        }

        object? InvokeStatic(string typeName, string member)
        {
            var t = asm.GetType(typeName);
            if (t is null) return null;
            var m = t.GetMethod(member, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            if (m is null) return null;
            try { return m.Invoke(null, null); } catch { return null; }
        }

        object? Prop(object? instance, string name)
        {
            if (instance is null) return null;
            var t = instance.GetType();
            var p = t.GetProperty(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
            if (p is not null) return p.GetValue(instance);
            var f = t.GetField(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
            return f?.GetValue(instance);
        }

        int Count(object? o) => o is System.Collections.ICollection c ? c.Count : 0;

        var shop = InvokeStatic("OpenLethe.Server.MdShopTable", "get_Shop");
        var rest = InvokeStatic("OpenLethe.Server.MdShopTable", "get_RestingEvent");
        var themes = InvokeStatic("OpenLethe.Server.MdThemeData", "AllThemes");
        var events = InvokeStatic("OpenLethe.Server.MdEventData", "get_Count");
        var constraints = InvokeStaticArgs("OpenLethe.Server.MdConstraints", "ForFloor", new object?[] { 10L, null });

        return new
        {
            shopHeal = Count(Prop(shop, "heal")),
            shopTypes = Count(Prop(shop, "shopInfoByType")),
            shopUpgrades = Count(Prop(shop, "upgradePersonality")),
            restHeal = Count(Prop(rest, "heal")),
            themes = Count(themes),
            events = events is int ev ? ev : 0,
            constraints = Count(constraints),
            shopChangeFormation = Prop(shop, "changeFormation"),
        };
    }
}