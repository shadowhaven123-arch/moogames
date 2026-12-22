using UnityEngine;

namespace Slamway
{
    /// <summary>What boost costs and what earns it. How fast it goes is in the car's own tuning.</summary>
    [CreateAssetMenu(menuName = "Slamway/Boost Tuning")]
    public class BoostTuning : ScriptableObject
    {
        [Header("Meter")]
        public float capacity = 100f;
        public float startAmount = 40f;
        [Tooltip("Used per second while boosting.")]
        public float burnRate = 26f;
        [Tooltip("Needed before boost will light.")]
        public float minimumToStart = 10f;

        [Header("Near misses")]
        public float nearMiss = 9f;
        [Tooltip("Extra for each link in a chain after the first.")]
        public float perChainLink = 3f;
        public float maxChainBonus = 15f;
        [Tooltip("Extra when it was coming at you.")]
        public float headOnBonus = 5f;

        [Header("Per second")]
        [Tooltip("Earned on the wrong side of the road at first, and once you have stayed there a while.")]
        public float oncoming = 12f;
        public float oncomingFull = 20f;
        [Tooltip("Seconds in oncoming lanes to reach the full rate.")]
        public float oncomingRamp = 3.5f;
        [Tooltip("Seconds you can dip back over the line without losing the streak.")]
        public float oncomingGrace = 0.5f;
        public float drift = 9f;
        public float airtime = 22f;

        [Header("Limits")]
        [Tooltip("No oncoming or drift boost below this speed, m/s.")]
        public float minimumSpeed = 30f;
        [Tooltip("Metres past the centre line before it counts as oncoming.")]
        public float oncomingDepth = 0.8f;
        [Tooltip("Hops shorter than this earn nothing, seconds.")]
        public float minimumAirtime = 0.15f;
    }
}
