using UnityEngine;

namespace Slamway
{
    [CreateAssetMenu(menuName = "Slamway/Crash Tuning")]
    public class CrashTuning : ScriptableObject
    {
        [Header("What wrecks the player (m/s into the thing hit)")]
        [Tooltip("High, so scrapes and shallow hits only cost speed.")]
        public float wallSpeed = 42f;
        [Tooltip("When a rival has just shoved the player.")]
        public float shovedWallSpeed = 11f;
        public float pillarSpeed = 20f;
        [Tooltip("Hitting traffic squarely wrecks the player above this closing speed.")]
        public float trafficSpeed = 30f;
        [Tooltip("The same when only a corner catches. Between the two, the limit follows how much of the car hit.")]
        public float trafficClipSpeed = 110f;
        [Tooltip("Share of the car's width that hit: up to the first is a clip, from the second on it is a square hit.")]
        public Vector2 trafficOverlap = new Vector2(0.15f, 0.5f);
        [Tooltip("The wall and traffic limits are this much higher while drifting, so drifts stay worth the risk.")]
        public float driftForgiveness = 1.8f;
        [Tooltip("Seconds after a respawn or takedown shot when nothing can wreck the player.")]
        public float safeSeconds = 2.5f;

        [Header("Timing (real seconds; keep the total under 3)")]
        public float impactSeconds = 0.4f;
        [Range(0.05f, 1f)] public float impactSlowMotion = 0.12f;
        public float steerSeconds = 2f;
        [Range(0.05f, 1f)] public float steerSlowMotion = 0.45f;
        [Tooltip("The respawn button works after this long.")]
        public float skipAfter = 0.5f;

        [Header("Steering the wreck (m/s per second)")]
        public float steerSideways = 48f;
        public float steerAlong = 30f;
        [Tooltip("Gentle pull towards a rival the player is steering at.")]
        public float magnet = 22f;
        public float magnetRange = 28f;
        [Tooltip("The wreck dives onto a rival when this close and above them.")]
        public float diveRange = 7f, diveForce = 70f;
        [Tooltip("Share of gravity while steering, for longer flights.")]
        public float float01 = 0.55f;

        [Header("Coming back")]
        [Tooltip("Zero comes back at a standstill.")]
        public float respawnSpeed = 0f;
        [Tooltip("Share of boost kept, unless the wreck took somebody out.")]
        [Range(0f, 1f)] public float boostKept = 0.5f;

        [Header("Flying parts")]
        [Tooltip("Parts that come off in the first hit.")]
        public int firstHitParts = 3;
        [Tooltip("Later bumps harder than this knock off another part.")]
        public float nextPartSpeed = 6f;
        public float partSpeed = 7f;
        public int glassShards = 70;
    }
}
