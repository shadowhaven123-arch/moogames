using UnityEngine;

namespace Slamway
{
    [CreateAssetMenu(menuName = "Slamway/Takedown Tuning")]
    public class TakedownTuning : ScriptableObject
    {
        [Header("Slams (m/s)")]
        [Tooltip("Slower bumps are just rubbing.")]
        public float slamSpeed = 1.6f;
        [Tooltip("Sideways kick given to the car that gets hit.")]
        public float shoveBase = 4.5f;
        public float shovePerSpeed = 0.9f;
        public float shoveMax = 13f;
        [Tooltip("How long the victim has little grip or steering.")]
        public float staggerSeconds = 0.75f;
        [Tooltip("Boost for slamming someone.")]
        public float slamBoost = 6f;

        [Header("What counts as a takedown")]
        [Tooltip("The last car to hit the victim gets the credit for this long.")]
        public float creditSeconds = 2.5f;
        [Tooltip("Speed into a wall or pillar that wrecks a car that was just hit.")]
        public float wallSpeed = 4.5f;
        public float trafficSpeed = 8f;
        [Tooltip("Speed into a wall that wrecks a rival all by itself.")]
        public float soloWallSpeed = 32f;
        [Tooltip("Closing speed with traffic that wrecks a rival by itself. High, so it is mostly head-on crashes.")]
        public float soloTrafficSpeed = 70f;
        [Tooltip("A slam this hard wrecks on its own.")]
        public float crushingSlam = 26f;

        [Header("Wrecks (seconds)")]
        public float wreckSeconds = 3.5f;
        public float ghostSeconds = 1.5f;

        [Header("Road Rage: back into the fight")]
        [Tooltip("Wrecked or lost rivals come back this far ahead of the player, metres. The nearest spot out of sight is used.")]
        public Vector2 rageAhead = new Vector2(220f, 340f);
        [Tooltip("A rival this far behind, for this many seconds, counts as lost.")]
        public float rageLostAt = 130f, rageLostSeconds = 1.5f;
        [Tooltip("Their speed as they come back, as a share of the player's. Under 1, so the player runs them down.")]
        public float rageReturnPace = 0.75f;

        [Header("Takedown shot")]
        [Range(0.05f, 1f)] public float slowMotion = 0.25f;
        [Tooltip("Real seconds spent watching the wreck.")]
        public float shotSeconds = 1.3f;
        [Tooltip("Real seconds the car keeps driving itself afterwards, so nobody comes back into a crash.")]
        public float handBackSeconds = 0.5f;
        [Tooltip("Real seconds before another takedown gets its own shot.")]
        public float shotCooldown = 5f;

        [Header("Reward")]
        [Tooltip("Extra bar length for each takedown, as a share of the normal bar.")]
        public float barGrowth = 0.25f;
        public float biggestBar = 2f;
    }
}
