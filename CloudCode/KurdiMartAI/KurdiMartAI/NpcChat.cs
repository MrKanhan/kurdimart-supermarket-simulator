using Microsoft.Extensions.Logging;
using Unity.Services.CloudCode.Apis;
using Unity.Services.CloudCode.Core;

namespace KurdiMartAI;

/// <summary>
/// Cloud Code endpoints for the AI NPCs. The OpenRouter key is read from Secret Manager
/// (OPENROUTER_API_KEY) and never leaves the server. Optional secret OPENROUTER_MODELS holds a
/// comma-separated model priority list.
/// </summary>
public class NpcChat
{
    public const string KeySecret = "OPENROUTER_API_KEY";
    public const string ModelsSecret = "OPENROUTER_MODELS";

    static readonly TimeSpan s_SecretTtl = TimeSpan.FromMinutes(10);
    static string? s_Key;
    static string[]? s_Priority;
    static DateTime s_SecretsFetched = DateTime.MinValue;
    static readonly SemaphoreSlim s_SecretLock = new(1, 1);
    static readonly Random s_Random = new();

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

        await LoadSecretsAsync(context);
        if (string.IsNullOrEmpty(s_Key))
            return ChatResponse.Fail("no_key");

        try
        {
            // Cloud Code stops a module call after 15 s.
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(14));
            var reply = await new ModelRouter(s_Key).CompleteAsync(request, s_Priority ?? ModelRouter.DefaultPriority, cts.Token);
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

    /// <summary>Is the AI configured? Spends no tokens.</summary>
    [CloudCodeFunction("Status")]
    public async Task<AiStatus> Status(IExecutionContext context)
    {
        await LoadSecretsAsync(context);
        var status = new AiStatus { HasKey = !string.IsNullOrEmpty(s_Key) };
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var free = await ModelRouter.GetFreeModelsAsync(cts.Token);
            status.FreeModels = free.Count;
            status.Models = ModelRouter.Order(free, s_Priority ?? ModelRouter.DefaultPriority).Take(8).ToList();
        }
        catch (Exception e)
        {
            m_Logger.LogWarning(e, "Model list failed");
        }
        return status;
    }

    async Task LoadSecretsAsync(IExecutionContext context)
    {
        if (DateTime.UtcNow - s_SecretsFetched < s_SecretTtl && !string.IsNullOrEmpty(s_Key))
            return;
        await s_SecretLock.WaitAsync();
        try
        {
            if (DateTime.UtcNow - s_SecretsFetched < s_SecretTtl && !string.IsNullOrEmpty(s_Key))
                return;
            s_Key = await TryGetSecret(context, KeySecret);
            var models = await TryGetSecret(context, ModelsSecret);
            s_Priority = string.IsNullOrWhiteSpace(models)
                ? null
                : models.Split(new[] { ',', '\n', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            s_SecretsFetched = DateTime.UtcNow;
        }
        finally
        {
            s_SecretLock.Release();
        }
    }

    async Task<string?> TryGetSecret(IExecutionContext context, string name)
    {
        try
        {
            var secret = await m_Api.SecretManager.GetSecret(context, name);
            return secret?.Value?.Trim();
        }
        catch (Exception)
        {
            // Missing secret: the AI stays off and the game uses pre-written lines.
            return null;
        }
    }
}
