using UnityEngine;

namespace Slamway
{
    [CreateAssetMenu(menuName = "Slamway/Traffic Tuning")]
    public class TrafficTuning : ScriptableObject
    {
        [Header("Speed (m/s, 1 m/s = 2.24 mph)")]
        public float sameWaySpeed = 27f;
        public float oncomingSpeed = 24f;

        [Header("Gaps between vehicles in one lane (metres)")]
        public float minGap = 170f;
        public float maxGap = 420f;
        [Tooltip("Most lanes each way that can be taken within the distance below. 1 leaves two open, enough to drift through.")]
        [Range(1, 2)] public int maxAbreast = 1;
        public float openLaneDistance = 50f;

        [Header("Area around the player (metres)")]
        public float ahead = 620f;
        public float behind = 110f;
        [Tooltip("Clear road in front of the player at the start and after a reset.")]
        public float clearAhead = 110f;

        [Header("Driving")]
        public float braking = 14f;
        public float acceleration = 5f;

        [Header("When hit")]
        [Tooltip("Slower touches than this don't knock a vehicle off its lane.")]
        public float knockSpeed = 1.5f;
        public float wreckSeconds = 7f;
        [Tooltip("Share of speed the player keeps after a full-on hit with a car-sized vehicle.")]
        [Range(0f, 1f)] public float keepSpeedLight = 0.7f;
        [Tooltip("The same for trucks and buses.")]
        [Range(0f, 1f)] public float keepSpeedHeavy = 0.4f;
        [Tooltip("How hard hit vehicles are thrown sideways and up, m/s.")]
        public float flingSideways = 9f;
        public float flingUp = 5f;

        [Header("Near misses")]
        [Tooltip("Largest gap that counts, metres.")]
        public float nearMissGap = 1.1f;
        [Tooltip("Smallest speed difference that counts, m/s.")]
        public float nearMissSpeed = 14f;
        [Tooltip("Seconds to get another one before the chain ends.")]
        public float chainSeconds = 3.5f;
    }
}
