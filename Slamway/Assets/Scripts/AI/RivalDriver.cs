using System.Collections.Generic;
using UnityEngine;

namespace Slamway
{
    public enum RivalMove { SideSlam, Shunt, Squeeze, BrakeCheck }
    public enum AttackPhase { None, LiningUp, Tell, Strike }

    /// <summary>
    /// A rival's mind. It roams round its place in the pack, earns and spends boost, slips up now and then, and picks
    /// fights: it looks for something to shove the target into, lines up on the other side, gives a sign, and strikes.
    /// </summary>
    [RequireComponent(typeof(Racer))]
    public class RivalDriver : RoadDriver
    {
        const int WallMask = 1 << 7, RoadMask = 1 << 6;

        [SerializeField] RivalTuning tuning;
        [Tooltip("Which pack spot and which driving style this rival has.")]
        [SerializeField] int spot;
        [Tooltip("1 is normal, 2 picks twice as many fights.")]
        [SerializeField] float temper = 1f;

        readonly Dictionary<Racer, float> grudges = new Dictionary<Racer, float>();
        Racer self, target;
        RaceManager race;
        RivalStyle style;
        float hitTime, attackTimer, phaseTimer, restTimer, decideTimer, planTimer, slipTimer, dareTimer, seed, bar, shoveSide, danger;
        bool boosting, landed, shedding, sideForced;
        int slip;

        public override bool Boost => boosting;
        public Racer Target => Phase != AttackPhase.None ? target : null;
        public AttackPhase Phase { get; private set; }
        public RivalMove Move { get; private set; }
        public string StyleName => style.name;
        public int Attacks { get; private set; }
        /// <summary>Attacks that got as far as the hit, by move.</summary>
        public int[] Strikes { get; } = new int[4];
        /// <summary>Strikes that touched the target, by move.</summary>
        public int[] Landed { get; } = new int[4];
        /// <summary>Why attacks ended early: target gone, lost their nerve, out of reach, never got into place.</summary>
        public int[] GaveUp { get; } = new int[4];
        public int Pincers { get; private set; }
        public int Slips { get; private set; }
        /// <summary>Standing on the brakes in front of someone. Whoever runs into this car is the victim.</summary>
        public bool BrakeChecking => Phase == AttackPhase.Strike && Move == RivalMove.BrakeCheck;
        /// <summary>True from the warning until the move is over, when the player is the target.</summary>
        public bool ThreatensPlayer => target && target.IsPlayer && Phase >= AttackPhase.Tell;
        public bool HuntsPlayer => GrudgeAgainst(race.Player) >= tuning.huntAt;

        protected override float LookAhead => tuning.lookAhead;
        protected override float LaneChangeCost => tuning.laneChangeCost;
        protected override float OncomingCost => dareTimer > 0f ? -55f : style.oncomingCost;
        protected override bool HoldLine => slipTimer > 0f && slip == 1;
        protected override float LineError => slipTimer > 0f && slip == 0 ? Mathf.Sign(Line) * 3.4f : 0f;
        // A slide in the middle of a move would carry it past the target.
        protected override bool MayDrift => Phase == AttackPhase.None || Phase == AttackPhase.LiningUp && Mathf.Abs(self.GapTo(target)) > 8f;
        protected override float ForcedBrake => BrakeChecking ? 0.85f : shedding ? 0.35f : slipTimer > 0f && slip == 2 ? 0.12f : 0f;

        void Awake()
        {
            self = GetComponent<Racer>();
            race = FindAnyObjectByType<RaceManager>();
            style = tuning.styles.Length > 0 ? tuning.styles[spot % tuning.styles.Length] : new RivalStyle();
            restTimer = 4f + spot; // nobody attacks on the start line
            seed = Random.value * 100f;
            bar = Random.Range(0.1f, 0.5f);
        }

        void OnEnable() { self.Slammed += OnSlammed; self.Wrecked += OnWrecked; race.Slam += OnAnySlam; race.Wreck += OnAnyWreck; }

        void OnDisable()
        {
            self.Slammed -= OnSlammed; self.Wrecked -= OnWrecked; race.Slam -= OnAnySlam; race.Wreck -= OnAnyWreck;
            Phase = AttackPhase.None;
            car.SpeedScale = 1f;
            car.Boosting = boosting = false;
        }

        public float GrudgeAgainst(Racer racer) => grudges.TryGetValue(racer, out float g) ? g : 0f;
        public void AddGrudge(Racer who, float amount) => grudges[who] = Mathf.Min(8f, GrudgeAgainst(who) + amount);

        void OnSlammed(Racer by, float speed)
        {
            AddGrudge(by, tuning.grudgeForSlam);
            restTimer = Mathf.Min(restTimer, 0.8f);
        }

        void OnWrecked(Racer victim, Racer by, WreckCause cause)
        {
            Phase = AttackPhase.None;
            slipTimer = dareTimer = 0f;
            car.Boosting = boosting = false;
            if (by) AddGrudge(by, tuning.grudgeForTakedown);
        }

        void OnAnySlam(Racer hitter, Racer victim, float speed) { if (hitter != self) return; bar = Mathf.Min(1f, bar + tuning.boostForSlam); if (victim == target && Phase == AttackPhase.Strike && !landed) { landed = true; hitTime = phaseTimer; Landed[(int)Move]++; } }
        void OnAnyWreck(Racer victim, Racer by, WreckCause cause)
        {
            if (by != self) return;
            bar = Mathf.Min(1f, bar + tuning.boostForTakedown);
            grudges[victim] = 0f; // settled
        }

        protected override void Think(float dt)
        {
            foreach (Racer other in race.Racers)
                if (grudges.TryGetValue(other, out float g) && g > 0f) grudges[other] = Mathf.Max(0f, g - dt / (tuning.grudgeFade * style.memory));

            Pace(dt);
            if (Phase != AttackPhase.None) Fight(dt);
            else
            {
                Wander(dt);
                restTimer -= dt;
                if (!self.WaitingAhead && restTimer <= 0f && (decideTimer -= dt) <= 0f) { decideTimer = 0.25f; LookForAFight(0.25f); }
            }
            Burn(dt);
        }

        /// <summary>Bold ones take a shortcut more often. Nobody breaks off a fight for one.</summary>
        protected override bool Tempted(TrackPath.Branch way) =>
            Phase == AttackPhase.None && !self.WaitingAhead && Random.value < way.appeal * Mathf.Clamp(70f / Mathf.Max(1f, style.oncomingCost), .6f, 1.6f);

        // ------------------------------------------------ racing
        void Pace(float dt)
        {
            float[] spots = race.RoadRage ? tuning.rageSpots : tuning.packSpots;
            float roam = style.roam * (race.RoadRage ? 0.3f : 1f);
            float wanted = spots[spot % spots.Length] - (race.RoadRage ? 0f : tuning.easePerLap * race.PlayerLapsDone)
                + (Mathf.PerlinNoise(race.RaceTime / style.roamSeconds, seed) - 0.5f) * 2f * roam;
            // Someone with a score to settle comes looking for the player.
            float anger = Mathf.Clamp01(GrudgeAgainst(race.Player) / tuning.huntAt);
            wanted = Mathf.Lerp(wanted, 2f, anger);
            if (self.WaitingAhead) wanted = -25f; // no boosting: let the player run them down
            float ahead = self.Progress - race.Player.Progress, off = wanted - ahead;
            float slack = Mathf.Lerp(race.RoadRage ? 6f : tuning.slack, 4f, anger);
            float excess = Mathf.Sign(off) * Mathf.Max(0f, Mathf.Abs(off) - slack);
            bool hidden = Mathf.Abs(ahead) > tuning.outOfSight || race.Player.IsWrecked || race.RoadRage;
            car.SpeedScale = Mathf.Clamp(1f + excess * tuning.catchUp * (1f + anger), hidden ? tuning.slowest : tuning.seenPace.x, hidden ? tuning.fastest : tuning.seenPace.y);

            // Always a good bit slower than the player, but never crawling.
            if (self.WaitingAhead) car.SpeedScale = Mathf.Clamp(race.Player.Car.Speed * 0.66f / car.Tuning.topSpeed, 0.47f, 0.7f);

            if (Phase != AttackPhase.None) return;
            // Spend the bar on straights, unless already well clear.
            bool straight = !car.Drift.IsDrifting && Mathf.Abs(Steer) < 0.35f;
            if (boosting) boosting = bar > 0f && off > -slack - 45f;
            else boosting = straight && (bar > style.boostAt || bar > 0.15f && off > 90f) && off > -slack;
        }

        void Burn(float dt)
        {
            if (boosting) { bar = Mathf.Max(0f, bar - tuning.boostBurn * dt); if (bar <= 0f) boosting = false; }
            else bar = Mathf.Min(1f, bar + (tuning.boostPerSecond + (Offset < -0.8f ? tuning.boostOncoming : 0f)) * dt);
            car.Boosting = boosting;
        }

        /// <summary>Dares and slips: what keeps them from driving like machines.</summary>
        void Wander(float dt)
        {
            dareTimer -= dt;
            slipTimer -= dt;
            if (dareTimer <= 0f && bar < 0.75f && Random.value < style.dares / 60f * dt && track.Squeeze(Distance + 200f) < 0.1f) dareTimer = Random.Range(4f, 7f);
            if (slipTimer > 0f || Random.value >= style.mistakes / 60f * dt || race.RaceTime < 6f) return;
            slip = Random.Range(0, 3);
            slipTimer = Random.Range(0.7f, 1.2f);
            Slips++;
        }

        // ------------------------------------------------ picking a fight
        void LookForAFight(float seconds)
        {
            Racer best = null;
            float bestScore = 0f, bestDanger = 0f;
            bool dare = Random.value < tuning.driftDare; // now and then somebody goes for a drifting player
            foreach (Racer other in race.Racers)
            {
                if (other == self || other.IsWrecked || other.IsGhost || other.Route != Route) continue;
                if (other.IsPlayer && (other.Car.Drift.IsDrifting && !dare || race.RaceTime - race.LastAttackOnPlayer < (race.RoadRage ? tuning.rageBreather : tuning.playerBreather))) continue;
                float gap = self.GapTo(other);
                if (Mathf.Abs(gap) > tuning.attackRange) continue;
                float risk = Mathf.Max(Danger(other, -1f), Danger(other, 1f));
                float score = 1f + GrudgeAgainst(other) * 2f + (other.IsPlayer ? 1.4f * style.playerBias : 0f) + risk - Mathf.Abs(gap) / tuning.attackRange;
                if (score > bestScore) { bestScore = score; best = other; bestDanger = risk; }
            }
            if (!best) return;
            float chance = (tuning.aggression + tuning.grudgeAggression * GrudgeAgainst(best) + tuning.chanceAggression * bestDanger) * temper * style.fights * seconds
                * (race.RoadRage ? tuning.rageAggression : 1f) * (best.IsPlayer ? style.playerBias : tuning.infighting);
            if (Random.value >= chance) return;
            Attack(best);
            if (best.IsPlayer && Random.value < tuning.pincerChance) CallForHelp();
        }

        public void Attack(Racer who)
        {
            target = who;
            Phase = AttackPhase.LiningUp;
            attackTimer = tuning.attackSeconds;
            planTimer = phaseTimer = dareTimer = slipTimer = 0f;
            sideForced = false;
            Attacks++;
            Plan();
            Move = PickMove();
            if (who.IsPlayer) race.LastAttackOnPlayer = race.RaceTime;
        }

        /// <summary>Attacks in one particular way, shoving to one side: -1 left, 1 right.</summary>
        public void Attack(Racer who, RivalMove move, float side)
        {
            Attack(who);
            Move = move;
            shoveSide = side;
            sideForced = true;
        }

        /// <summary>Asks one rival close by to come at the player from the other side.</summary>
        void CallForHelp()
        {
            foreach (Racer other in race.Racers)
            {
                if (other == self || other.IsPlayer || other.IsWrecked || other.IsGhost || other.Route != Route || Mathf.Abs(other.GapTo(target)) > tuning.attackRange) continue;
                if (!other.TryGetComponent(out RivalDriver friend) || !friend.isActiveAndEnabled || friend.Phase != AttackPhase.None) continue;
                friend.Attack(target, RivalMove.SideSlam, -shoveSide);
                Pincers++;
                return;
            }
        }

        RivalMove PickMove()
        {
            float gap = self.GapTo(target), wall = WallRoom(target, shoveSide);
            Vector4 w = style.moves;
            if (gap < 5f) w.y = 0f;                    // nothing to run into the back of
            if (wall > 9.5f) w.z = 0f;                   // no wall to squeeze against
            if (gap > -5f || gap < -30f) w.w = 0f;     // not in front
            float roll = Random.value * (w.x + w.y + w.z + w.w);
            for (int i = 0; i < 4; i++) if ((roll -= w[i]) <= 0f && w[i] > 0f) return (RivalMove)i;
            return RivalMove.SideSlam;
        }

        // ------------------------------------------------ what is there to shove them into
        /// <summary>0 to about 1.6: how badly a shove to one side (-1 left, 1 right) would end for a car in the next second or two.</summary>
        float Danger(Racer who, float side)
        {
            float speed = Mathf.Max(20f, who.Car.Speed), reach = speed * tuning.foresight, worst = 0f;
            float room = WallRoom(who, side);
            worst = room > 19f ? DropBeside(who, side) ? 1.6f : 0f : Mathf.InverseLerp(9f, 2f, room);
            foreach (float pillar in track.PillarsOn(who.Route))
            {
                float gap = track.Gap(who.Distance, pillar), across = -who.Offset * side;
                if (gap > speed * 0.35f && gap < reach && across > 1f && across < 7f) worst = Mathf.Max(worst, 1.5f);
            }
            foreach (TrafficVehicle v in traffic.Active)
            {
                if (v.Route != who.Route) continue;
                float across = (v.Offset - who.Offset) * side;
                if (across < 1.4f || across > 6.5f) continue;
                float meet = track.Gap(who.Distance, v.Distance) / Mathf.Max(8f, speed - v.Speed * v.Direction);
                if (meet > 0.3f && meet < tuning.foresight) worst = Mathf.Max(worst, v.Direction < 0 ? 1.4f : 1.15f);
            }
            return worst;
        }

        Vector3 Ahead(Racer who, float offset, out Vector3 right)
        {
            track.Sample(who.Distance + who.Car.Speed * 0.8f, offset, who.Route, out Vector3 at, out Quaternion way);
            right = way * Vector3.right;
            return at + Vector3.up * 0.7f;
        }

        /// <summary>Metres from a car's side to the wall, where it will be in a moment. 20 when there is none.</summary>
        float WallRoom(Racer who, float side)
        {
            Vector3 from = Ahead(who, who.Offset, out Vector3 right);
            return Physics.Raycast(from, right * side, out RaycastHit hit, 20f, WallMask) ? hit.distance : 20f;
        }

        bool DropBeside(Racer who, float side)
        {
            float edge = track.HalfWidthAt(who.Distance + who.Car.Speed * 0.8f, who.Route);
            if (edge - who.Offset * side > 11f) return false;
            Vector3 beyond = Ahead(who, side * (edge + 3f), out _);
            return !Physics.Raycast(beyond, Vector3.down, 3f, RoadMask);
        }

        /// <summary>Decides which way to shove. Level with the target already, there is no crossing over.</summary>
        void Plan()
        {
            float left = Danger(target, -1f), right = Danger(target, 1f), across = target.Offset - Offset;
            float edge = track.HalfWidthAt(target.Distance, target.Route) - 1.2f;
            // Somewhere to stand is needed on the other side of the target.
            bool canLeft = target.Offset + 3.2f < edge, canRight = target.Offset - 3.2f > -edge;
            if (!sideForced)
            {
                if (Mathf.Abs(self.GapTo(target)) < 6f && Mathf.Abs(across) > 1.6f) shoveSide = Mathf.Sign(across);
                else if (!canLeft || !canRight) shoveSide = canRight ? 1f : -1f;
                else shoveSide = right + (across > 0f ? 0.35f : 0f) >= left + (across > 0f ? 0f : 0.35f) ? 1f : -1f;
            }
            danger = shoveSide > 0f ? right : left;
        }

        // ------------------------------------------------ the attack
        void Fight(float dt)
        {
            attackTimer -= dt;
            phaseTimer += dt;
            float gap = self.GapTo(target);
            bool spared = target.IsPlayer && target.Car.Drift.IsDrifting && Phase == AttackPhase.LiningUp && Random.value > Mathf.Pow(tuning.driftDare, dt); // most lose their nerve
            bool far = Mathf.Abs(gap) > tuning.attackRange * 1.5f, gone = target.IsWrecked || target.IsGhost || target.Route != Route;
            if (gone || spared || far) { if (Phase != AttackPhase.Strike) GaveUp[gone ? 0 : spared ? 1 : 2]++; EndAttack(); return; }

            if (Phase == AttackPhase.LiningUp)
            {
                if ((planTimer -= dt) <= 0f) { planTimer = 0.2f; Plan(); }
                // In place: wait a moment for something to shove them into, but not for ever.
                if (InPlace(gap) && (danger > 0.55f || phaseTimer > 0.9f)) Enter(AttackPhase.Tell);
                else if (attackTimer <= 0f) { GaveUp[3]++; EndAttack(); }
            }
            else if (Phase == AttackPhase.Tell)
            {
                if (phaseTimer > tuning.tellSeconds[(int)Move]) { Strikes[(int)Move]++; landed = false; Enter(AttackPhase.Strike); }
            }
            else
            {
                float longest = Move == RivalMove.Squeeze ? 1.8f : Move == RivalMove.BrakeCheck ? 0.9f : 1.4f;
                if (landed && Move == RivalMove.SideSlam) longest = Mathf.Min(longest, hitTime + 0.45f); // carry on through, then let go
                bool passed = Move == RivalMove.BrakeCheck ? gap > 1f : Move == RivalMove.Shunt && gap < -1f;
                if (phaseTimer > longest || passed) EndAttack();
            }
        }

        protected override void Jammed()
        {
            if (Phase != AttackPhase.None) EndAttack();
            car.Boosting = boosting = false;
        }

        void Enter(AttackPhase phase) { Phase = phase; phaseTimer = 0f; }

        void EndAttack()
        {
            Phase = AttackPhase.None;
            restTimer = tuning.restSeconds * Random.Range(0.7f, 1.4f) / Mathf.Max(0.5f, style.fights);
            boosting = false;
        }

        bool InPlace(float gap)
        {
            float across = Mathf.Abs(target.Offset - Offset);
            bool right = Mathf.Sign(target.Offset - Offset) == shoveSide, level = Mathf.Abs(target.Car.Speed - car.Speed) < 7f && !car.Staggered && !car.Drift.IsDrifting;
            switch (Move)
            {
                case RivalMove.Shunt: return gap > 5f && gap < 16f && across < 1.8f;
                case RivalMove.BrakeCheck: return gap < -6f && gap > -17f && across < 1.5f;
                case RivalMove.Squeeze: return level && Mathf.Abs(gap) < 2.4f && right && across < 4.6f;
                default: return level && Mathf.Abs(gap) < 2.8f && right && across < 5.6f;
            }
        }

        void Match(float gap, float wantedGap, float low, float high)
        {
            // The speed that closes the gap smoothly, then how far off it this car is.
            float wanted = target.Car.Speed + Mathf.Clamp((gap - wantedGap) * 1.3f, -14f, 16f), wrong = wanted - car.Speed;
            car.SpeedScale = Mathf.Clamp(wanted / car.Tuning.topSpeed + wrong * 0.035f, low, high);
            shedding = wrong < -3.5f;
        }

        protected override bool OverrideLine(ref float line)
        {
            shedding = false;
            if (Phase == AttackPhase.None || !target) return false;
            float gap = self.GapTo(target);
            // Don't chase someone straight into the back of a truck.
            if (TrafficWithin(Offset, Phase == AttackPhase.Strike ? 14f : 30f)) { boosting = false; return false; }
            bool strike = Phase == AttackPhase.Strike, tell = Phase == AttackPhase.Tell;
            switch (Move)
            {
                case RivalMove.Shunt: // drop in behind, then ram, slightly off centre so they go the wanted way
                    line = target.Offset - (strike ? shoveSide * 0.55f : 0f);
                    if (strike) car.SpeedScale = 1.25f; else Match(gap, 9f, 0.7f, 1.2f);
                    boosting = strike || gap > 22f && bar > 0.1f;
                    break;
                case RivalMove.BrakeCheck: // pull across their nose, then stand on the brakes
                    line = target.Offset;
                    if (strike) car.SpeedScale = 0.6f; else Match(gap, -11f, 0.7f, 1.2f);
                    boosting = false;
                    break;
                case RivalMove.Squeeze: // alongside, then lean on them all the way to the wall
                    line = strike ? target.Offset + shoveSide * 5f : target.Offset - shoveSide * (tell ? 3.4f : 3.2f);
                    Match(gap, 0.2f, 0.55f, 1.3f);
                    boosting = !strike && gap > 12f && bar > 0.1f;
                    break;
                default: // alongside, swing away, then right through
                    line = strike ? target.Offset + shoveSide * 11f : target.Offset - shoveSide * (tell ? 4.7f : 3.2f);
                    Match(gap, 0.4f, 0.55f, 1.3f);
                    boosting = !strike && gap > 12f && bar > 0.1f;
                    break;
            }
            if (!strike) line = Mathf.Clamp(line, -9.4f, 10.5f);
            line = Mathf.Clamp(line, -15f, 15f);
            Line = Mathf.Clamp(Offset, -9.4f, 9.4f);
            return true;
        }
    }
}
