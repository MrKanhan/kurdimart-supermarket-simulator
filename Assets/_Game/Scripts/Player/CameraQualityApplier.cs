using KurdiMart.Core;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace KurdiMart.Player
{
    /// <summary>Per-camera part of the graphics setting (Low turns off shadows, post-processing and anti-aliasing).</summary>
    [RequireComponent(typeof(Camera))]
    public sealed class CameraQualityApplier : MonoBehaviour
    {
        void OnEnable()
        {
            GameSettings.Changed += Apply;
            Apply();
        }

        void OnDisable() => GameSettings.Changed -= Apply;

        void Apply()
        {
            var data = GetComponent<Camera>().GetUniversalAdditionalCameraData();
            switch (GameSettings.Graphics)
            {
                case GraphicsPreset.Low:
                    data.renderShadows = false;
                    data.renderPostProcessing = false;
                    data.antialiasing = AntialiasingMode.None;
                    break;
                case GraphicsPreset.Medium:
                    data.renderShadows = true;
                    data.renderPostProcessing = true;
                    data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
                    break;
                default:
                    data.renderShadows = true;
                    data.renderPostProcessing = true;
                    data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                    break;
            }
        }
    }
}
