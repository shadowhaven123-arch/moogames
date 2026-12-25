using UnityEngine;

namespace Slamway
{
    /// <summary>
    /// Drives a car along a chosen line on the road, drifting when a bend is too tight. Rivals build on it,
    /// and it takes the wheel for the player during takedown shots.
    /// </summary>
    [DefaultExecutionOrder(-120)] // before the car reads its controls
    public class RoadDriver : CarInputSource
    {
        [SerializeField] protected CarController car;
        [SerializeField] protected TrackPath track;
        [SerializeField] protected TrafficManager traffic;

        static readonly float[] Lanes = { 1.875f, 5.625f, 9.375f, -1.875f, -5.625f };
        // With one lane each way there is still room down the middle and along the kerb.
        static readonly float[] AlleyLines = { 0f, 2f, -2f };
        static readonly float[] NarrowLines = { TrackPath.NarrowLane, 0f, 5.6f, -TrackPath.NarrowLane };

        float steer, throttle, brake, tapCooldown, planTimer, jamTimer, backTimer;
        bool tap;
        float? formationSpeed;

        public override float Steer => steer;
        public override float Throttle => throttle;
        public override float Brake => brake;
        /// <summary>Metres right of the road's centre that this driver is aiming for.</summary>
        public float Line { get; protected set; } = 5.625f;
        public float Distance { get; private set; }
        public float Offset { get; private set; }
        /// <summary>The road this car is on now: 0 is the main one, others are branches. Offset is from the middle of it.</summary>
        public int Route { get; private set; }
        /// <summary>The branch this car means to take, or 0.</summary>
        public int Turning { get; private set; }

        protected virtual float LookAhead => 170f;
        protected virtual float LaneChangeCost => 7f;
        protected virtual float OncomingCost => 70f;
        /// <summary>Lets a subclass aim somewhere else, such as at another car.</summary>
        protected virtual bool OverrideLine(ref float line) => false;
        protected virtual void Think(float dt) { }
        /// <summary>Slips a subclass can make: not looking for a better lane, running wide, and braking for nothing.</summary>
        protected virtual bool HoldLine => false;
        protected virtual float LineError => 0f;
        protected virtual float ForcedBrake => 0f;
        protected virtual bool MayDrift => true;
        /// <summary>Whether to take a shortcut that is coming up.</summary>
        protected virtual bool Tempted(TrackPath.Branch way) => false;
        /// <summary>Called as the car starts to reverse away from something. Anything still pushing it on has to stop.</summary>
        protected virtual void Jammed() { }

        public override bool ConsumeBrakeTap() { bool t = tap; tap = false; return t; }

        /// <summary>Starts from where the car is now, so taking over never jerks the wheel.</summary>
        public void TakeOver()
        {
            Locate();
            Line = Mathf.Clamp(Offset, -9.4f, 9.4f);
            planTimer = 0f;
            tapCooldown = 0.4f;
        }

        /// <summary>Holds a lane at a steady speed, for the rolling start.</summary>
        public void HoldFormation(float line, float speed)
        {
            Line = line;
            formationSpeed = speed;
            tap = false;
        }

        public void EndFormation() { formationSpeed = null; tapCooldown = 0.4f; planTimer = 0f; }

        void Locate()
        {
            Distance = track.Project(car.Body.position, out float offset, out int route);
            Offset = offset;
            Route = route;
        }

        const float DecideAt = 260f, LineUpAt = 170f;
        int considered;

        /// <summary>Makes up its mind once about each branch, well before it, then lines up for the way in.</summary>
        void ChooseWay()
        {
            if (Route > 0) { Turning = 0; return; }
            if (Turning > 0)
            {
                // Missed it, or it has just shut.
                float past = track.Gap(track.From(Turning), Distance);
                if (past > 45f || past < -DecideAt - 40f || track.Branches[Turning - 1].closed) Turning = 0;
                return;
            }
            int next = track.BranchAhead(Distance, DecideAt);
            if (next == 0) { considered = 0; return; }
            if (next == considered || track.Gap(Distance, track.From(next)) < LineUpAt) return;
            considered = next;
            if (Tempted(track.Branches[next - 1])) Turning = next;
        }

        /// <summary>Lining up for a branch, or on its way in.</summary>
        protected bool Committed => Turning > 0 && track.Gap(Distance, track.From(Turning)) < LineUpAt;
        int Way(float distance) => Turning > 0 && track.OnBranch(Turning, distance) ? Turning : Route;

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            Locate();
            if (car.Wrecked || car.Locked) return;
            if (formationSpeed is float pace)
            {
                Follow(Line, dt);
                tap = false;
                throttle = Mathf.Clamp01(0.35f + (pace - car.Speed) * 0.5f);
                brake = Mathf.Clamp01((car.Speed - pace - 1.5f) * 0.3f);
                return;
            }
            if (BackingOut(dt)) return;
            Think(dt);
            ChooseWay();
            float line = Line;
            bool attacking = !Committed && OverrideLine(ref line);
            if (!attacking && !HoldLine && (planTimer -= dt) <= 0f) { planTimer = 0.12f; PickLane(); line = Line; }
            if (!attacking) line += LineError;
            // An attack may swing right through to the wall. Otherwise stay off the kerb.
            float ahead = Distance + 10f + car.Speed * 0.5f;
            if (Committed) line = track.OnBranch(Turning, ahead) ? 0f : track.Branches[Turning - 1].entry;
            float edge = track.HalfWidthAt(ahead, Way(ahead)) + (attacking ? 1f : -1.4f);
            line = Mathf.Clamp(line, -edge, edge);
            Follow(line, dt);
            if (ForcedBrake > 0f) { brake = ForcedBrake; throttle = 0f; tap = false; }
        }

        /// <summary>Nose against a wall, pushing gets nowhere: reverse, swinging the nose round to the road, then go again.</summary>
        bool BackingOut(float dt)
        {
            if (backTimer <= 0f)
            {
                jamTimer = car.Speed < 2.5f && throttle > 0.5f ? jamTimer + dt : 0f;
                if (jamTimer < 0.4f) return false;
                jamTimer = 0f;
                backTimer = 1.6f;
                Jammed();
            }
            backTimer -= dt;
            track.Sample(Distance, 0f, Route, out _, out Quaternion road);
            float turn = Vector3.SignedAngle(car.transform.forward, road * Vector3.forward, Vector3.up);
            // Already pointing up the road means a pillar or a parked wreck: make room, and swing the nose to the open side.
            if (Mathf.Abs(turn) < 25f && backTimer < 0.6f) backTimer = 0f;
            float swing = Mathf.Abs(turn) < 25f ? (Offset >= 0f ? 1f : -1f) * (Mathf.Abs(Offset) > track.HalfWidthAt(Distance, Route) - 5f ? -1f : 1f) : Mathf.Clamp(turn / 20f, -1f, 1f);
            steer = -swing; // backwards, the wheel works the other way
            throttle = 0f;
            brake = 1f;
            tap = false;
            return true;
        }

        void PickLane()
        {
            float best = float.MinValue, pick = Line;
            bool narrow = track.Squeeze(Distance, Route) > 0.6f || track.Squeeze(Distance + car.Speed * 0.9f, Route) > 0.6f;
            foreach (float lane in Route > 0 && track.HalfWidthAt(Distance, Route) < 6f ? AlleyLines : narrow ? NarrowLines : Lanes)
            {
                float score = Mathf.Min(LookAhead, Room(lane));
                score -= Mathf.Abs(lane - Offset) * LaneChangeCost;
                if (lane < 0f && Route == 0) score -= OncomingCost;
                if (Mathf.Abs(lane - Line) < 0.1f) score += 20f;
                if (Blocked(lane)) score -= 200f;
                if (score > best) { best = score; pick = lane; }
            }
            Line = pick;
        }

        /// <summary>Clear road in a lane, counted in metres at the speed this car closes on things.</summary>
        float Room(float lane)
        {
            float room = LookAhead;
            foreach (TrafficVehicle v in traffic.Active)
            {
                if (v.Route != Route || Mathf.Abs(v.Offset - lane) > v.Width / 2f + 1.3f) continue;
                float gap = track.Gap(Distance, v.Distance);
                if (gap < -8f) continue;
                // Oncoming cars close faster, so they count as nearer.
                room = Mathf.Min(room, Mathf.Max(0f, v.Direction < 0 ? gap * 0.5f : gap));
            }
            foreach (float pillar in track.PillarsOn(Route))
            {
                float gap = track.Gap(Distance, pillar);
                if (Mathf.Abs(lane) < 1.6f && gap > -4f) room = Mathf.Min(room, gap);
            }
            return room;
        }

        /// <summary>True when something is in the way of moving across to a lane.</summary>
        bool Blocked(float lane)
        {
            if (Mathf.Abs(lane - Offset) < 1.2f) return false;
            float low = Mathf.Min(lane, Offset) - 2.2f, high = Mathf.Max(lane, Offset) + 2.2f;
            foreach (TrafficVehicle v in traffic.Active)
            {
                if (v.Route != Route) continue;
                float gap = track.Gap(Distance, v.Distance);
                if (v.Offset > low && v.Offset < high && Mathf.Abs(v.Offset - Offset) > 1.5f && gap > -8f && gap < 34f) return true;
            }
            bool right = lane > Offset;
            if (traffic.RacerBeside(car, Distance, right ? Offset + 0.5f : low, right ? high : Offset - 0.5f, Route)) return true;
            foreach (float pillar in track.PillarsOn(Route))
            {
                float gap = track.Gap(Distance, pillar);
                if (low < 0f && high > 0f && gap > -5f && gap < 60f) return true;
            }
            return false;
        }

        protected bool TrafficWithin(float line, float metres) => Room(line) < metres;

        void Follow(float line, float dt)
        {
            float reach = 10f + car.Speed * 0.5f;
            track.Sample(Distance + reach, line, Way(Distance + reach), out Vector3 target, out _);
            Vector3 to = target - car.Body.position;
            float error = Vector3.SignedAngle(Vector3.ProjectOnPlane(car.TravelDirection, Vector3.up),
                Vector3.ProjectOnPlane(to, Vector3.up), Vector3.up) * Mathf.Deg2Rad;
            // Sideways push a circle through the target needs, compared with what the tyres give.
            float needed = 2f * Mathf.Sin(error) / Mathf.Max(1f, to.magnitude) * car.Speed * car.Speed / car.CornerScale;
            throttle = 1f;
            brake = 0f;
            tapCooldown -= dt;
            CarTuning t = car.Tuning;

            if (car.Drift.IsDrifting)
            {
                float want = Mathf.Abs(needed), sign = car.Drift.Direction;
                if (needed * sign < 0f) want = -want;
                float into = want > t.driftCornerNeutral
                    ? (want - t.driftCornerNeutral) / (t.driftCornerIn - t.driftCornerNeutral)
                    : -(t.driftCornerNeutral - want) / (t.driftCornerNeutral - t.driftCornerOut);
                steer = Mathf.Clamp(into, -1f, 1f) * sign;
                return;
            }
            steer = Mathf.Clamp(needed / t.cornerAcceleration, -1f, 1f);
            if (Mathf.Abs(needed) > t.cornerAcceleration * 1.02f && tapCooldown <= 0f && car.Speed > 40f && MayDrift) { tap = true; tapCooldown = 1f; }
        }
    }
}
