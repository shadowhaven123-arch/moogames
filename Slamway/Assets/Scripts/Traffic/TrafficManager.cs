using System.Collections.Generic;
using UnityEngine;

namespace Slamway
{
    /// <summary>Keeps a pool of vehicles flowing both ways in a window of road around the player.</summary>
    [DefaultExecutionOrder(-60)]
    public class TrafficManager : MonoBehaviour
    {
        const int RoadLayer = 6;
        const float MergeRoom = 160f, MiddleLane = 5.625f;
        /// <summary>Added to the offset of anyone on a branch, so nothing on the main road counts them as beside it.</summary>
        const float Elsewhere = 1000f;

        [SerializeField] TrafficTuning tuning;
        [SerializeField] TrackPath track;
        [SerializeField] CarController player;
        [SerializeField] TrackRespawner respawner;
        [Tooltip("Repeat a prefab to make it more common.")]
        [SerializeField] TrafficVehicle[] prefabs = new TrafficVehicle[0];
        [Tooltip("Lane centres, metres right of the middle of the road. Negative lanes come towards the player.")]
        [SerializeField] float[] lanes = { 1.875f, 5.625f, 9.375f, -1.875f, -5.625f, -9.375f };
        [Tooltip("Everyone traffic should brake for.")]
        [SerializeField] CarController[] racers = new CarController[0];
        [SerializeField] int seed = 11;

        readonly List<TrafficVehicle> active = new List<TrafficVehicle>();
        Stack<TrafficVehicle>[] pools;
        float[] nextGap;
        Vector2[] racerSpots; // distance, offset
        System.Random random;
        float lastPlayerDistance;

        public IReadOnlyList<TrafficVehicle> Active => active;
        /// <summary>Metres right of the road's centre, or far away from it for anything on another road. Compares with PlayerOffset.</summary>
        public float Across(TrafficVehicle vehicle) => vehicle.Offset + vehicle.Route * Elsewhere;
        public TrafficTuning Tuning => tuning;

        /// <summary>True when another racer is alongside, between two offsets across the road.</summary>
        public bool RacerBeside(CarController self, float distance, float low, float high, int route = 0)
        {
            if (racerSpots == null) return false;
            low += route * Elsewhere;
            high += route * Elsewhere;
            for (int i = 0; i < racers.Length; i++)
                if (racers[i] != self && racers[i].isActiveAndEnabled && racerSpots[i].y > low && racerSpots[i].y < high
                    && Mathf.Abs(track.Gap(distance, racerSpots[i].x)) < 7f) return true;
            return false;
        }
        /// <summary>Metres with nobody going the player's way, for the race start.</summary>
        public float StartRoom { get; set; }
        public float PlayerDistance { get; private set; }
        public float PlayerOffset { get; private set; }
        /// <summary>False when the player is driving the wrong way round the loop.</summary>
        public bool PlayerGoingForward { get; private set; } = true;

        void Awake()
        {
            random = new System.Random(seed);
            pools = new Stack<TrafficVehicle>[prefabs.Length];
            for (int i = 0; i < pools.Length; i++) pools[i] = new Stack<TrafficVehicle>();
            nextGap = new float[lanes.Length];
            for (int i = 0; i < lanes.Length; i++) nextGap[i] = NextGap();
            // Cruising vehicles follow the road exactly, so only wrecks need to touch it.
            Physics.IgnoreLayerCollision(TrafficVehicle.CruisingLayer, RoadLayer, true);
            Physics.IgnoreLayerCollision(TrafficVehicle.CruisingLayer, TrafficVehicle.CruisingLayer, true);
        }

        void OnEnable() { if (respawner) respawner.Respawned += ClearRoom; track.Rerouted += ClearStretch; }
        void OnDisable() { if (respawner) respawner.Respawned -= ClearRoom; track.Rerouted -= ClearStretch; }

        const float InSight = 350f;
        int blockedRoute;
        float blockedFrom, blockedTo;

        /// <summary>The road has moved out from under anything cruising along the old way. What the player can see drives on along it, the rest goes.</summary>
        void ClearStretch(int route)
        {
            for (int i = active.Count - 1; i >= 0; i--)
            {
                if (active[i].Wrecked || !track.OnBranch(route, active[i].Distance)) continue;
                if (Mathf.Abs(Ahead(active[i].Distance)) < InSight) active[i].StayOn(route); else Recycle(i);
            }
        }

        /// <summary>Something lies across a route between two lap distances. Traffic stops short of it.</summary>
        public void Block(int route, float from, float to) { blockedRoute = route; blockedFrom = from; blockedTo = to; }

        public void Remove(TrafficVehicle vehicle)
        {
            int i = active.IndexOf(vehicle);
            if (i >= 0) Recycle(i);
        }

        void Start() => Refill();

        /// <summary>Removes all traffic.</summary>
        public void Clear()
        {
            for (int i = active.Count - 1; i >= 0; i--) Recycle(i);
        }

        /// <summary>Fills the whole window, leaving a clear stretch in front of the player.</summary>
        public void Refill()
        {
            Clear();
            LocatePlayer();
            lastPlayerDistance = PlayerDistance;
            for (int lane = 0; lane < lanes.Length; lane++)
            {
                float at = (lanes[lane] > 0f ? Mathf.Max(StartRoom, tuning.clearAhead) : tuning.clearAhead) + (float)random.NextDouble() * tuning.maxGap;
                while (at < tuning.ahead)
                {
                    if (TrySpawn(lane, at)) at += NextGap(); else at += 15f;
                }
            }
        }

        /// <summary>Puts one vehicle down by hand. Used by tests.</summary>
        public TrafficVehicle Place(int prefab, int lane, float distance)
        {
            TrafficVehicle vehicle = Take(prefab);
            Launch(vehicle, lane, distance);
            return vehicle;
        }

        /// <summary>Metres from the player to a point on the loop, positive ahead.</summary>
        public float Ahead(float distance) =>
            Mathf.Repeat(distance - PlayerDistance + track.Length / 2f, track.Length) - track.Length / 2f;

        /// <summary>Clears the road just ahead of the player, for a safe return.</summary>
        public void ClearRoom()
        {
            LocatePlayer();
            for (int i = active.Count - 1; i >= 0; i--)
            {
                float gap = Ahead(active[i].Distance);
                if (gap > -25f && gap < tuning.clearAhead) Recycle(i);
            }
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            LocatePlayer();
            racerSpots ??= new Vector2[racers.Length];
            for (int i = 0; i < racers.Length; i++)
            {
                racerSpots[i].x = track.Project(racers[i].Body.position, out float side, out int route);
                racerSpots[i].y = side + route * Elsewhere;
            }
            // A jump means the player was moved, so the old traffic is in the wrong place.
            float jump = Mathf.Abs(Mathf.Repeat(PlayerDistance - lastPlayerDistance + track.Length / 2f, track.Length) - track.Length / 2f);
            if (jump > 60f) { Refill(); return; }
            lastPlayerDistance = PlayerDistance;

            for (int i = active.Count - 1; i >= 0; i--)
            {
                TrafficVehicle vehicle = active[i];
                float gap = Ahead(vehicle.Distance);
                bool gone = gap > tuning.ahead + 60f || gap < -tuning.behind;
                bool cleared = vehicle.Wrecked && vehicle.WreckTime > tuning.wreckSeconds && (gap < -15f || gap > 250f);
                bool fell = vehicle.Wrecked && FellOff(vehicle);
                if (gone || cleared || fell) { Recycle(i); continue; }

                if (vehicle.Wrecked) { vehicle.Tumble(track, dt); continue; }
                float cruise = vehicle.Direction > 0 ? tuning.sameWaySpeed : tuning.oncomingSpeed;
                float safe = Mathf.Min(cruise, SafeSpeed(vehicle));
                float rate = safe < vehicle.Speed ? tuning.braking : tuning.acceleration;
                vehicle.Speed = Mathf.MoveTowards(vehicle.Speed, safe, rate * dt);
                vehicle.Cruise(track, dt);
            }
            TopUp();
        }

        bool FellOff(TrafficVehicle vehicle)
        {
            track.Sample(vehicle.Distance, 0f, vehicle.Route, out Vector3 road, out _);
            return vehicle.transform.position.y < road.y - 20f;
        }

        void LocatePlayer()
        {
            PlayerDistance = track.Project(player.Body.position, out float offset, out int route);
            PlayerOffset = offset + route * Elsewhere;
            track.Sample(PlayerDistance, 0f, route, out _, out Quaternion facing);
            PlayerGoingForward = Vector3.Dot(facing * Vector3.forward, player.TravelDirection) > 0f;
        }

        /// <summary>Fastest speed that can still stop behind whatever is ahead in the lane.</summary>
        float SafeSpeed(TrafficVehicle self)
        {
            float room = float.MaxValue, leaderSpeed = 0f;
            bool merging = track.MergesWithin(self.Distance, self.Direction, MergeRoom);
            void Consider(float distance, float offset, float width, float length, float speed)
            {
                if (Mathf.Abs(offset - Across(self)) > (width + self.Width) / 2f + 0.2f) return;
                float gap = Mathf.Repeat((distance - self.Distance) * self.Direction, track.Length);
                gap -= (length + self.Length) / 2f + 5f;
                if (gap < room && gap > -self.Length) { room = gap; leaderSpeed = Mathf.Max(0f, speed); }
            }
            foreach (TrafficVehicle other in active)
            {
                if (other == self) continue;
                if (merging && !other.Wrecked && other.Direction == self.Direction && other.Lane != self.Lane && track.MergesWithin(other.Distance, other.Direction, MergeRoom))
                {
                    // Lanes join ahead, so drop in behind whoever is in front, whichever lane they are in now.
                    float lead = track.Gap(self.Distance, other.Distance) * self.Direction;
                    float gap = lead - (other.Length + self.Length) / 2f - 5f;
                    if (lead > 0f && gap < room) { room = gap; leaderSpeed = Mathf.Max(0f, gap < 0f ? other.Speed + gap : other.Speed); }
                    continue;
                }
                Consider(other.Distance, Across(other), other.Width, other.Length, other.Wrecked ? 0f : other.Speed);
            }
            // They brake for a slow player ahead, but never dodge or stop for one charging at them.
            if (self.Direction > 0)
                for (int i = 0; i < racers.Length; i++)
                    if (racers[i].isActiveAndEnabled) Consider(racerSpots[i].x, racerSpots[i].y, 2f, 4.5f, racers[i].ForwardSpeed);
            if (blockedRoute > 0 && self.Route == blockedRoute)
            {
                float gap = track.Gap(self.Distance, self.Direction > 0 ? blockedFrom : blockedTo) * self.Direction - self.Length / 2f - 4f;
                if (gap > -4f && gap < room) { room = gap; leaderSpeed = 0f; }
            }
            if (room > 200f) return float.MaxValue;
            return Mathf.Sqrt(leaderSpeed * leaderSpeed + 2f * tuning.braking * 0.7f * Mathf.Max(0f, room));
        }

        void TopUp()
        {
            for (int lane = 0; lane < lanes.Length; lane++)
            {
                float furthest = -tuning.behind, nearest = tuning.ahead;
                foreach (TrafficVehicle vehicle in active)
                {
                    if (vehicle.Lane != lane) continue;
                    float gap = Ahead(vehicle.Distance);
                    furthest = Mathf.Max(furthest, gap);
                    nearest = Mathf.Min(nearest, gap);
                }
                if (tuning.ahead - furthest > nextGap[lane] && TrySpawn(lane, tuning.ahead)) nextGap[lane] = NextGap();
                // When the player is slow, traffic catches up from behind instead.
                bool catchingUp = lanes[lane] > 0f && player.Speed < tuning.sameWaySpeed - 3f;
                if (catchingUp && nearest + tuning.behind > nextGap[lane] + 10f && TrySpawn(lane, 5f - tuning.behind)) nextGap[lane] = NextGap();
            }
        }

        bool TrySpawn(int lane, float ahead)
        {
            float side = Mathf.Sign(lanes[lane]);
            // Only one lane goes through a narrow stretch, so new traffic there starts out in it.
            if (Mathf.Abs(Mathf.Abs(lanes[lane]) - MiddleLane) > 0.1f && track.MergesWithin(PlayerDistance + ahead, (int)side, MergeRoom)) return false;
            int busy = 0;
            for (int other = 0; other < lanes.Length; other++)
            {
                if (Mathf.Sign(lanes[other]) != side) continue;
                if (other == lane) continue;
                foreach (TrafficVehicle vehicle in active)
                {
                    if (vehicle.Lane != other || Mathf.Abs(Ahead(vehicle.Distance) - ahead) > tuning.openLaneDistance + vehicle.Length / 2f) continue;
                    busy++;
                    break;
                }
            }
            if (busy >= tuning.maxAbreast) return false;
            Launch(Take(random.Next(prefabs.Length)), lane, PlayerDistance + ahead);
            return true;
        }

        void Launch(TrafficVehicle vehicle, int lane, float distance)
        {
            int direction = lanes[lane] > 0f ? 1 : -1;
            float speed = direction > 0 ? tuning.sameWaySpeed : tuning.oncomingSpeed;
            vehicle.Launch(track, lane, direction, Mathf.Repeat(distance, track.Length), lanes[lane], speed, tuning);
            active.Add(vehicle);
        }

        TrafficVehicle Take(int index)
        {
            if (pools[index].Count > 0) return pools[index].Pop();
            TrafficVehicle vehicle = Instantiate(prefabs[index], transform);
            vehicle.PoolIndex = index;
            return vehicle;
        }

        void Recycle(int i)
        {
            TrafficVehicle vehicle = active[i];
            active.RemoveAt(i);
            vehicle.gameObject.SetActive(false);
            pools[vehicle.PoolIndex].Push(vehicle);
        }

        float NextGap() => Mathf.Lerp(tuning.minGap, tuning.maxGap, (float)random.NextDouble());
    }
}
