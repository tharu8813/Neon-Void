using UnityEngine;

namespace NeonVoid.Presentation
{
    /// <summary>
    /// The Python reference's hitstop (game.py: <c>hitstop</c>, during which the frame's dt is
    /// multiplied by 0.16): a few hundredths of a second of slow motion on a kill or a hit taken.
    /// <para>
    /// <b>It slows wall-clock time, not the rules.</b> <see cref="Core.SimulationRunner"/>
    /// accumulates <c>Time.deltaTime</c> into fixed 60 Hz ticks, so a lower
    /// <see cref="Time.timeScale"/> makes the same ticks arrive later - the sequence of ticks
    /// and every result in it is unchanged. Presentation reads unscaled time and keeps moving.
    /// Off while 동작 줄이기 is on.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Hitstop : MonoBehaviour
    {
        public const float EnemyKilled = 0.028f; // game.py: kill
        public const float PlayerHurt = 0.05f;   // game.py: hurt_player
        public const float BossKilled = 0.16f;   // game.py: boss kill

        [Tooltip("Python: dt * 0.16 while a hitstop runs.")]
        [SerializeField, Range(0.01f, 1f)] private float slowScale = 0.16f;

        [Tooltip("[초안] longest hitstop allowed, in real seconds.")]
        [SerializeField, Min(0f)] private float maxSeconds = 0.2f;

        private float _until;
        private bool _active;

        public bool Active => _active;

        public void Request(float seconds)
        {
            if (PresentationOptions.ReducedMotion || !(seconds > 0f) || !isActiveAndEnabled)
                return;
            float now = Time.unscaledTime;
            _until = Mathf.Max(_until, now + Mathf.Min(seconds, maxSeconds));
            _active = true;
            Time.timeScale = slowScale;
        }

        private void Update()
        {
            if (_active && (PresentationOptions.ReducedMotion || Time.unscaledTime >= _until))
                Release();
        }

        private void OnDisable() => Cancel();

        /// <summary>Ends any hitstop now and gives the clock back (scene change, menu, disable).</summary>
        public void Cancel()
        {
            if (_active)
                Release();
        }

        private void Release()
        {
            _active = false;
            _until = 0f;
            Time.timeScale = 1f;
        }
    }
}
