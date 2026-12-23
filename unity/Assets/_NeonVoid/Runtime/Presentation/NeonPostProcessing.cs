using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace NeonVoid.Presentation
{
    /// <summary>
    /// The camera's final grade: bloom for the neon, a vignette that also carries 위험 체력, and a
    /// short lens split on heavy events. Built in code because it owns no authored asset, and off
    /// entirely at the lowest effect level. Reads presentation preferences only.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public sealed class NeonPostProcessing : MonoBehaviour
    {
        // [초안] look values. None of them is read by a rule.
        private const float BloomThreshold = 0.92f;
        private const float BloomIntensity = 0.85f;
        private const float BloomScatter = 0.62f;
        private const float RestingVignette = 0.27f;
        private const float DangerVignette = 0.46f;
        private const float PulseDecayPerSecond = 3.2f;
        private static readonly Color RestingVignetteColor = new Color(0.01f, 0.015f, 0.05f);
        private static readonly Color DangerVignetteColor = new Color(0.55f, 0.02f, 0.10f);

        private Camera _camera;
        private UniversalAdditionalCameraData _data;
        private VolumeProfile _profile;
        private Volume _volume;
        private Vignette _vignette;
        private ChromaticAberration _split;
        private float _pulse;
        private float _danger;
        private float _dangerShown;

        public static NeonPostProcessing Current { get; private set; }

        /// <summary>Whether the grade is drawn this frame. Read by tests.</summary>
        public bool Active => _volume != null && _volume.enabled;

        public static void AttachTo(Camera camera)
        {
            if (camera != null && camera.GetComponent<NeonPostProcessing>() == null)
                camera.gameObject.AddComponent<NeonPostProcessing>();
        }

        /// <summary>A lens split that fades by itself. Ignored while 동작 줄이기 is on.</summary>
        public static void Pulse(float strength)
        {
            if (Current != null && !PresentationOptions.ReducedMotion)
                Current._pulse = Mathf.Clamp01(Mathf.Max(Current._pulse, strength));
        }

        /// <summary>0 when healthy, 1 at the edge of death.</summary>
        public static void SetDanger(float amount)
        {
            if (Current != null) Current._danger = Mathf.Clamp01(amount);
        }

        private void OnEnable()
        {
            Current = this;
            _camera = GetComponent<Camera>();
            _data = _camera.GetUniversalAdditionalCameraData();
            Build();
            Refresh();
        }

        private void OnDisable()
        {
            if (Current == this) Current = null;
            if (_volume != null) _volume.enabled = false;
        }

        private void Build()
        {
            if (_volume != null) return;
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "Neon grade (runtime)";

            Bloom bloom = _profile.Add<Bloom>(true);
            bloom.threshold.value = BloomThreshold;
            bloom.intensity.value = BloomIntensity;
            bloom.scatter.value = BloomScatter;
            bloom.highQualityFiltering.value = false;

            ColorAdjustments grade = _profile.Add<ColorAdjustments>(true);
            grade.postExposure.value = 0.08f;
            grade.contrast.value = 9f;
            grade.saturation.value = 12f;
            grade.colorFilter.value = Color.white;

            _vignette = _profile.Add<Vignette>(true);
            _vignette.smoothness.value = 0.55f;
            _split = _profile.Add<ChromaticAberration>(true);
            _split.intensity.value = 0f;

            var host = new GameObject("Neon grade volume");
            host.transform.SetParent(transform, false);
            _volume = host.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = 10f;
            _volume.sharedProfile = _profile;
        }

        private void LateUpdate() => Refresh();

        private void Refresh()
        {
            bool on = PresentationOptions.PostProcessing;
            if (_data != null && _data.renderPostProcessing != on) _data.renderPostProcessing = on;
            if (_volume.enabled != on) _volume.enabled = on;
            if (!on) return;

            float dt = Time.unscaledDeltaTime;
            _pulse = Mathf.Max(0f, _pulse - PulseDecayPerSecond * dt);
            _dangerShown = Mathf.MoveTowards(_dangerShown, _danger, 2.5f * dt);
            float beat = PresentationOptions.ReducedMotion ? 1f
                : 0.82f + 0.18f * Mathf.Sin(Time.unscaledTime * 5.2f);
            _split.intensity.value = _pulse * _pulse * 0.45f;
            _vignette.intensity.value = Mathf.Lerp(RestingVignette, DangerVignette, _dangerShown * beat);
            _vignette.color.value = Color.Lerp(RestingVignetteColor, DangerVignetteColor, _dangerShown * beat);
        }

        private void OnDestroy()
        {
            if (_profile != null) Destroy(_profile);
        }
    }
}
