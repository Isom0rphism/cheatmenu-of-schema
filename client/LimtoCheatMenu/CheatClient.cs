using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace LimtoCheatMenu;

/// <summary>
/// 与私服控制面 <c>/_cheat</c> 通信的极薄客户端。
///
/// <para>协议：</para>
/// <code>
/// GET  /_cheat → {
///   unlockManualTeam, fullRandomPacks, fullVision, disableDistortion,
///   language, manualBudget, manualTopCostMaxCount, packModel
/// }
/// POST /_cheat ← { unlockManualTeam?, fullRandomPacks?, fullVision?,
///                 disableDistortion?, language? } → 同上
/// </code>
///
/// <para>只做 HTTP，不碰游戏逻辑；2 秒超时，失败返回 null。</para>
/// </summary>
internal static class CheatClient
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(2),
    };

    public sealed class State
    {
        public bool unlockManualTeam { get; set; }
        public bool fullRandomPacks { get; set; }
        public bool fullVision { get; set; }
        public bool disableDistortion { get; set; }
        public bool disableHardship { get; set; }
        public string language { get; set; } = "zh";
        public int manualBudget { get; set; }
        public int manualTopCostMaxCount { get; set; }
        public string packModel { get; set; } = "official";
    }

    public static async Task<State> GetAsync(string baseUrl)
    {
        try
        {
            using var resp = await Http.GetAsync(baseUrl.TrimEnd('/') + "/_cheat")
                .ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                return null;
            }

            string text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            return JsonSerializer.Deserialize<State>(text,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch
        {
            return null;
        }
    }

    public static async Task<State> PostAsync(
        string baseUrl,
        bool? unlockManualTeam,
        bool? fullRandomPacks,
        bool? fullVision,
        bool? disableDistortion,
        bool? disableHardship,
        string language)
    {
        try
        {
            var body = new StringBuilder("{");
            void Append(string name, string raw)
            {
                if (body.Length > 1) body.Append(',');
                body.Append('"').Append(name).Append("\":").Append(raw);
            }

            if (unlockManualTeam.HasValue)
            {
                Append("unlockManualTeam", unlockManualTeam.Value ? "true" : "false");
            }

            if (fullRandomPacks.HasValue)
            {
                Append("fullRandomPacks", fullRandomPacks.Value ? "true" : "false");
            }

            if (fullVision.HasValue)
            {
                Append("fullVision", fullVision.Value ? "true" : "false");
            }

            if (disableHardship.HasValue)
            {
                Append("disableHardship", disableHardship.Value ? "true" : "false");
            }

            if (disableDistortion.HasValue)
            {
                Append("disableDistortion", disableDistortion.Value ? "true" : "false");
            }

            if (!string.IsNullOrEmpty(language))
            {
                Append("language", "\"" + language + "\"");
            }

            body.Append('}');

            using var content = new StringContent(body.ToString(), Encoding.UTF8, "application/json");
            using var resp = await Http.PostAsync(baseUrl.TrimEnd('/') + "/_cheat", content)
                .ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                return null;
            }

            string text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            return JsonSerializer.Deserialize<State>(text,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch
        {
            return null;
        }
    }

    /// <summary>把选中的人格/EGO 写入服务端当前 run（_probe/roster）。</summary>
    public static async Task<string> PostRosterAsync(
        string baseUrl, int sinnerId, int personalityId, int egoId, int sync, int egoLevel)
    {
        try
        {
            var body = "{" +
                       "\"sinnerId\":" + sinnerId + "," +
                       "\"personalityId\":" + personalityId + "," +
                       "\"egoId\":" + egoId + "," +
                       "\"sync\":" + sync + "," +
                       "\"egoLevel\":" + egoLevel +
                       "}";
            using var content = new StringContent(body, Encoding.UTF8, "application/json");
            using var resp = await Http.PostAsync(baseUrl.TrimEnd('/') + "/_probe/roster", content)
                .ConfigureAwait(false);
            string text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            return ((int)resp.StatusCode) + " " + text;
        }
        catch (Exception e)
        {
            return "HTTP error: " + e.Message;
        }
    }

    public sealed class RosterPersonality
    {
        public int id { get; set; }
        public int characterId { get; set; }
        public string name { get; set; }
        public int rank { get; set; }
        public int season { get; set; }
    }

    public sealed class RosterEgo
    {
        public int id { get; set; }
        public int characterId { get; set; }
        public string name { get; set; }
        public string grade { get; set; }
    }

    public sealed class RosterCatalog
    {
        public List<RosterPersonality> personalities { get; set; }
        public List<RosterEgo> egos { get; set; }
    }

    /// <summary>从服务端静态表读取全量人格/EGO 目录（/_probe/catalog）。</summary>
    public static async Task<RosterCatalog> GetCatalogAsync(string baseUrl)
    {
        try
        {
            using var resp = await Http.GetAsync(baseUrl.TrimEnd('/') + "/_probe/catalog")
                .ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return null;
            var text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            return JsonSerializer.Deserialize<RosterCatalog>(text,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch
        {
            return null;
        }
    }


    public sealed class GiftEntry
    {
        public int giftId { get; set; }
        public int enhance { get; set; }
    }

    public sealed class GiftState
    {
        public bool hasRun { get; set; }
        public List<GiftEntry> gifts { get; set; }
    }

    public sealed class GiftInfo
    {
        public int id { get; set; }
        public string name { get; set; }
        public string nameCn { get; set; }
        public int tier { get; set; }
        public string keyword { get; set; }
        public int price { get; set; }
    }

    public static async Task<List<GiftInfo>> GetGiftCatalogAsync(string baseUrl)
    {
        var basev = baseUrl.TrimEnd('/');
        foreach (var path in new[] { "/_probe/giftcatalog", "/dashboard/md/giftcatalog" })
        {
            try
            {
                using var resp = await Http.GetAsync(basev + path).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode) continue;
                var text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                var rows = JsonSerializer.Deserialize<List<GiftInfo>>(text,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (rows is { Count: > 0 }) return rows;
            }
            catch { }
        }
        return null;
    }

    public static async Task<GiftState> GetGiftsAsync(string baseUrl)
    {
        try
        {
            using var resp = await Http.GetAsync(baseUrl.TrimEnd('/') + "/_probe/gifts")
                .ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return null;
            var text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            return JsonSerializer.Deserialize<GiftState>(text,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch { return null; }
    }

    public static async Task<string> PostGiftIdsAsync(string baseUrl, List<int> ids)
    {
        try
        {
            var body = JsonSerializer.Serialize(new { giftIds = ids });
            using var content = new StringContent(body, Encoding.UTF8, "application/json");
            using var resp = await Http.PostAsync(baseUrl.TrimEnd('/') + "/_probe/gifts", content)
                .ConfigureAwait(false);
            var text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            return ((int)resp.StatusCode) + " " + text;
        }
        catch (Exception e)
        {
            return "HTTP error: " + e.Message;
        }
    }

}
