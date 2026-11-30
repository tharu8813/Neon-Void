using UnityEngine;

namespace NeonVoid.Presentation
{
    /// <summary>
    /// Decaying camera shake, ported from the Python reference (game.py: <c>shake</c>, decayed by
    /// <c>shake *= 1 - 7 dt</c> and applied as a random offset of that many pixels).
    /// <para>
    /// <b>Presentation only.</b> The offset is added to the camera after the look-ahead camera has
    /// placed it, and <see cref="Player.PlayerInputRouter"/> subtracts <see cref="AppliedOffset"/>
    /// from its aim ray, so a shaking camera never moves the aim point (docs/02: 카메라 따라
    /// 움직이며 조준이 흔들리는 피드백 루프 금지). It uses its own <see cref="System.Random"/>,
    /// never a simulation stream, and reads frame time, not ticks: it cannot change a combat result.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ScreenShake : MonoBehaviour
    {
        [Tooltip("[초안] world units per Python pixel of shake. Python's 720px view vs this camera's 22 units.")]
        [SerializeField, Min(0f)] private float unitsPerReferencePixel = 0.03f;

        [Tooltip("[초안] Python decays by 7/s.")]
        [SerializeField, Min(0f)] private float decayPerSecond = 7f;

        [Tooltip("[초안] upper bound in reference pixels, so stacked events cannot throw the view off screen.")]
        [SerializeField, Min(0f)] private float maxReferencePixels = 26f;

        private readonly System.Random _random = new System.Random(0x5EED);
        private float _amount;

        /// <summary>Current strength in reference pixels.</summary>
        public float Amount => _amount;

        /// <summary>The offset the camera has this frame. Zero while reduced motion is on.</summary>
        public Vector3 CurrentOffset { get; private set; }

        /// <summary>The offset actually written into the camera transform last LateUpdate.</summary>
        public Vector3 AppliedOffset { get; set; }

        /// <summary>
        /// Raises the shake to at least <paramref name="referencePixels"/>, like Python's
        /// <c>shake = max(shake, n)</c>. Ignored while 동작 줄이기 is on.
        /// </summary>
        public void Kick(float referencePixels)
        {
            if (PresentationOptions.ReducedMotion || float.IsNaN(referencePixels))
                return;
            _amount = Mathf.Min(maxReferencePixels, Mathf.Max(_amount, referencePixels));
        }

        /// <summary>Stops shaking at once (scene change, menu).</summary>
        public void Clear()
        {
            _amount = 0f;
            CurrentOffset = Vector3.zero;
        }

        /// <summary>
        /// Advances by <paramref name="deltaSeconds"/> and returns the new offset. Public for
        /// tests; the component calls it from the camera's LateUpdate.
        /// </summary>
        public Vector3 Advance(float deltaSeconds)
        {
            if (PresentationOptions.ReducedMotion)
                _amount = 0f;

            if (_amount <= 0f)
            {
                CurrentOffset = Vector3.zero;
                return CurrentOffset;
            }

            float units = _amount * unitsPerReferencePixel;
            CurrentOffset = new Vector3(
                (float)(_random.NextDouble() * 2.0 - 1.0) * units,
                0f,
                (float)(_random.NextDouble() * 2.0 - 1.0) * units);

            _amount *= Mathf.Exp(-decayPerSecond * Mathf.Max(0f, deltaSeconds));
            if (_amount < 0.15f)
                _amount = 0f;
            return CurrentOffset;
        }

        /// <summary>The offset a camera's transform includes, or zero when it does not shake.</summary>
        public static Vector3 AppliedOffsetOf(Camera camera)
        {
            if (camera == null || !camera.TryGetComponent(out ScreenShake shake))
                return Vector3.zero;
            return shake.AppliedOffset;
        }

        /// <summary>The main camera's shake, or null.</summary>
        public static ScreenShake Main
        {
            get
            {
                Camera main = Camera.main;
                return main != null && main.TryGetComponent(out ScreenShake shake) ? shake : null;
            }
        }
    }
}
