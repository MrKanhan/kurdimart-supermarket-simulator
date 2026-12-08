#if UNITY_ANDROID
using System.IO;
using System.Xml;
using UnityEditor.Android;
using UnityEngine;

namespace KurdiMart.EditorTools
{
    /// <summary>
    /// Android 11+ hides other apps' services unless the manifest lists them in &lt;queries&gt;.
    /// Adds the text-to-speech engine (TTS_SERVICE) for NPC voices and the speech recognizer
    /// (RecognitionService) plus the microphone permission for the player's voice chat.
    /// Runs on every Android build; changes only the generated Gradle project.
    /// </summary>
    sealed class KMAndroidManifestPatch : IPostGenerateGradleAndroidProject
    {
        const string k_AndroidNs = "http://schemas.android.com/apk/res/android";
        static readonly string[] k_QueryActions = { "android.intent.action.TTS_SERVICE", "android.speech.RecognitionService" };
        static readonly string[] k_Permissions = { "android.permission.RECORD_AUDIO" };

        public int callbackOrder => 10;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            var manifestPath = Path.Combine(path, "src", "main", "AndroidManifest.xml");
            if (!File.Exists(manifestPath))
            {
                Debug.LogWarning("[KurdiMart] AndroidManifest.xml not found, NPC voices may not work on Android 11+: " + manifestPath);
                return;
            }

            var document = new XmlDocument();
            document.Load(manifestPath);
            var manifest = document.DocumentElement;
            if (manifest == null)
                return;

            var queries = manifest["queries"] ?? (XmlElement)manifest.AppendChild(document.CreateElement("queries"));
            var changed = false;
            foreach (var action in k_QueryActions)
            {
                if (HasAction(queries, action))
                    continue;
                var intent = document.CreateElement("intent");
                var element = document.CreateElement("action");
                element.Attributes.Append(AndroidName(document, action));
                intent.AppendChild(element);
                queries.AppendChild(intent);
                changed = true;
            }
            foreach (var permission in k_Permissions)
            {
                if (HasPermission(manifest, permission))
                    continue;
                var element = document.CreateElement("uses-permission");
                element.Attributes.Append(AndroidName(document, permission));
                manifest.InsertBefore(element, manifest.FirstChild);
                changed = true;
            }
            if (changed)
                document.Save(manifestPath);
        }

        /// <summary>An android:name attribute with the right prefix and namespace.</summary>
        static XmlAttribute AndroidName(XmlDocument document, string value)
        {
            var attribute = document.CreateAttribute("android", "name", k_AndroidNs);
            attribute.Value = value;
            return attribute;
        }

        static bool HasPermission(XmlElement manifest, string permission)
        {
            foreach (XmlNode child in manifest.ChildNodes)
            {
                if (child is XmlElement element && element.LocalName == "uses-permission" && element.GetAttribute("name", k_AndroidNs) == permission)
                    return true;
            }
            return false;
        }

        static bool HasAction(XmlElement queries, string action)
        {
            foreach (XmlNode intent in queries.ChildNodes)
            {
                foreach (XmlNode child in intent.ChildNodes)
                {
                    if (child is XmlElement element && element.LocalName == "action" && element.GetAttribute("name", k_AndroidNs) == action)
                        return true;
                }
            }
            return false;
        }
    }
}
#endif
