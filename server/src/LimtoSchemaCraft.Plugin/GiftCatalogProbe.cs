using System.Text.Json;
using LimtoSchemaCraft.Static;

namespace LimtoSchemaCraft.Plugin;

/// <summary>
/// Cheat-menu-owned E.G.O gift catalog. The cheat menu used to fetch
/// /dashboard/md/giftcatalog from mdpanel-adapter; the MD bundle is excluded
/// from the cheat release, so the catalog lives here instead. It follows the
/// same rule as MdPanel: mirror-dungeon theme pools + all gift tables/names.
/// </summary>
internal static class GiftCatalogProbe
{
    internal sealed class GiftDto
    {
        public long id;
        public string name = "";
        public string nameCn = "";
        public int tier;
        public string keyword = "None";
        public long price;
    }

    internal static List<GiftDto> Build(StaticBundle tables)
    {
        var root = tables.Root;
        var dataDir = Path.Combine(root, "StaticData", "static-data");
        if (!Directory.Exists(dataDir)) dataDir = Path.Combine(root, "static-data");
        if (!Directory.Exists(dataDir)) return new();

        var names = LoadNames(root);
        var rows = new Dictionary<long, GiftDto>();

        foreach (var path in Directory.EnumerateFiles(dataDir, "*ego-gift*.json"))
        {
            var fn = Path.GetFileName(path);
            if (!(fn.StartsWith("ego-gift-mirrordungeon", StringComparison.OrdinalIgnoreCase)
                  || fn.StartsWith("ego-gift-story", StringComparison.OrdinalIgnoreCase)
                  || fn.StartsWith("ego-gift-walpu", StringComparison.OrdinalIgnoreCase)))
                continue;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                if (!doc.RootElement.TryGetProperty("list", out var list)) continue;
                foreach (var row in list.EnumerateArray())
                {
                    if (!row.TryGetProperty("id", out var idEl) || !idEl.TryGetInt64(out var id) || id <= 0)
                        continue;
                    var tier = 0;
                    if (row.TryGetProperty("tag", out var tags) && tags.ValueKind == JsonValueKind.Array)
                        foreach (var tag in tags.EnumerateArray())
                        {
                            var s = tag.GetString() ?? "";
                            if (s.StartsWith("TIER_", StringComparison.OrdinalIgnoreCase)
                                && int.TryParse(s.AsSpan(5), out var t)) { tier = t; break; }
                        }

                    var enName = names.TryGetValue(id, out var n) ? n : ("#" + id);
                    rows[id] = new GiftDto
                    {
                        id = id,
                        name = enName,
                        nameCn = ZhGiftNames.For((int)id, enName),
                        tier = tier,
                        keyword = row.TryGetProperty("keyword", out var kw) && kw.GetString() is { Length: > 0 } k
                            ? k : "None",
                        price = row.TryGetProperty("price", out var pr) && pr.TryGetInt64(out var pv) ? pv : 0,
                    };
                }
            }
            catch { }
        }

        // Localization can contain gifts whose static gift-table row has not shipped yet
        // (e.g. 9303-9313 / 9821 / 9825). Keep them selectable instead of hiding them.
        foreach (var kv in names)
        {
            if (rows.ContainsKey(kv.Key) || kv.Key < 9000) continue;
            rows[kv.Key] = new GiftDto
            {
                id = kv.Key,
                name = kv.Value,
                nameCn = ZhGiftNames.For((int)kv.Key, kv.Value),
                tier = 0,
                keyword = "None",
            };
        }

        return rows.Values.OrderBy(x => x.id).ToList();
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
                    foreach (var key in new[] { "egoGiftPool", "specificEgoGiftPool", "fixedRewardEgoGifts" })
                    {
                        if (!row.TryGetProperty(key, out var arr) || arr.ValueKind != JsonValueKind.Array) continue;
                        foreach (var e in arr.EnumerateArray())
                            if (e.TryGetInt64(out var id) && id > 0) result.Add(id);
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
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                if (!doc.RootElement.TryGetProperty("dataList", out var list)) continue;
                foreach (var row in list.EnumerateArray())
                {
                    if (!row.TryGetProperty("id", out var idEl) || !idEl.TryGetInt64(out var id)) continue;
                    if (row.TryGetProperty("name", out var n) && n.GetString() is { Length: > 0 } name)
                        result[id] = name;
                }
            }
            catch { }
        }
        return result;
    }
}
