using System;
using System.Collections.Generic;
using KurdiMart.Core;
using KurdiMart.Customers;
using KurdiMart.Dialogue;
using KurdiMart.Economy;
using KurdiMart.Localization;
using KurdiMart.Voice;
using UnityEngine;
using UnityEngine.UIElements;

namespace KurdiMart.UI.Store
{
    /// <summary>
    /// Talking to a customer: the conversation (AI or pre-written replies), quick-chat buttons,
    /// rude actions (get out / push / rob) and free typing. Every player sees the same lines.
    /// </summary>
    public sealed class NpcChatPanel : HudPanel
    {
        const float k_MaxDistance = 7f;

        static readonly QuickChat[] s_Friendly = { QuickChat.Hello, QuickChat.NeedBag, QuickChat.PriceTotal, QuickChat.OutOfStock, QuickChat.ThankYou };
        static readonly QuickChat[] s_Rude = { QuickChat.GetOut, QuickChat.Shove, QuickChat.Rob };
        static readonly string[] s_EmotionClasses = { "chat-avatar--neutral", "chat-avatar--happy", "chat-avatar--angry", "chat-avatar--confused", "chat-avatar--laughing" };

        readonly Label m_Avatar;
        readonly Label m_Name;
        readonly Label m_Info;
        readonly Label m_AiBadge;
        readonly ScrollView m_Messages;
        readonly Label m_Thinking;
        readonly VisualElement m_Quick;
        readonly TextField m_Input;
        readonly Button m_Mic;
        readonly Label m_VoiceStatus;
        readonly Dictionary<QuickChat, Button> m_QuickButtons = new Dictionary<QuickChat, Button>();

        const float k_VoiceMessageSeconds = 4.5f;
        string m_VoiceMessage;
        float m_VoiceMessageUntil;
        bool m_VoiceMessageIsError;
        bool m_DownloadAsked;
        string m_ShownVoiceText;

        Customer m_Customer;
        Func<Transform> m_Player;
        int m_ShownLines;
        CustomerEmotion m_LastEmotion = (CustomerEmotion)255;
        long m_LastTotal = -1;

        public Customer Customer => m_Customer;

        public NpcChatPanel(VisualElement root, Action<VisualElement> applyFonts, Func<Transform> player) : base(root, applyFonts)
        {
            m_Player = player;
            if (root == null)
                return;
            m_Avatar = Q<Label>("chatAvatar");
            m_Name = Q<Label>("chatName");
            m_Info = Q<Label>("chatInfo");
            m_AiBadge = Q<Label>("chatAiBadge");
            m_Messages = Q<ScrollView>("chatMessages");
            m_Thinking = Q<Label>("chatThinking");
            m_Quick = Q<VisualElement>("chatQuick");
            m_Input = Q<TextField>("chatInput");
            m_Mic = Q<Button>("chatMic");
            m_VoiceStatus = Q<Label>("chatVoiceStatus");
            Q<Button>("chatClose").clicked += Close;
            Q<Button>("chatSend").clicked += SendTyped;
            if (m_Mic != null)
                m_Mic.clicked += OnMicClicked;

            // Enter sends; the field keeps focus for the next line.
            m_Input.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.character == '\n')
                {
                    SendTyped();
                    e.StopPropagation();
                    m_Input.schedule.Execute(() => m_Input.Focus());
                }
            }, TrickleDown.TrickleDown);

            foreach (var quick in s_Friendly)
                AddQuickButton(quick, false);
            foreach (var quick in s_Rude)
                AddQuickButton(quick, true);

            NpcChatLog.LineAdded += OnLineAdded;
            NpcChatLog.ThinkingChanged += OnThinkingChanged;
            AiChatClient.AvailabilityChanged += RefreshBadge;
            SpeechInput.Recognized += OnSpeechRecognized;
            SpeechInput.Failed += OnSpeechFailed;
        }

        /// <summary>Called when the HUD goes away.</summary>
        public void Dispose()
        {
            NpcChatLog.LineAdded -= OnLineAdded;
            NpcChatLog.ThinkingChanged -= OnThinkingChanged;
            AiChatClient.AvailabilityChanged -= RefreshBadge;
            SpeechInput.Recognized -= OnSpeechRecognized;
            SpeechInput.Failed -= OnSpeechFailed;
        }

        void AddQuickButton(QuickChat quick, bool rude)
        {
            var button = new Button(() => SendQuick(quick));
            button.AddToClassList("chat-quick__button");
            if (rude)
                button.AddToClassList("chat-quick__button--rude");
            m_Quick.Add(button);
            m_QuickButtons[quick] = button;
        }

        public void Open(Customer customer)
        {
            if (Root == null || customer == null)
                return;
            m_Customer = customer;
            m_ShownLines = 0;
            m_LastEmotion = (CustomerEmotion)255;
            m_Messages.Clear();
            m_Input.value = string.Empty;
            Show();
            RefreshTexts();
            foreach (var line in NpcChatLog.For(customer.NetworkObjectId))
                AddBubble(line);
            UpdateThinking();
            _ = AiChatClient.EnsureSignedInAsync();
            m_Input.schedule.Execute(() => m_Input.Focus()).ExecuteLater(50);
        }

        protected override void OnClosed()
        {
            SpeechInput.Cancel();
            m_VoiceMessage = null;
            if (m_Customer != null && m_Customer.IsSpawned)
                m_Customer.RequestStopTalking();
            m_Customer = null;
            m_Input?.Blur();
        }

        public override void Tick()
        {
            if (m_Customer == null || !m_Customer.IsSpawned)
            {
                Close();
                return;
            }
            var player = m_Player?.Invoke();
            if (player != null && Vector3.Distance(player.position, m_Customer.transform.position) > k_MaxDistance)
            {
                Close();
                return;
            }

            var emotion = m_Customer.Emotion;
            if (emotion != m_LastEmotion)
            {
                m_LastEmotion = emotion;
                for (var i = 0; i < s_EmotionClasses.Length; i++)
                    m_Avatar.EnableInClassList(s_EmotionClasses[i], i == (int)emotion);
                RefreshInfo();
            }

            var total = m_Customer.CurrentTotal();
            if (total != m_LastTotal)
            {
                m_LastTotal = total;
                var priceButton = m_QuickButtons[QuickChat.PriceTotal];
                priceButton.text = Loc.Format("chat.q_price", Money.Format(total));
                priceButton.EnableInClassList(Hidden, total <= 0);
            }
            foreach (var quick in s_Rude)
                m_QuickButtons[quick].SetEnabled(!m_Customer.IsLeaving);
            UpdateVoice();
        }

        // ---------- voice input ----------

        void OnMicClicked()
        {
            var language = Loc.CurrentCode;
            var state = SpeechInput.State;
            if (state == SpeechState.Unavailable)
            {
                ShowVoiceMessage("chat.mic_unavailable", true);
                return;
            }
            if (!SpeechInput.Supports(language))
            {
                ShowVoiceMessage("chat.mic_no_kurdish", true);
                return;
            }
            // The first tap explains the one-time download; the second one starts it.
            if (state == SpeechState.NeedsDownload && !m_DownloadAsked)
            {
                m_DownloadAsked = true;
                ShowVoiceMessage("chat.mic_download", false);
                return;
            }
            m_VoiceMessage = null;
            SpeechInput.Toggle(language);
        }

        void OnSpeechRecognized(string text)
        {
            if (!IsOpen || m_Customer == null)
                return;
            m_VoiceMessage = null;
            m_Customer.RequestPlayerChat(text, QuickChat.None, GameSettings.PlayerName, Loc.CurrentCode);
        }

        void OnSpeechFailed(string key)
        {
            if (IsOpen)
                ShowVoiceMessage(key, true);
        }

        void ShowVoiceMessage(string key, bool error)
        {
            m_VoiceMessage = key;
            m_VoiceMessageIsError = error;
            m_VoiceMessageUntil = Time.unscaledTime + k_VoiceMessageSeconds;
            UpdateVoice();
        }

        void UpdateVoice()
        {
            if (m_Mic == null || m_VoiceStatus == null)
                return;
            var state = SpeechInput.State;
            var language = Loc.CurrentCode;
            m_Mic.EnableInClassList("chat-mic--listening", state == SpeechState.Listening);
            m_Mic.EnableInClassList("chat-mic--busy", state == SpeechState.Downloading || state == SpeechState.Recognizing);
            m_Mic.EnableInClassList("chat-mic--off", state == SpeechState.Unavailable || !SpeechInput.Supports(language));

            string text = null;
            var listening = false;
            var error = false;
            switch (state)
            {
                case SpeechState.Listening:
                    text = Loc.Get("chat.mic_listening");
                    listening = true;
                    break;
                case SpeechState.Recognizing:
                    text = Loc.Get("chat.mic_working");
                    break;
                case SpeechState.Downloading:
                    text = Loc.Format("chat.mic_downloading", Mathf.FloorToInt(SpeechInput.Progress * 100f));
                    break;
            }
            if (text == null && m_VoiceMessage != null)
            {
                if (Time.unscaledTime < m_VoiceMessageUntil || m_VoiceMessage == "chat.mic_download")
                {
                    text = Loc.Get(m_VoiceMessage);
                    error = m_VoiceMessageIsError;
                }
                else
                {
                    m_VoiceMessage = null;
                }
            }

            if (text == m_ShownVoiceText)
                return;
            m_ShownVoiceText = text;
            m_VoiceStatus.text = text ?? string.Empty;
            m_VoiceStatus.EnableInClassList(Hidden, text == null);
            m_VoiceStatus.EnableInClassList("chat-voice-status--listening", listening);
            m_VoiceStatus.EnableInClassList("chat-voice-status--error", error);
            ApplyFonts?.Invoke(m_VoiceStatus);
        }

        public override void RefreshTexts()
        {
            if (Root == null)
                return;
            foreach (var pair in m_QuickButtons)
                pair.Value.text = Loc.Get(FallbackLines.QuickKey(pair.Key));
            m_LastTotal = -1;
            m_Input.textEdition.placeholder = Loc.Get("chat.placeholder");
            if (m_Customer == null)
                return;
            var profile = m_Customer.Profile;
            m_Name.text = profile.DisplayName;
            var name = profile.DisplayName;
            m_Avatar.text = string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1);
            RefreshInfo();
            RefreshBadge();
            ApplyFonts?.Invoke(Root);
        }

        void RefreshInfo()
        {
            if (m_Customer == null || m_Info == null)
                return;
            var profile = m_Customer.Profile;
            var label = profile.Personality != null ? profile.Personality.DisplayLabel : Loc.Get("chat.customer");
            m_Info.text = Loc.Format("chat.info", label, profile.Age, profile.MoodLabel);
        }

        void RefreshBadge()
        {
            if (m_AiBadge == null)
                return;
            var on = AiChatClient.Available;
            m_AiBadge.text = Loc.Get(on ? "chat.ai_on" : "chat.ai_off");
            m_AiBadge.EnableInClassList("chat-ai-badge--off", !on);
        }

        void SendQuick(QuickChat quick)
        {
            if (m_Customer == null)
                return;
            m_Customer.RequestPlayerChat(string.Empty, quick, GameSettings.PlayerName, Loc.CurrentCode);
        }

        void SendTyped()
        {
            if (m_Customer == null || m_Input == null)
                return;
            var text = m_Input.value?.Trim();
            if (string.IsNullOrEmpty(text))
                return;
            m_Input.value = string.Empty;
            m_Customer.RequestPlayerChat(text, QuickChat.None, GameSettings.PlayerName, Loc.CurrentCode);
        }

        void OnLineAdded(ChatLine line)
        {
            if (!IsOpen || m_Customer == null || line.NpcId != m_Customer.NetworkObjectId)
                return;
            AddBubble(line);
        }

        void AddBubble(ChatLine line)
        {
            var row = new VisualElement();
            row.AddToClassList("chat-row");
            row.AddToClassList(line.FromNpc ? "chat-row--npc" : "chat-row--player");
            var bubble = new VisualElement();
            bubble.AddToClassList("chat-bubble");
            bubble.AddToClassList(line.FromNpc ? "chat-bubble--npc" : "chat-bubble--player");
            if (line.FromNpc && line.Emotion == CustomerEmotion.Angry)
                bubble.AddToClassList("chat-bubble--angry");
            var speaker = new Label(line.Speaker);
            speaker.AddToClassList("chat-bubble__speaker");
            speaker.AddToClassList(UIFontSettings.BoldClass);
            var text = new Label(line.Text);
            text.AddToClassList("chat-bubble__text");
            bubble.Add(speaker);
            bubble.Add(text);
            row.Add(bubble);
            m_Messages.Add(row);
            ApplyFonts?.Invoke(row);
            m_ShownLines++;
            // Scroll to the newest line once it has been laid out.
            m_Messages.schedule.Execute(() => m_Messages.scrollOffset = new Vector2(0f, float.MaxValue)).ExecuteLater(30);
        }

        void OnThinkingChanged(ulong npcId, bool thinking)
        {
            if (IsOpen && m_Customer != null && npcId == m_Customer.NetworkObjectId)
                UpdateThinking();
        }

        void UpdateThinking()
        {
            if (m_Thinking == null || m_Customer == null)
                return;
            var thinking = NpcChatLog.IsThinking(m_Customer.NetworkObjectId);
            m_Thinking.text = Loc.Format("chat.thinking", m_Customer.Profile.DisplayName);
            m_Thinking.EnableInClassList(Hidden, !thinking);
        }
    }
}
