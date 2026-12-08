using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.CloudCode;
using Unity.Services.Core;
using UnityEngine;

namespace KurdiMart.Dialogue
{
    /// <summary>
    /// Calls the KurdiMartAI Cloud Code module (the AI proxy). Signs in anonymously with Unity
    /// Authentication on first use. Every call has a timeout; after repeated failures the AI rests
    /// for a while and NPCs use pre-written lines, so the game never waits on the network.
    /// The OpenRouter key is never in the client: only the server knows it.
    /// </summary>
    public static class AiChatClient
    {
        public const string Module = "KurdiMartAI";
        // The server gives up after 13 s (Cloud Code stops calls at 15 s); allow for the network.
        const float k_TimeoutSeconds = 17f;
        const int k_FailuresBeforeRest = 3;
        const float k_RestSeconds = 90f;

        static Task<bool> s_Init;
        static int s_Failures;
        static float s_RestUntil;

        /// <summary>The last error code from the server or the network ("" when the last call worked).</summary>
        public static string LastError { get; private set; } = string.Empty;

        /// <summary>The model that answered last (for the debug line in the chat panel).</summary>
        public static string LastModel { get; private set; } = string.Empty;

        public static event Action AvailabilityChanged;

        // Domain reload is disabled in this project, so static state must be reset on every Play.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Init = null;
            s_Failures = 0;
            s_RestUntil = 0f;
            LastError = string.Empty;
            LastModel = string.Empty;
            AvailabilityChanged = null;
        }

        /// <summary>False while the AI rests after failures (NPCs use pre-written lines).</summary>
        public static bool Available => Time.unscaledTime >= s_RestUntil;

        /// <summary>Signs in to Unity Gaming Services once. Safe to call many times.</summary>
        public static Task<bool> EnsureSignedInAsync()
        {
            if (s_Init == null || (s_Init.IsCompleted && !s_Init.Result))
                s_Init = SignInAsync();
            return s_Init;
        }

        static async Task<bool> SignInAsync()
        {
            try
            {
                if (UnityServices.State == ServicesInitializationState.Uninitialized)
                    await UnityServices.InitializeAsync();
                else
                {
                    while (UnityServices.State == ServicesInitializationState.Initializing)
                        await Task.Yield();
                }
                if (!AuthenticationService.Instance.IsSignedIn)
                    await AuthenticationService.Instance.SignInAnonymouslyAsync();
                return AuthenticationService.Instance.IsSignedIn;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[AiChat] Unity services sign-in failed, NPCs use pre-written lines: {e.Message}");
                return false;
            }
        }

        /// <summary>Asks the AI. Returns null when it is unavailable or the reply is unusable.</summary>
        public static async Task<AiChatResponse> ChatAsync(AiChatRequest request, CancellationToken ct)
        {
            if (!Available)
                return null;
            try
            {
                var call = ChatCoreAsync(request);
                var timeout = Task.Delay(TimeSpan.FromSeconds(k_TimeoutSeconds), ct);
                var finished = await Task.WhenAny(call, timeout);
                if (finished != call)
                {
                    ObserveLater(call);
                    if (ct.IsCancellationRequested)
                        return null;
                    return Fail("timeout");
                }

                var response = await call;
                if (response == null || !response.Ok || string.IsNullOrWhiteSpace(response.Reply))
                    return Fail(response != null ? response.Error : "empty");

                Succeed();
                LastModel = response.Model ?? string.Empty;
                return response;
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            catch (CloudCodeRateLimitedException)
            {
                return Fail("cloud_code_rate_limited");
            }
            catch (Exception e)
            {
                return Fail(e.GetType().Name + ": " + e.Message);
            }
        }

        static async Task<AiChatResponse> ChatCoreAsync(AiChatRequest request)
        {
            if (!await EnsureSignedInAsync())
                return new AiChatResponse { Ok = false, Error = "not_signed_in" };
            var args = new Dictionary<string, object> { { "request", request } };
            return await CloudCodeService.Instance.CallModuleEndpointAsync<AiChatResponse>(Module, "Chat", args);
        }

        /// <summary>Is the module deployed and the key set? Uses no AI tokens.</summary>
        public static async Task<AiStatusResponse> StatusAsync()
        {
            try
            {
                if (!await EnsureSignedInAsync())
                    return null;
                return await CloudCodeService.Instance.CallModuleEndpointAsync<AiStatusResponse>(Module, "Status", new Dictionary<string, object>());
            }
            catch (Exception e)
            {
                LastError = e.Message;
                return null;
            }
        }

        static AiChatResponse Fail(string error)
        {
            LastError = string.IsNullOrEmpty(error) ? "unknown" : error;
            s_Failures++;
            // A missing key or module will not fix itself in a minute: rest longer.
            var permanent = LastError == "no_key" || LastError == "bad_key" || LastError.Contains("NotFound") || LastError.Contains("not_signed_in");
            if (s_Failures >= k_FailuresBeforeRest || permanent)
            {
                s_RestUntil = Time.unscaledTime + (permanent ? k_RestSeconds * 4f : k_RestSeconds);
                s_Failures = 0;
                Debug.LogWarning($"[AiChat] AI paused, NPCs use pre-written lines for a while. Last error: {LastError}");
                AvailabilityChanged?.Invoke();
            }
            return null;
        }

        static void Succeed()
        {
            var wasResting = s_RestUntil > 0f;
            s_Failures = 0;
            s_RestUntil = 0f;
            LastError = string.Empty;
            if (wasResting)
                AvailabilityChanged?.Invoke();
        }

        static void ObserveLater(Task task) =>
            task.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
    }
}
