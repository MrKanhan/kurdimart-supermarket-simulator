using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace KurdiMartAI;

/// <summary>
/// Talks to OpenRouter. Uses only free models (zero price), tries them in priority order and moves
/// to the next one on errors, rate limits (HTTP 429) or invalid JSON. A model that failed with a
/// rate limit or server error rests for a minute.
/// </summary>
public sealed class ModelRouter
{
    public const string Endpoint = "https://openrouter.ai/api/v1/chat/completions";
    public const string ModelsEndpoint = "https://openrouter.ai/api/v1/models";

    /// <summary>
    /// Models to try first when they are free (checked against the live list, so stale names are
    /// skipped). Empty by default: the owner wants the LARGEST free model, so every free model is
    /// ranked by its parameter count (see Order). The OPENROUTER_MODELS secret (comma-separated
    /// ids) can pin a different order without a redeploy.
    /// On 2026-12-08 this ranks nvidia/nemotron-3-ultra-550b-a55b:free first, then gemma-4-31b,
    /// nemotron-3-nano-omni-30b, gemma-4-26b and the rest.
    /// </summary>
    public static readonly string[] DefaultPriority = { "nvidia/nemotron-3-ultra-550b-a55b:free" };

    /// <summary>Families that usually handle Arabic and Sorani better, used to rank the rest.</summary>
    static readonly string[] s_FamilyRank = { "gemini", "gemma", "nemotron", "llama", "qwen", "deepseek", "mistral" };

    /// <summary>Free models that are not chat models, are too small for Sorani, or are short-lived "stealth" tests.</summary>
    static readonly string[] s_Excluded = { "lyria", "toolcall", "1.7b", "1b-", "embed", "guard", "stealth/" };

    public const int MaxAttempts = 3;
    public const int MaxTokens = 400;
    // Cloud Code kills a module call after 15 s: the first (largest) model gets up to 9 s and the
    // fallbacks share what is left of a 13 s budget.
    static readonly TimeSpan s_FirstAttemptTimeout = TimeSpan.FromSeconds(9);
    static readonly TimeSpan s_MinAttemptTime = TimeSpan.FromSeconds(2.5);
    static readonly TimeSpan s_TotalBudget = TimeSpan.FromSeconds(13);
    static readonly TimeSpan s_ModelListTtl = TimeSpan.FromMinutes(30);
    static readonly TimeSpan s_Cooldown = TimeSpan.FromSeconds(60);

    static readonly HttpClient s_Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    static readonly SemaphoreSlim s_ListLock = new(1, 1);
    static List<string> s_FreeModels = new();
    static DateTime s_ListFetched = DateTime.MinValue;
    static readonly ConcurrentDictionary<string, DateTime> s_Resting = new();

    public static IReadOnlyList<string> FreeModels => s_FreeModels;

    /// <summary>The live free-model list, refreshed every 30 minutes.</summary>
    public static async Task<List<string>> GetFreeModelsAsync(CancellationToken ct)
    {
        if (s_FreeModels.Count > 0 && DateTime.UtcNow - s_ListFetched < s_ModelListTtl)
            return s_FreeModels;

        await s_ListLock.WaitAsync(ct);
        try
        {
            if (s_FreeModels.Count > 0 && DateTime.UtcNow - s_ListFetched < s_ModelListTtl)
                return s_FreeModels;
            using var response = await s_Http.GetAsync(ModelsEndpoint, ct);
            response.EnsureSuccessStatusCode();
            var json = JObject.Parse(await response.Content.ReadAsStringAsync(ct));
            s_FreeModels = ParseFreeModels(json);
            s_ListFetched = DateTime.UtcNow;
        }
        catch (Exception) when (s_FreeModels.Count > 0)
        {
            // Keep the old list if the refresh fails.
            s_ListFetched = DateTime.UtcNow - s_ModelListTtl + TimeSpan.FromMinutes(2);
        }
        finally
        {
            s_ListLock.Release();
        }
        return s_FreeModels;
    }

    /// <summary>Models with a zero prompt and completion price that output text.</summary>
    public static List<string> ParseFreeModels(JObject json)
    {
        var result = new List<string>();
        if (json["data"] is not JArray data)
            return result;
        foreach (var model in data)
        {
            var id = model.Value<string>("id");
            // "openrouter/..." are routers, "~..." are moving aliases of other ids.
            if (string.IsNullOrEmpty(id) || id.StartsWith("openrouter/", StringComparison.Ordinal) || id.StartsWith('~'))
                continue;
            if (s_Excluded.Any(x => id.Contains(x, StringComparison.OrdinalIgnoreCase)))
                continue;
            var pricing = model["pricing"];
            var free = IsZero(pricing?.Value<string>("prompt")) && IsZero(pricing?.Value<string>("completion"));
            if (!free)
                continue;
            var outputs = model["architecture"]?["output_modalities"] as JArray;
            if (outputs != null && !outputs.Any(o => o.Value<string>() == "text"))
                continue;
            var context = model.Value<int?>("context_length") ?? 0;
            if (context > 0 && context < 4000)
                continue;
            result.Add(id);
        }
        return result;
    }

    static bool IsZero(string? price) =>
        price != null && decimal.TryParse(price, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value == 0m;

    /// <summary>
    /// Priority models that are free right now, then every other free model, largest first
    /// (parameter count from the id, e.g. "550b-a55b" = 550B), then by family.
    /// </summary>
    public static List<string> Order(IReadOnlyList<string> free, IReadOnlyList<string> priority)
    {
        var freeSet = new HashSet<string>(free);
        var ordered = priority.Where(freeSet.Contains).Distinct().ToList();
        var rest = free.Where(id => !ordered.Contains(id))
            .OrderByDescending(SizeInBillions)
            .ThenBy(FamilyScore)
            .ThenBy(id => id, StringComparer.Ordinal);
        ordered.AddRange(rest);
        return ordered;
    }

    static readonly System.Text.RegularExpressions.Regex s_Size =
        new(@"(?<![\d.])(\d+(?:\.\d+)?)b(?![a-z])", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>Total parameters in billions from the model id; size words when the id has no number.</summary>
    public static double SizeInBillions(string id)
    {
        var name = id.Contains('/') ? id[(id.IndexOf('/') + 1)..] : id;
        var best = 0.0;
        foreach (System.Text.RegularExpressions.Match match in s_Size.Matches(name))
        {
            if (double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var size))
                best = Math.Max(best, size);
        }
        if (best > 0)
            return best;
        if (name.Contains("ultra", StringComparison.OrdinalIgnoreCase)) return 400;
        if (name.Contains("super", StringComparison.OrdinalIgnoreCase) || name.Contains("large", StringComparison.OrdinalIgnoreCase)) return 100;
        if (name.Contains("medium", StringComparison.OrdinalIgnoreCase)) return 30;
        if (name.Contains("lightning", StringComparison.OrdinalIgnoreCase) || name.Contains("nano", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("mini", StringComparison.OrdinalIgnoreCase) || name.Contains("flash", StringComparison.OrdinalIgnoreCase))
            return 8;
        return 0;
    }

    static int FamilyScore(string id)
    {
        for (var i = 0; i < s_FamilyRank.Length; i++)
        {
            if (id.Contains(s_FamilyRank[i], StringComparison.OrdinalIgnoreCase))
                return i;
        }
        return s_FamilyRank.Length;
    }

    readonly string m_ApiKey;

    public ModelRouter(string apiKey) => m_ApiKey = apiKey;

    /// <summary>Asks the models in order until one gives a valid reply.</summary>
    public async Task<ChatResponse> CompleteAsync(ChatRequest request, IReadOnlyList<string> priority, CancellationToken ct)
    {
        var free = await GetFreeModelsAsync(ct);
        if (free.Count == 0)
            return ChatResponse.Fail("no_free_models");

        var system = PromptBuilder.BuildSystem(request);
        var user = PromptBuilder.BuildUser(request);
        var started = DateTime.UtcNow;
        var attempts = 0;
        var lastError = "all_models_failed";

        foreach (var model in Order(free, priority))
        {
            var left = s_TotalBudget - (DateTime.UtcNow - started);
            if (attempts >= MaxAttempts || left < s_MinAttemptTime)
                break;
            if (s_Resting.TryGetValue(model, out var until) && until > DateTime.UtcNow)
                continue;
            attempts++;

            using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            attemptCts.CancelAfter(attempts == 1 && left > s_FirstAttemptTimeout ? s_FirstAttemptTimeout : left);
            try
            {
                var (status, content) = await SendAsync(model, system, user, attemptCts.Token);
                if (status == HttpStatusCode.TooManyRequests || (int)status >= 500)
                {
                    s_Resting[model] = DateTime.UtcNow + s_Cooldown;
                    lastError = status == HttpStatusCode.TooManyRequests ? "rate_limited" : "model_error";
                    continue;
                }
                if (status == HttpStatusCode.Unauthorized || status == HttpStatusCode.PaymentRequired)
                    return ChatResponse.Fail(status == HttpStatusCode.Unauthorized ? "bad_key" : "no_credit");
                if (status != HttpStatusCode.OK)
                {
                    lastError = "model_error";
                    continue;
                }

                var reply = ReplyParser.Parse(content, request.Language);
                if (reply == null)
                {
                    lastError = "invalid_json";
                    continue;
                }
                if (request.ProfanityFilter)
                    reply.Reply = ReplyParser.MaskProfanity(reply.Reply);
                reply.Model = model;
                return reply;
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                s_Resting[model] = DateTime.UtcNow + s_Cooldown;
                lastError = "timeout";
            }
            catch (HttpRequestException)
            {
                lastError = "network";
            }
        }
        return ChatResponse.Fail(lastError);
    }

    async Task<(HttpStatusCode status, string? content)> SendAsync(string model, string system, string user, CancellationToken ct)
    {
        // Some models (Gemma on several providers) reject a system message: send it inside the user turn.
        var merge = model.Contains("gemma", StringComparison.OrdinalIgnoreCase);
        var messages = merge
            ? new JArray(new JObject { ["role"] = "user", ["content"] = system + "\n\n" + user })
            : new JArray(
                new JObject { ["role"] = "system", ["content"] = system },
                new JObject { ["role"] = "user", ["content"] = user });

        var body = new JObject
        {
            ["model"] = model,
            ["messages"] = messages,
            ["max_tokens"] = MaxTokens,
            ["temperature"] = 0.9,
            // NPC lines need speed, not long thinking: turn reasoning off where the model allows it.
            ["reasoning"] = new JObject { ["enabled"] = false, ["exclude"] = true }
        };

        using var message = new HttpRequestMessage(HttpMethod.Post, Endpoint);
        message.Headers.TryAddWithoutValidation("Authorization", "Bearer " + m_ApiKey);
        message.Headers.TryAddWithoutValidation("HTTP-Referer", "https://kurdimart.game");
        message.Headers.TryAddWithoutValidation("X-Title", "KurdiMart Supermarket Simulator");
        message.Content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json");

        using var response = await s_Http.SendAsync(message, ct);
        if (!response.IsSuccessStatusCode)
            return (response.StatusCode, null);

        var json = JObject.Parse(await response.Content.ReadAsStringAsync(ct));
        // OpenRouter can answer 200 with an "error" object (for example an upstream rate limit).
        if (json["error"] is JObject error)
        {
            var code = error.Value<int?>("code") ?? 500;
            return ((HttpStatusCode)code, null);
        }
        var content = json["choices"]?[0]?["message"]?.Value<string>("content");
        return (HttpStatusCode.OK, content);
    }
}
