using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace KurdiMartAI;

/// <summary>
/// Turns a model's raw text into a validated ChatResponse. Free models often wrap the JSON in
/// markdown, add reasoning before it, or use wrong values, so this is forgiving about the wrapping
/// and strict about the content.
/// </summary>
public static class ReplyParser
{
    public const int MaxReplyLength = 300;

    static readonly Regex s_Think = new(@"<think>.*?</think>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
    static readonly Regex s_ArabicScript = new(@"[؀-ۿ]");

    public static ChatResponse? Parse(string? raw, string requestedLanguage)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        var text = s_Think.Replace(raw, string.Empty);
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start < 0 || end <= start)
            return null;

        JObject json;
        try
        {
            json = JObject.Parse(text.Substring(start, end - start + 1));
        }
        catch (Exception)
        {
            return null;
        }

        var reply = (json.Value<string>("reply") ?? string.Empty).Trim();
        reply = reply.Replace("\n", " ").Replace("\r", " ");
        if (reply.Length == 0)
            return null;
        if (reply.Length > MaxReplyLength)
            reply = reply.Substring(0, MaxReplyLength).TrimEnd() + "…";

        var language = Pick(json.Value<string>("language"), PromptBuilder.Languages, requestedLanguage);
        // Arabic and Sorani replies must actually be in Arabic script; an English reply to a
        // Kurdish request is still usable, but a "ckb" label on Latin text is not trusted.
        var hasArabicScript = s_ArabicScript.IsMatch(reply);
        if ((language == "ar" || language == "ckb") && !hasArabicScript)
            language = "en";
        if (language == "en" && hasArabicScript)
            language = requestedLanguage == "en" ? "ar" : requestedLanguage;

        int delta;
        try
        {
            delta = json["reputation_delta"]?.Type switch
            {
                JTokenType.Integer => json.Value<int>("reputation_delta"),
                JTokenType.Float => (int)Math.Round(json.Value<double>("reputation_delta")),
                JTokenType.String => int.TryParse(json.Value<string>("reputation_delta"), out var parsed) ? parsed : 0,
                _ => 0
            };
        }
        catch (Exception)
        {
            delta = 0;
        }

        return new ChatResponse
        {
            Ok = true,
            Reply = reply,
            Emotion = Pick(json.Value<string>("emotion"), PromptBuilder.Emotions, "neutral"),
            Action = Pick(json.Value<string>("action"), PromptBuilder.Actions, "none"),
            ReputationDelta = Math.Clamp(delta, -5, 3),
            Language = language
        };
    }

    static string Pick(string? value, string[] allowed, string fallback)
    {
        var clean = (value ?? string.Empty).Trim().ToLowerInvariant();
        return Array.IndexOf(allowed, clean) >= 0 ? clean : fallback;
    }

    /// <summary>
    /// Server-side profanity mask (English). The prompt already forbids swearing when the filter
    /// is on; this catches what slips through. The game masks again on the client.
    /// </summary>
    static readonly Regex s_Swears = new(
        @"\b(f+u+c+k+\w*|sh+i+t+\w*|bitch\w*|bastard\w*|asshole\w*|ass\b|damn\w*|crap\w*|hell\b|dick\w*|piss\w*|wtf)\b",
        RegexOptions.IgnoreCase);

    public static string MaskProfanity(string text) =>
        s_Swears.Replace(text, m => m.Value[0] + new string('*', Math.Max(1, m.Value.Length - 1)));
}
