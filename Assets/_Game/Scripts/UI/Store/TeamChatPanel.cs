using System;
using KurdiMart.Localization;
using KurdiMart.Net;
using UnityEngine;
using UnityEngine.UIElements;

namespace KurdiMart.UI.Store
{
    /// <summary>
    /// Team chat (Enter, or the touch "Chat" button): type a line for every player in the store, or
    /// tap a quick emote. Lines appear in the chat feed and over the sender's head.
    /// </summary>
    public sealed class TeamChatPanel : HudPanel
    {
        readonly TextField m_Field;
        readonly VisualElement m_Emotes;
        readonly Button[] m_EmoteButtons;

        /// <summary>When the panel closed (the Enter that sent a line must not open it again).</summary>
        public float ClosedTime { get; private set; } = -99f;

        public TeamChatPanel(VisualElement root, Action<VisualElement> applyFonts) : base(root, applyFonts)
        {
            if (root == null)
                return;
            m_Field = Q<TextField>("teamChatField");
            m_Emotes = Q<VisualElement>("teamChatEmotes");
            m_Field.maxLength = NetworkPlayer.MaxChatLength;
            // Enter sends; KeyDown runs before the text field would insert anything.
            m_Field.RegisterCallback<KeyDownEvent>(OnKeyDown, TrickleDown.TrickleDown);
            Q<Button>("teamChatSend").clicked += Send;

            m_EmoteButtons = new Button[NetworkPlayer.EmoteKeys.Length];
            for (var i = 0; i < m_EmoteButtons.Length; i++)
            {
                var emote = i;
                var button = new Button(() => SendEmote(emote));
                button.AddToClassList("km-button");
                button.AddToClassList("team-chat__emote");
                button.AddToClassList(UIFontSettings.BoldClass);
                m_Emotes.Add(button);
                m_EmoteButtons[i] = button;
            }
        }

        public void Open()
        {
            if (Root == null)
                return;
            Show();
            RefreshTexts();
            m_Field.SetValueWithoutNotify(string.Empty);
            m_Field.schedule.Execute(() => m_Field.Focus());
        }

        protected override void OnClosed()
        {
            ClosedTime = Time.unscaledTime;
            m_Field?.Blur();
        }

        public override void RefreshTexts()
        {
            if (Root == null)
                return;
            m_Field.textEdition.placeholder = Loc.Get("teamchat.placeholder");
            for (var i = 0; i < m_EmoteButtons.Length; i++)
                m_EmoteButtons[i].text = Loc.Get(NetworkPlayer.EmoteKeys[i]);
            ApplyFonts?.Invoke(Root);
        }

        void OnKeyDown(KeyDownEvent evt)
        {
            if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
            {
                evt.StopPropagation();
                Send();
            }
            else if (evt.keyCode == KeyCode.Escape)
            {
                evt.StopPropagation();
                Close();
            }
        }

        void Send()
        {
            var text = m_Field.value;
            if (!string.IsNullOrWhiteSpace(text))
                NetworkPlayer.Local?.SendChat(text);
            Close();
        }

        void SendEmote(int emote)
        {
            NetworkPlayer.Local?.SendEmote(emote);
            Close();
        }
    }
}
