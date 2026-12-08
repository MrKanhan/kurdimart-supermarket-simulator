using System;
using System.Collections.Generic;
using KurdiMart.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace KurdiMart.UI
{
    /// <summary>
    /// Draws every WorldLabel as a screen-space UI Toolkit label that follows its world position,
    /// so Kurdish and Arabic names are shaped by the same text engine as the rest of the UI.
    /// </summary>
    public sealed class WorldLabelOverlay
    {
        const float k_OcclusionInterval = 0.2f;

        sealed class Entry
        {
            public WorldLabel Source;
            public Label Label;
            public bool Occluded;
            public int Version;
            public int StyleVersion;
            public string StyleClass;
        }

        readonly VisualElement m_Container;
        readonly Action<VisualElement> m_ApplyFonts;
        readonly List<Entry> m_Entries = new List<Entry>();
        int m_SyncedCount = -1;
        float m_OcclusionTimer;
        bool m_TextsReady;

        public WorldLabelOverlay(VisualElement container, Action<VisualElement> applyFonts)
        {
            m_Container = container;
            m_ApplyFonts = applyFonts;
        }

        /// <summary>Sets every label's text in the current language.</summary>
        public void RefreshTexts()
        {
            m_TextsReady = true;
            foreach (var entry in m_Entries)
            {
                if (entry.Source != null)
                    entry.Label.text = entry.Source.GetText();
            }
        }

        public void Update(Camera camera)
        {
            if (m_Container == null || m_Container.panel == null || camera == null)
                return;

            SyncEntries();

            var cameraPosition = camera.transform.position;
            m_OcclusionTimer -= Time.unscaledDeltaTime;
            var checkOcclusion = m_OcclusionTimer <= 0f;
            if (checkOcclusion)
                m_OcclusionTimer = k_OcclusionInterval;

            foreach (var entry in m_Entries)
            {
                var source = entry.Source;
                if (source == null || !source.isActiveAndEnabled)
                {
                    SetVisible(entry.Label, false);
                    continue;
                }

                var position = source.transform.position;
                var distance = Vector3.Distance(cameraPosition, position);
                var viewport = camera.WorldToViewportPoint(position);
                var visible = distance <= source.MaxDistance
                              && viewport.z > 0.1f
                              && viewport.x > -0.2f && viewport.x < 1.2f
                              && viewport.y > -0.2f && viewport.y < 1.2f
                              && !string.IsNullOrEmpty(entry.Label.text);
                if (visible && source.FrontOnly && Vector3.Dot(source.transform.forward, cameraPosition - position) <= 0f)
                    visible = false;

                if (visible && source.CheckOcclusion && checkOcclusion)
                    entry.Occluded = Physics.Linecast(cameraPosition, position, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                if (source.CheckOcclusion && entry.Occluded)
                    visible = false;

                if (m_TextsReady && entry.Version != source.Version)
                {
                    entry.Version = source.Version;
                    entry.Label.text = source.GetText();
                    visible &= !string.IsNullOrEmpty(entry.Label.text);
                }

                if (entry.StyleVersion != source.StyleVersion)
                {
                    entry.StyleVersion = source.StyleVersion;
                    if (!string.IsNullOrEmpty(entry.StyleClass))
                        entry.Label.RemoveFromClassList(entry.StyleClass);
                    entry.StyleClass = source.StyleClass;
                    if (!string.IsNullOrEmpty(entry.StyleClass))
                        entry.Label.AddToClassList(entry.StyleClass);
                }

                SetVisible(entry.Label, visible);
                if (!visible)
                    continue;

                var panelPosition = RuntimePanelUtils.CameraTransformWorldToPanel(m_Container.panel, position, camera);
                entry.Label.style.left = panelPosition.x;
                entry.Label.style.top = panelPosition.y;
                // Fade out over the last quarter of the label's range.
                entry.Label.style.opacity = Mathf.Clamp01((source.MaxDistance - distance) / (source.MaxDistance * 0.25f));
            }
        }

        void SyncEntries()
        {
            var all = WorldLabel.All;
            if (WorldLabel.SetVersion == m_SyncedCount)
                return;

            m_SyncedCount = WorldLabel.SetVersion;
            m_Container.Clear();
            m_Entries.Clear();
            foreach (var source in all)
            {
                var label = new Label { pickingMode = PickingMode.Ignore };
                label.AddToClassList("world-label");
                if (source.Highlight)
                    label.AddToClassList("world-label--highlight");
                if (!string.IsNullOrEmpty(source.StyleClass))
                    label.AddToClassList(source.StyleClass);
                label.AddToClassList(UIFontSettings.BoldClass);
                if (m_TextsReady)
                    label.text = source.GetText();
                m_Container.Add(label);
                m_ApplyFonts?.Invoke(label);
                m_Entries.Add(new Entry { Source = source, Label = label, Version = source.Version, StyleVersion = source.StyleVersion, StyleClass = source.StyleClass });
            }
        }

        static void SetVisible(VisualElement element, bool visible)
        {
            var value = visible ? Visibility.Visible : Visibility.Hidden;
            if (element.style.visibility != value)
                element.style.visibility = value;
        }
    }
}
