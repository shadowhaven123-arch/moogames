using System.Collections.Generic;
using UnityEngine;

namespace Slamway
{
    /// <summary>A rival's mind: stay with the pack, pick fights, and remember who started it.</summary>
    [RequireComponent(typeof(Racer))]
    public class RivalDriver : RoadDriver
    {
        [SerializeField] RivalTuning tuning;
        [Tooltip("Which pack spot this rival prefers.")]
        [SerializeField] int spot;
        [Tooltip("1 is normal, 2 picks twice as many fights.")]
        [SerializeField] float temper = 1f;

        readonly Dictionary<Racer, float> grudges = new Dictionary<Racer, float>();
        Racer self, target;
        RaceManager race;
        float attackTimer, restTimer, decideTimer;
        bool boosting;

        public override bool Boost => boosting;
        public Racer Target => attackTimer > 0f ? target : null;
        public int Attacks { get; private set; }

        protected override float LookAhead => tuning.lookAhead;
        protected override float LaneChangeCost => tuning.laneChangeCost;
        protected override float OncomingCost => tuning.oncomingCost;

        void Awake()
        {
            self = GetComponent<Racer>();
            race = FindAnyObjectByType<RaceManager>();
            restTimer = 4f + spot; // nobody attacks on the start line
        }

        void OnEnable() { self.Slammed += OnSlammed; self.Wrecked += OnWrecked; }
        void OnDisable() { self.Slammed -= OnSlammed; self.Wrecked -= OnWrecked; car.SpeedScale = 1f; car.Boosting = false; }

        public float GrudgeAgainst(Racer racer) => grudges.TryGetValue(racer, out float g) ? g : 0f;

        void OnSlammed(Racer by, float speed)
        {
            AddGrudge(by, tuning.grudgeForSlam);
            restTimer = Mathf.Min(restTimer, 0.8f);
        }

        void OnWrecked(Racer victim, Racer by, WreckCause cause)
        {
            attackTimer = 0f;
            car.Boosting = boosting = false;
            if (by) AddGrudge(by, tuning.grudgeForTakedown);
        }

        public void AddGrudge(Racer who, float amount) => grudges[who] = Mathf.Min(8f, GrudgeAgainst(who) + amount);

        protected override void Think(float dt)
        {
            foreach (Racer other in race.Racers)
                if (grudges.TryGetValue(other, out float g) && g > 0f) grudges[other] = Mathf.Max(0f, g - dt / tuning.grudgeFade);

            KeepWithPack();
            car.Boosting = boosting;
            if (attackTimer > 0f)
            {
                attackTimer -= dt;
                bool lost = !target || target.IsPlayer && target.Car.Drift.IsDrifting || target.IsWrecked || Mathf.Abs(self.GapTo(target)) > tuning.attackRange * 1.6f;
                if (lost || attackTimer <= 0f) { attackTimer = 0f; restTimer = tuning.restSeconds; boosting = false; }
                return;
            }
            restTimer -= dt;
            if (restTimer > 0f || (decideTimer -= dt) > 0f) return;
            decideTimer = 0.25f;
            LookForAFight(0.25f);
        }

        void KeepWithPack()
        {
            float[] spots = race.RoadRage ? tuning.rageSpots : tuning.packSpots;
            float wanted = spots[spot % spots.Length] - (race.RoadRage ? 0f : tuning.easePerLap * race.PlayerLapsDone);
            // Someone with a score to settle comes looking for the player.
            float anger = Mathf.Clamp01(GrudgeAgainst(race.Player) / tuning.huntAt);
            wanted = Mathf.Lerp(wanted, 2f, anger);
            float ahead = self.Progress - race.Player.Progress;
            float scale = 1f + (wanted - ahead) * tuning.catchUp * (1f + anger);
            car.SpeedScale = Mathf.Clamp(scale, tuning.slowest, tuning.fastest);
            if (attackTimer <= 0f) boosting = wanted - ahead > 140f;
        }

        void LookForAFight(float seconds)
        {
            Racer best = null;
            float bestScore = 0f;
            foreach (Racer other in race.Racers)
            {
                if (other == self || other.IsWrecked || other.IsGhost) continue;
                // Never spoil a drift, and never gang up.
                if (other.IsPlayer && (other.Car.Drift.IsDrifting || race.RaceTime - race.LastAttackOnPlayer < (race.RoadRage ? tuning.rageBreather : tuning.playerBreather))) continue;
                float gap = self.GapTo(other);
                if (Mathf.Abs(gap) > tuning.attackRange) continue;
                float score = 1f + GrudgeAgainst(other) * 2f + (other.IsPlayer ? 1f : 0f) - Mathf.Abs(gap) / tuning.attackRange;
                if (score > bestScore) { bestScore = score; best = other; }
            }
            if (!best) return;
            float chance = (tuning.aggression + tuning.grudgeAggression * GrudgeAgainst(best)) * temper * seconds * (race.RoadRage ? tuning.rageAggression : 1f) * (best.IsPlayer ? 1f : tuning.infighting);
            if (Random.value < chance) Attack(best);
        }

        public void Attack(Racer who)
        {
            target = who;
            attackTimer = tuning.attackSeconds;
            Attacks++;
            if (who.IsPlayer) race.LastAttackOnPlayer = race.RaceTime;
        }

        protected override bool OverrideLine(ref float line)
        {
            if (attackTimer <= 0f || !target) return false;
            float gap = self.GapTo(target);
            boosting = gap > 2.5f;
            float side = target.Offset - Offset;
            // Don't chase someone straight into the back of a truck.
            if (TrafficWithin(Offset, 30f)) return false;
            if (Mathf.Abs(gap) < 4.8f)
            {
                // Level with them: swing right through to the far side.
                car.SpeedScale = Mathf.Clamp(target.Car.Speed / car.Tuning.topSpeed + gap * 0.03f, 0.6f, 1.3f);
                line = Mathf.Clamp(target.Offset + Mathf.Sign(side) * 7f, -14f, 14f);
            }
            else
            {
                // Not level yet: pull up alongside, leaving room to swing.
                float beside = Mathf.Abs(side) > 2.6f ? -Mathf.Sign(side) : target.Offset > 5f ? -1f : 1f;
                line = Mathf.Clamp(target.Offset + beside * 3.2f, -9.4f, 10.5f);
                car.SpeedScale = Mathf.Clamp(target.Car.Speed / car.Tuning.topSpeed + gap * 0.012f, 0.7f, 1.25f);
            }
            Line = Mathf.Clamp(Offset, -9.4f, 9.4f);
            return true;
        }
    }
}
