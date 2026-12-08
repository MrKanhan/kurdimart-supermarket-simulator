using Microsoft.Extensions.Logging;
using Unity.Services.CloudCode.Apis;
using Unity.Services.CloudCode.Core;

namespace KurdiMartAI;

/// <summary>
/// Cloud Code endpoints for the AI NPCs. The provider keys are read from Secret Manager and never
/// leave the server:
/// - TOKENROUTER_API_KEY: main provider, TokenRouter (free DeepSeek V4.1 Flash 1017).
///   Optional TOKENROUTER_MODELS: comma-separated model ids (only ids ending in "free" are used).
/// - OPENROUTER_API_KEY: optional backup, OpenRouter's free models.
///   Optional OPENROUTER_MODELS: comma-separated priority list.
/// </summary>
public class NpcChat
{
    static readonly TimeSpan s_SecretTtl = TimeSpan.FromMinutes(10);
    static Secrets s_Secrets = new();
    static DateTime s_SecretsFetched = DateTime.MinValue;
    static readonly SemaphoreSlim s_SecretLock = new(1, 1);
    static readonly Random s_Random = new();

    sealed class Secrets
    {
        public string? TokenRouterKey;
        public string[]? TokenRouterModels;
        public string? OpenRouterKey;
        public string[]? OpenRouterModels;

        public bool HasKey => !string.IsNullOrEmpty(TokenRouterKey) || !string.IsNullOrEmpty(OpenRouterKey);
    }

    readonly IGameApiClient m_Api;
    readonly ILogger<NpcChat> m_Logger;

    public NpcChat(IGameApiClient api, ILogger<NpcChat> logger)
    {
        m_Api = api;
        m_Logger = logger;
    }

    [CloudCodeFunction("Chat")]
    public async Task<ChatResponse> Chat(IExecutionContext context, ChatRequest request)
    {
        if (request == null)
            return ChatResponse.Fail("bad_request");
        PromptBuilder.Sanitize(request);

        var cacheKey = ReplyCache.KeyFor(request);
        if (cacheKey != null)
        {
            var cached = ReplyCache.TryServe(cacheKey, s_Random);
            if (cached != null)
                return cached;
        }

        if (!RateLimiter.TryAcquire(context.PlayerId ?? "anonymous", DateTime.UtcNow))
            return ChatResponse.Fail("player_rate_limited");

        var secrets = await LoadSecretsAsync(context);
        if (!secrets.HasKey)
            return ChatResponse.Fail("no_key");

        try
        {
            // Cloud Code stops a module call after 15 s.
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(14));
            var candidates = await CandidatesAsync(secrets, cts.Token);
            var reply = await new ModelRouter().CompleteAsync(request, candidates, cts.Token);
            if (reply.Ok && cacheKey != null)
                ReplyCache.Store(cacheKey, reply);
            if (!reply.Ok)
                m_Logger.LogWarning("NPC chat failed: {Error}", reply.Error);
            return reply;
        }
        catch (Exception e)
        {
            m_Logger.LogError(e, "NPC chat crashed");
            return ChatResponse.Fail("server_error");
        }
    }

    /// <summary>Is the AI configured, and which models would it use? Spends no tokens.</summary>
    [CloudCodeFunction("Status")]
    public async Task<AiStatus> Status(IExecutionContext context)
    {
        var secrets = await LoadSecretsAsync(context);
        var status = new AiStatus { HasKey = secrets.HasKey };
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var candidates = await CandidatesAsync(secrets, cts.Token);
            status.FreeModels = candidates.Count;
            status.Models = candidates.Take(8).Select(c => c.Id).ToList();
        }
        catch (Exception e)
        {
            m_Logger.LogWarning(e, "Model list failed");
        }
        return status;
    }

    static Task<List<AiCandidate>> CandidatesAsync(Secrets secrets, CancellationToken ct) =>
        ModelRouter.CandidatesAsync(secrets.TokenRouterKey, secrets.TokenRouterModels, secrets.OpenRouterKey, secrets.OpenRouterModels, ct);

    async Task<Secrets> LoadSecretsAsync(IExecutionContext context)
    {
        // A missing key is fetched again on every call, so a newly added secret works at once.
        if (DateTime.UtcNow - s_SecretsFetched < s_SecretTtl && s_Secrets.HasKey)
            return s_Secrets;
        await s_SecretLock.WaitAsync();
        try
        {
            if (DateTime.UtcNow - s_SecretsFetched < s_SecretTtl && s_Secrets.HasKey)
                return s_Secrets;
            s_Secrets = new Secrets
            {
                TokenRouterKey = await TryGetSecret(context, AiProvider.TokenRouter.KeySecret),
                TokenRouterModels = SplitList(await TryGetSecret(context, AiProvider.TokenRouter.ModelsSecret)),
                OpenRouterKey = await TryGetSecret(context, AiProvider.OpenRouter.KeySecret),
                OpenRouterModels = SplitList(await TryGetSecret(context, AiProvider.OpenRouter.ModelsSecret))
            };
            s_SecretsFetched = DateTime.UtcNow;
            return s_Secrets;
        }
        finally
        {
            s_SecretLock.Release();
        }
    }

    static string[]? SplitList(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : value.Split(new[] { ',', '\n', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    async Task<string?> TryGetSecret(IExecutionContext context, string name)
    {
        try
        {
            var secret = await m_Api.SecretManager.GetSecret(context, name);
            return secret?.Value?.Trim();
        }
        catch (Exception)
        {
            // Missing secret: that provider stays off; with no key at all the game uses pre-written lines.
            return null;
        }
    }
}
