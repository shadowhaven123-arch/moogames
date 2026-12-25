using UnityEngine;

namespace Slamway.Tests
{
    /// <summary>Test driver: fixed controls, or follows the road and drifts when a bend is too tight.</summary>
    public class ScriptedInput : CarInputSource
    {
        public float steer, throttle, brake;
        public bool boost;
        public override bool Boost => boost;
        public bool followRoad, allowDrift = true;
        [Tooltip("Slow down: no way past the traffic yet.")]
        public bool trapped;
        [Tooltip("The branch to take when it comes up, or 0 to stay on the main road.")]
        public int route;
        public float lane = 3f;
        public TrackPath track;
        public CarController car;
        public int Taps { get; private set; }

        bool tap;
        float tapCooldown;

        public override float Steer => steer;
        public override float Throttle => throttle;
        public override float Brake => brake;
        public void Tap() => tap = true;
        public override bool ConsumeBrakeTap() { bool t = tap; tap = false; if (t) Taps++; return t; }

        void Update()
        {
            if (!followRoad) return;
            float here = track.Project(car.transform.position, out _, out int on);
            float reach = 10f + car.Speed * 0.5f, across = lane;
            bool nearIt = route > 0 && track.Gap(here, track.From(route)) is > 0f and < 170f;
            int way = track.OnBranch(route, here + reach) ? route : 0;
            // Already on another road, because the main one moved: see it through.
            if (way == 0 && on > 0 && track.OnBranch(on, here + reach)) way = on;
            if (way > 0 && way == route) across = 0f; else if (nearIt) across = track.Branches[route - 1].entry;
            float edge = track.HalfWidthAt(here + reach, way) - 1.6f;
            track.Sample(here + reach, Mathf.Clamp(across, -edge, edge), way, out Vector3 target, out _);
            Vector3 to = target - car.transform.position;
            float error = Vector3.SignedAngle(Vector3.ProjectOnPlane(car.TravelDirection, Vector3.up),
                Vector3.ProjectOnPlane(to, Vector3.up), Vector3.up) * Mathf.Deg2Rad;
            // Turn rate a circle through the target would need, as a share of what the tyres give.
            float needed = 2f * Mathf.Sin(error) / to.magnitude * car.Speed * car.Speed;
            throttle = trapped ? 0f : 1f;
            tapCooldown -= Time.deltaTime;
            CarTuning t = car.Tuning;

            if (car.Drift.IsDrifting)
            {
                float want = Mathf.Abs(needed), sign = car.Drift.Direction;
                if (needed * sign < 0f) want = -want;
                float into = want > t.driftCornerNeutral
                    ? (want - t.driftCornerNeutral) / (t.driftCornerIn - t.driftCornerNeutral)
                    : -(t.driftCornerNeutral - want) / (t.driftCornerNeutral - t.driftCornerOut);
                steer = Mathf.Clamp(into, -1f, 1f) * sign;
            }
            else
            {
                steer = Mathf.Clamp(needed / t.cornerAcceleration, -1f, 1f);
                brake = trapped ? 1f : 0f;
                if (Mathf.Abs(needed) > t.cornerAcceleration * 1.02f)
                {
                    if (allowDrift && tapCooldown <= 0f) { Tap(); tapCooldown = 1f; }
                    else if (!allowDrift) { brake = 1f; throttle = 0f; }
                }
            }
        }
    }
}
