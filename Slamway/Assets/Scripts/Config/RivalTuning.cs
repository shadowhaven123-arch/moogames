using UnityEngine;

namespace Slamway
{
    [CreateAssetMenu(menuName = "Slamway/Rival Tuning")]
    public class RivalTuning : ScriptableObject
    {
        [Header("Keeping the pack together")]
        [Tooltip("Where each rival likes to be, metres ahead of the player.")]
        public float[] packSpots = { 70f, 35f, 12f, -15f, -45f };
        [Tooltip("Spots slide back by this much each lap, so a good driver pulls clear.")]
        public float easePerLap = 22f;
        [Tooltip("Speed change per metre away from the spot.")]
        public float catchUp = 0.0028f;
        public float slowest = 0.64f;
        public float fastest = 1.16f;

        [Header("Seeing the road (metres)")]
        public float lookAhead = 170f;
        public float laneChangeCost = 7f;
        [Tooltip("How much they dislike oncoming lanes.")]
        public float oncomingCost = 70f;

        [Header("Fighting")]
        [Tooltip("How far away they notice someone to hit.")]
        public float attackRange = 22f;
        [Tooltip("Chance per second of attacking for no reason.")]
        public float aggression = 0.1f;
        [Tooltip("Extra chance per second for each point of grudge.")]
        public float grudgeAggression = 0.18f;
        [Tooltip("How keen rivals are to attack each other instead of the player.")]
        [Range(0f, 1f)] public float infighting = 0.35f;
        [Tooltip("The player gets at least this long between attacks, however many rivals are angry.")]
        public float playerBreather = 6f;
        public float attackSeconds = 2.4f;
        public float restSeconds = 4f;
        [Tooltip("Grudge points for being slammed and for being taken down.")]
        public float grudgeForSlam = 1f;
        public float grudgeForTakedown = 4f;
        [Tooltip("Grudge points at which a rival leaves its spot and hunts the player down.")]
        public float huntAt = 3f;
        [Tooltip("Seconds for one point of grudge to fade.")]
        public float grudgeFade = 14f;

        [Header("Road Rage")]
        [Tooltip("Rivals stay this close, so there is always somebody to hit.")]
        public float[] rageSpots = { 45f, 28f, 14f, 6f, -12f };
        [Tooltip("How many times more often they attack.")]
        public float rageAggression = 2f;
        public float rageBreather = 3.5f;
    }
}
