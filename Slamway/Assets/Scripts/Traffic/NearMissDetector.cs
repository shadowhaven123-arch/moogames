using System;
using UnityEngine;

namespace Slamway
{
    public struct NearMiss
    {
        public TrafficVehicle Vehicle;
        /// <summary>Metres between the two cars at the closest point.</summary>
        public float Gap;
        public bool Oncoming;
        /// <summary>1 for the first, then 2, 3 and so on while the chain lasts.</summary>
        public int Chain;
    }

    /// <summary>Spots traffic that passes close beside the player without touching. Boost will listen to this.</summary>
    [DefaultExecutionOrder(-55)]
    public class NearMissDetector : MonoBehaviour
    {
        [SerializeField] TrafficManager traffic;
        [SerializeField] CarController player;
        [SerializeField] Vector2 playerSize = new Vector2(1.95f, 4.4f);

        float chainTimer, sinceHit = 10f;
        int chain;

        public event Action<NearMiss> Missed;
        /// <summary>Speed into the other vehicle, m/s.</summary>
        public event Action<float> HitTraffic;
        public int Total { get; private set; }

        void OnCollisionEnter(Collision collision)
        {
            if (!collision.gameObject.TryGetComponent(out TrafficVehicle vehicle)) return;
            vehicle.Passing = false;
            sinceHit = 0f;
            chain = 0;
            float into = collision.contactCount > 0 ? Mathf.Abs(Vector3.Dot(collision.relativeVelocity, collision.GetContact(0).normal)) : 0f;
            HitTraffic?.Invoke(into);
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            sinceHit = player.Wrecked ? 0f : sinceHit + dt; // tumbling past traffic is no near miss
            chainTimer -= dt;
            if (chainTimer <= 0f) chain = 0;
            TrafficTuning tuning = traffic.Tuning;

            // A sliding car is wider across the road.
            float slip = player.SlipAngle * Mathf.Deg2Rad;
            float cos = Mathf.Abs(Mathf.Cos(slip)), sin = Mathf.Abs(Mathf.Sin(slip));
            float width = playerSize.x * cos + playerSize.y * sin, length = playerSize.y * cos + playerSize.x * sin;

            foreach (TrafficVehicle vehicle in traffic.Active)
            {
                if (vehicle.Wrecked) continue;
                bool beside = Mathf.Abs(traffic.Ahead(vehicle.Distance)) < (vehicle.Length + length) / 2f;
                if (beside)
                {
                    float gap = Mathf.Max(0f, Mathf.Abs(traffic.Across(vehicle) - traffic.PlayerOffset) - (vehicle.Width + width) / 2f);
                    if (!vehicle.Passing) { vehicle.Passing = true; vehicle.ClosestGap = gap; }
                    else vehicle.ClosestGap = Mathf.Min(vehicle.ClosestGap, gap);
                }
                else if (vehicle.Passing)
                {
                    vehicle.Passing = false;
                    float closing = Mathf.Abs(player.Speed - vehicle.Speed * vehicle.Direction);
                    if (vehicle.ClosestGap > tuning.nearMissGap || closing < tuning.nearMissSpeed || sinceHit < 1f) continue;
                    chain++;
                    Total++;
                    chainTimer = tuning.chainSeconds;
                    Missed?.Invoke(new NearMiss { Vehicle = vehicle, Gap = vehicle.ClosestGap, Oncoming = vehicle.Direction < 0, Chain = chain });
                }
            }
        }
    }
}
