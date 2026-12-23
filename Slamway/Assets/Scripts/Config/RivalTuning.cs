using UnityEngine;

namespace Slamway
{
    [CreateAssetMenu(menuName = "Slamway/Rival Tuning")]
    public class RivalTuning : ScriptableObject
    {
        [Header("Keeping the pack together")]
        [Tooltip("Where each rival roams around, metres ahead of the player.")]
        public float[] packSpots = { 42f, 24f, 8f, -8f, -22f };
        [Tooltip("Spots slide back by this much each lap, so a good driver pulls clear.")]
        public float easePerLap = 22f;
        [Tooltip("Speed change per metre away from the spot.")]
        public float catchUp = 0.004f;
        [Tooltip("This far either side of their spot they just race at their own pace.")]
        public float slack = 16f;
        [Tooltip("Slowest and fastest they go to stay in touch while the player could see it.")]
        public Vector2 seenPace = new Vector2(0.78f, 1.17f);
        [Tooltip("Metres from the player beyond which they may use the full range below.")]
        public float outOfSight = 150f;
        public float slowest = 0.64f;
        public float fastest = 1.2f;

        [Header("Seeing the road (metres)")]
        public float lookAhead = 170f;
        public float laneChangeCost = 7f;

        [Header("Fighting")]
        [Tooltip("How far away they notice someone to hit.")]
        public float attackRange = 32f;
        [Tooltip("Chance per second of attacking for no reason.")]
        public float aggression = 0.24f;
        [Tooltip("Extra chance per second for each point of grudge.")]
        public float grudgeAggression = 0.25f;
        [Tooltip("Extra chance per second when there is something to shove the target into.")]
        public float chanceAggression = 0.5f;
        [Tooltip("How keen rivals are to attack each other instead of the player.")]
        [Range(0f, 1f)] public float infighting = 0.5f;
        [Tooltip("The player gets at least this long between attacks, however many rivals are angry.")]
        public float playerBreather = 2.8f;
        [Tooltip("Chance that a second rival joins an attack on the player from the other side.")]
        [Range(0f, 1f)] public float pincerChance = 0.22f;
        [Tooltip("Chance that a rival dares to go for a player who is drifting.")]
        [Range(0f, 1f)] public float driftDare = 0.15f;
        [Tooltip("Seconds to get into place before giving up, and the least time between attacks.")]
        public float attackSeconds = 4.5f;
        public float restSeconds = 2.2f;
        [Tooltip("Seconds of warning before each move: side slam, rear shunt, wall squeeze, brake check.")]
        public Vector4 tellSeconds = new Vector4(0.4f, 0.5f, 0.35f, 0.45f);
        [Tooltip("How far ahead they look for something to shove a target into, seconds.")]
        public float foresight = 1.5f;

        [Header("Grudges")]
        [Tooltip("Grudge points for being slammed and for being taken down.")]
        public float grudgeForSlam = 1f;
        public float grudgeForTakedown = 4f;
        [Tooltip("Grudge points at which a rival leaves its spot and hunts the player down.")]
        public float huntAt = 3f;
        [Tooltip("Seconds for one point of grudge to fade.")]
        public float grudgeFade = 14f;

        [Header("Boost (a full bar is 1)")]
        public float boostPerSecond = 0.045f;
        public float boostOncoming = 0.14f;
        public float boostForSlam = 0.15f;
        public float boostForTakedown = 0.6f;
        public float boostBurn = 0.28f;

        [Header("Road Rage")]
        [Tooltip("Rivals stay this close, so there is always somebody to hit.")]
        public float[] rageSpots = { 45f, 28f, 14f, 6f, -12f };
        [Tooltip("How many times more often they attack.")]
        public float rageAggression = 1.6f;
        public float rageBreather = 2.2f;

        [Header("Who they are, in grid order")]
        public RivalStyle[] styles =
        {
            // Fast and flashy: lives on the wrong side of the road, hits from behind and is gone.
            new RivalStyle { name = "Zipper", fights = .7f, moves = new Vector4(.6f, 2f, .2f, .4f), roam = 65f, roamSeconds = 24f, oncomingCost = 12f, dares = 4f, boostAt = .35f, mistakes = 1.4f, memory = .6f },
            // A rally car on a city street: all over the place.
            new RivalStyle { name = "Mudbug", fights = 1.1f, moves = new Vector4(2f, .7f, .6f, .2f), roam = 50f, roamSeconds = 18f, oncomingCost = 30f, dares = 2f, boostAt = .6f, mistakes = 3f, memory = .8f },
            // Heavy: leans on people until something gives.
            new RivalStyle { name = "Bruiser", fights = 1.6f, moves = new Vector4(1.5f, .4f, 2.4f, .2f), playerBias = 1.2f, roam = 24f, roamSeconds = 34f, oncomingCost = 90f, boostAt = .8f, mistakes = .5f, memory = 1.3f },
            // Sweet name, no patience: waits for a moment of weakness, then a burst.
            new RivalStyle { name = "Sugar Rush", fights = 1.2f, moves = new Vector4(1f, 2f, .4f, 1.2f), playerBias = 1.1f, roam = 42f, roamSeconds = 14f, oncomingCost = 45f, dares = 1.5f, boostAt = .25f, mistakes = 1.6f, memory = .7f },
            // Never forgets, and would rather end the race than win it.
            new RivalStyle { name = "Old Grudge", fights = 1.5f, moves = new Vector4(1f, .8f, 1.4f, 2f), playerBias = 1.5f, roam = 20f, roamSeconds = 38f, oncomingCost = 80f, boostAt = .7f, mistakes = .4f, memory = 4f },
        };
    }
}
