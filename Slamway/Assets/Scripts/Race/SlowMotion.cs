using UnityEngine;

namespace Slamway
{
    /// <summary>The only place that changes the speed of time, so physics steps always match it and pausing always wins.</summary>
    public static class SlowMotion
    {
        const float NormalStep = 0.01f;

        static float scale = 1f;
        public static bool Paused { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() { scale = 1f; Paused = false; }

        public static void Set(float speed)
        {
            scale = speed;
            Time.timeScale = Paused ? 0f : scale;
            Time.fixedDeltaTime = NormalStep * scale;
        }

        public static void Pause(bool on) { Paused = on; Set(scale); }

        /// <summary>Real seconds since the last frame, none while paused. Tests step time by hand, and real time would race ahead of them.</summary>
        public static float RealDelta => Paused ? 0f : Time.captureDeltaTime > 0f ? Time.captureDeltaTime : Time.unscaledDeltaTime;

        public static void Reset() => Set(1f);
    }
}
