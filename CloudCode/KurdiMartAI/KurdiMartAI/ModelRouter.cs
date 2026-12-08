using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace KurdiMartAI;

/// <summary>An OpenAI-compatible chat API that the server can send NPC prompts to.</summary>
public sealed class AiProvider
{
    public string Name { get; init; } = "";
    public string ChatEndpoint { get; init; } = "";
    public string KeySecret { get; init; } = "";
    public string ModelsSecret { get; init; } = "";
    /// <summary>Extra request fields, e.g. to turn the model's thinking off.</summary>
    public Func<JObject> ExtraBody { get; init; } = () => new JObject();

    /// <summary>
    /// Main provider (owner's choice, 2026-12-08): TokenRouter with DeepSeek V4.1 Flash 1017 Free.
    /// Its model list has no prices, so only ids that end in "free" are ever used.
    /// </summary>
    public static readonly AiProvider TokenRouter = new()
    {
        Name = "tokenrouter",
        ChatEndpoint = "https://api.tokenrouter.com/v1/chat/completions",
        KeySecret = "TOKENROUTER_API_KEY",
        ModelsSecret = "TOKENROUTER_MODELS",
        // DeepSeek V4.1 on vLLM: both switches are needed, or it sometimes still "thinks" and
        // runs out of tokens (seen with Sorani prompts).
        ExtraBody = () => new JObject
        {
            ["thinking"] = new JObject { ["type"] = "disabled" },
            ["chat_template_kwargs"] = new JObject { ["thinking"] = false, ["enable_thinking"] = false }
        }
    };

    /// <summary>Backup provider, used only when its key is set: OpenRouter's zero-price models.</summary>
    public static readonly AiProvider OpenRouter = new()
    {
        Name = "openrouter",
        ChatEndpoint = "https://openrouter.ai/api/v1/chat/completions",
        KeySecret = "OPENROUTER_API_KEY",
        ModelsSecret = "OPENROUTER_MODELS",
        ExtraBody = () => new JObject { ["reasoning"] = new JObject { ["enabled"] = false, ["exclude"] = true } }
    };

    public static readonly AiProvider[] All = { TokenRouter, OpenRouter };

    /// <summary>TokenRouter models used when the TOKENROUTER_MODELS secret is not set.</summary>
    public static readonly string[] TokenRouterDefaultModels = { "deepseek/deepseek-v4.1-flash-1017-free" };

    /// <summary>Free on TokenRouter: the id says so ("-free" or ":free").</summary>
    public static bool IsTokenRouterFree(string id) =>
        id.EndsWith("-free", StringComparison.OrdinalIgnoreCase) || id.EndsWith(":free", StringComparison.OrdinalIgnoreCase);
}

/// <summary>One model at one provider, with the key to use.</summary>
public sealed record AiCandidate(AiProvider Provider, string Model, string ApiKey)
{
    public string Id => Provider.Name + ":" + Model;
}

/// <summary>
/// Sends the NPC prompt to the candidates in order (TokenRouter's free DeepSeek first, then
/// OpenRouter's free models when that key is set) and moves to the next one on errors, rate
/// limits (HTTP 429), timeouts or invalid JSON. A model that failed with a rate limit, server
/// error or timeout rests for 30 seconds. Only free models are ever used.
/// </summary>
public sealed class ModelRouter
{
    public const string ModelsEndpoint = "https://openrouter.ai/api/v1/models";

    /// <summary>
    /// OpenRouter models to try first when they are free (checked against the live list, so stale
    /// names are skipped); the other free models follow, largest first. The OPENROUTER_MODELS
    /// secret (comma-separated ids) can pin a different order without a redeploy.
    /// </summary>
    public static readonly string[] DefaultPriority = { "nvidia/nemotron-3-ultra-550b-a55b:free" };

    /// <summary>Families that usually handle Arabic and Sorani better, used to rank the rest.</summary>
    static readonly string[] s_FamilyRank = { "gemini", "gemma", "nemotron", "llama", "qwen", "deepseek", "mistral" };

    /// <summary>Free models that are not chat models, are too small for Sorani, or are short-lived "stealth" tests.</summary>
    static readonly string[] s_Excluded = { "lyria", "toolcall", "1.7b", "1b-", "embed", "guard", "stealth/" };

    public const int MaxAttempts = 3;
    public const int MaxTokens = 400;
    // Cloud Code kills a module call after 15 s: the first model gets up to 10 s (DeepSeek free
    // usually answers in 2-9 s) and the fallbacks share what is left of a 13 s budget.
    static readonly TimeSpan s_FirstAttemptTimeout = TimeSpan.FromSeconds(10);
    static readonly TimeSpan s_MinAttemptTime = TimeSpan.FromSeconds(2.5);
    static readonly TimeSpan s_TotalBudget = TimeSpan.FromSeconds(13);
    static readonly TimeSpan s_ModelListTtl = TimeSpan.FromMinutes(30);
    static readonly TimeSpan s_Cooldown = TimeSpan.FromSeconds(30);
    static readonly TimeSpan s_QuickFailure = TimeSpan.FromSeconds(2);
    static readonly TimeSpan s_RetryDelay = TimeSpan.FromSeconds(1);
    static readonly TimeSpan s_RetryBudget = TimeSpan.FromSeconds(5);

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

    /// <summary>
    /// Every model the server may use, in order: TokenRouter's free models (default: DeepSeek V4.1
    /// Flash 1017 Free), then OpenRouter's free models, largest first. A provider without a key is
    /// left out.
    /// </summary>
    public static async Task<List<AiCandidate>> CandidatesAsync(
        string? tokenRouterKey, IReadOnlyList<string>? tokenRouterModels,
        string? openRouterKey, IReadOnlyList<string>? openRouterPriority, CancellationToken ct)
    {
        var result = new List<AiCandidate>();
        if (!string.IsNullOrEmpty(tokenRouterKey))
        {
            foreach (var model in (tokenRouterModels ?? AiProvider.TokenRouterDefaultModels).Where(AiProvider.IsTokenRouterFree).Distinct())
                result.Add(new AiCandidate(AiProvider.TokenRouter, model, tokenRouterKey));
        }
        if (!string.IsNullOrEmpty(openRouterKey))
        {
            try
            {
                var free = await GetFreeModelsAsync(ct);
                foreach (var model in Order(free, openRouterPriority ?? DefaultPriority))
                    result.Add(new AiCandidate(AiProvider.OpenRouter, model, openRouterKey));
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                // The OpenRouter list is only the backup: go on without it.
            }
        }
        return result;
    }

    /// <summary>Asks the candidates in order until one gives a valid reply.</summary>
    public async Task<ChatResponse> CompleteAsync(ChatRequest request, IReadOnlyList<AiCandidate> candidates, CancellationToken ct)
    {
        if (candidates.Count == 0)
            return ChatResponse.Fail("no_free_models");

        var system = PromptBuilder.BuildSystem(request);
        var user = PromptBuilder.BuildUser(request);
        var started = DateTime.UtcNow;
        var attempts = 0;
        var lastError = "all_models_failed";
        var deadProviders = new HashSet<string>();
        var retried = new HashSet<string>();

        // Models that failed recently rest, but when every model rests they are tried anyway:
        // with one free model a single overload must not turn the AI off for everyone.
        var now = DateTime.UtcNow;
        var order = candidates.Where(c => !(s_Resting.TryGetValue(c.Id, out var until) && until > now)).ToList();
        if (order.Count == 0)
            order = candidates.ToList();

        for (var i = 0; i < order.Count; i++)
        {
            var candidate = order[i];
            var left = s_TotalBudget - (DateTime.UtcNow - started);
            if (attempts >= MaxAttempts || left < s_MinAttemptTime)
                break;
            if (deadProviders.Contains(candidate.Provider.Name))
                continue;
            attempts++;

            using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            attemptCts.CancelAfter(attempts == 1 && left > s_FirstAttemptTimeout ? s_FirstAttemptTimeout : left);
            var attemptStarted = DateTime.UtcNow;
            try
            {
                var (status, content) = await SendAsync(candidate, system, user, attemptCts.Token);
                if (status == HttpStatusCode.TooManyRequests || (int)status >= 500)
                {
                    lastError = status == HttpStatusCode.TooManyRequests ? "rate_limited" : "model_error";
                    // A quick "overloaded" answer (TokenRouter's free tier sends these now and
                    // then) usually clears up at once: try the same model once more.
                    var quick = DateTime.UtcNow - attemptStarted < s_QuickFailure;
                    if (quick && retried.Add(candidate.Id) && s_TotalBudget - (DateTime.UtcNow - started) > s_RetryBudget)
                    {
                        await Task.Delay(s_RetryDelay, ct);
                        i--;
                        continue;
                    }
                    s_Resting[candidate.Id] = DateTime.UtcNow + s_Cooldown;
                    continue;
                }
                if (status == HttpStatusCode.Unauthorized || status == HttpStatusCode.PaymentRequired || status == HttpStatusCode.Forbidden)
                {
                    // Wrong key or no quota at this provider: skip its other models, try the next provider.
                    deadProviders.Add(candidate.Provider.Name);
                    lastError = status == HttpStatusCode.Unauthorized ? "bad_key" : "no_credit";
                    continue;
                }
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
                reply.Model = candidate.Id;
                return reply;
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                s_Resting[candidate.Id] = DateTime.UtcNow + s_Cooldown;
                lastError = "timeout";
            }
            catch (HttpRequestException)
            {
                lastError = "network";
            }
        }
        return ChatResponse.Fail(lastError);
    }

    static async Task<(HttpStatusCode status, string? content)> SendAsync(AiCandidate candidate, string system, string user, CancellationToken ct)
    {
        // Some models (Gemma on several providers) reject a system message: send it inside the user turn.
        var merge = candidate.Model.Contains("gemma", StringComparison.OrdinalIgnoreCase);
        var messages = merge
            ? new JArray(new JObject { ["role"] = "user", ["content"] = system + "\n\n" + user })
            : new JArray(
                new JObject { ["role"] = "system", ["content"] = system },
                new JObject { ["role"] = "user", ["content"] = user });

        var body = new JObject
        {
            ["model"] = candidate.Model,
            ["messages"] = messages,
            ["max_tokens"] = MaxTokens,
            ["temperature"] = 0.9
        };
        // NPC lines need speed, not long thinking: each provider has its own switch for that.
        body.Merge(candidate.Provider.ExtraBody());

        using var message = new HttpRequestMessage(HttpMethod.Post, candidate.Provider.ChatEndpoint);
        message.Headers.TryAddWithoutValidation("Authorization", "Bearer " + candidate.ApiKey);
        if (candidate.Provider == AiProvider.OpenRouter)
        {
            message.Headers.TryAddWithoutValidation("HTTP-Referer", "https://kurdimart.game");
            message.Headers.TryAddWithoutValidation("X-Title", "KurdiMart Supermarket Simulator");
        }
        message.Content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json");

        using var response = await s_Http.SendAsync(message, ct);
        if (!response.IsSuccessStatusCode)
            return (response.StatusCode, null);

        var json = JObject.Parse(await response.Content.ReadAsStringAsync(ct));
        // A provider can answer 200 with an "error" object (for example an upstream rate limit).
        // OpenRouter's code is a number, TokenRouter's is text such as "insufficient_user_quota".
        if (json["error"] is JObject error)
        {
            var code = error["code"];
            var status = code?.Type == JTokenType.Integer ? code.Value<int>()
                : code?.ToString().Contains("quota", StringComparison.OrdinalIgnoreCase) == true ? 403
                : 500;
            return ((HttpStatusCode)status, null);
        }
        var content = json["choices"]?[0]?["message"]?.Value<string>("content");
        return (HttpStatusCode.OK, content);
    }
}
