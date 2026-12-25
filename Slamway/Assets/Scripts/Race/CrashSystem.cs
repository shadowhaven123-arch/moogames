using System;
using Unity.Cinemachine;
using UnityEngine;

namespace Slamway
{
    /// <summary>
    /// The player's crash: a slow-motion hit, a moment to steer the wreck into rivals, then straight back
    /// on the road at speed.
    /// </summary>
    [DefaultExecutionOrder(-70)]
    public class CrashSystem : MonoBehaviour
    {
        [SerializeField] CrashTuning tuning;
        [SerializeField] RaceManager race;
        [SerializeField] BoostSystem boost;
        [SerializeField] TrafficManager traffic;
        [SerializeField] TrackPath track;
        [SerializeField] PlayerCarInput playerInput;
        [SerializeField] CinemachineCamera shot;
        [SerializeField] ChaseCamera chase;

        Racer player;
        TrackRespawner respawner;
        float timer, shake;
        Vector3 eye;
        bool steering;

        public bool Crashing { get; private set; }
        /// <summary>True once the first impact is over and the wreck can be steered.</summary>
        public bool CanSteer => Crashing && steering;
        /// <summary>Rivals taken out by this wreck.</summary>
        public int Revenge { get; private set; }
        public float LastCrashSeconds { get; private set; }

        public event Action<WreckCause> Crashed;
        public event Action Returned;

        void OnEnable()
        {
            player = race.Player;
            race.Wreck += OnWreck;
            if (playerInput) playerInput.ResetPressed += Skip;
            respawner = player.GetComponent<TrackRespawner>();
            respawner.Respawned += Settle;
        }

        void OnDisable()
        {
            race.Wreck -= OnWreck;
            if (playerInput) playerInput.ResetPressed -= Skip;
            if (respawner) respawner.Respawned -= Settle;
            if (Crashing) SlowMotion.Reset();
        }

        void OnWreck(Racer victim, Racer by, WreckCause cause)
        {
            if (victim == player) Begin(cause);
            else if (Crashing && by == player) { Revenge++; shake = 1f; }
        }

        void Begin(WreckCause cause)
        {
            Crashing = true;
            steering = false;
            timer = 0f;
            Revenge = 0;
            shake = 1.6f;
            SlowMotion.Set(tuning.impactSlowMotion);
            // Behind and above, facing down the road, so left and right still mean left and right.
            Quaternion road = Road();
            float side = player.Offset >= 0f ? -1f : 1f;
            eye = player.transform.position + road * new Vector3(side * 2.6f, 1.9f, -5.6f);
            PlaceShot(0f);
            shot.Priority = 110;
            Crashed?.Invoke(cause);
        }

        Quaternion Road()
        {
            track.Sample(player.Distance, 0f, player.Route, out _, out Quaternion road);
            return road;
        }

        void Skip()
        {
            if (Crashing && timer > tuning.skipAfter) Finish();
        }

        void FixedUpdate()
        {
            if (!CanSteer) return;
            CarInputSource input = player.Car.Input;
            if (!input) return;
            Quaternion road = Road();
            float along = input.Throttle - input.Brake;
            Vector3 push = road * new Vector3(input.Steer * tuning.steerSideways, 0f, along * tuning.steerAlong);
            push += Magnet(road, input.Steer, along);
            // Hold the wreck up a little, so there is time to aim.
            push += Vector3.up * ((1f - tuning.float01) * (9.81f + player.Car.Tuning.extraGravity));
            player.Car.Body.AddForce(push, ForceMode.Acceleration);
        }

        Vector3 Magnet(Quaternion road, float steer, float along)
        {
            if (Mathf.Abs(steer) < 0.2f && Mathf.Abs(along) < 0.2f) return Vector3.zero;
            Vector3 best = Vector3.zero;
            float drop = 0f;
            float nearest = tuning.magnetRange;
            foreach (Racer rival in race.Racers)
            {
                if (rival == player || !rival.isActiveAndEnabled || rival.IsWrecked || rival.IsGhost) continue;
                // Aim at where they will be, since they are usually faster than the wreck.
                Vector3 to = rival.transform.position + rival.Car.Body.linearVelocity * 0.15f - player.transform.position;
                Vector3 local = Quaternion.Inverse(road) * to;
                bool wanted = local.x * steer > 0f || Mathf.Abs(local.x) < 2f && local.z * along > 0f;
                if (!wanted || to.magnitude > nearest) continue;
                nearest = to.magnitude;
                best = to.normalized;
                // Dive when nearly on top of them, or the wreck sails straight over.
                bool close = new Vector2(local.x, local.z).magnitude < tuning.diveRange;
                drop = close && local.y < -0.6f ? tuning.diveForce : 0f;
            }
            return best * tuning.magnet + Vector3.down * drop;
        }

        void LateUpdate()
        {
            if (!Crashing) return;
            float dt = SlowMotion.RealDelta;
            timer += dt;
            shake = Mathf.MoveTowards(shake, 0f, dt * 2.6f);
            if (!steering && timer > tuning.impactSeconds) { steering = true; SlowMotion.Set(tuning.steerSlowMotion); }
            if (timer > tuning.impactSeconds + tuning.steerSeconds) { Finish(); return; }
            PlaceShot(dt);
        }

        void PlaceShot(float dt)
        {
            Vector3 subject = player.transform.position;
            Quaternion road = Road();
            float pull = Mathf.Clamp01(timer / 0.6f);
            Vector3 wanted = subject + road * new Vector3(0f, Mathf.Lerp(1.9f, 4.2f, pull), Mathf.Lerp(-5.6f, -10f, pull));
            eye = Vector3.Lerp(eye, wanted, 1f - Mathf.Exp(-9f * dt));
            // Stay over the road, even when the wreck has gone over the edge.
            float place = track.Project(new Vector3(eye.x, subject.y, eye.z), out float side, out int route), edge = track.HalfWidthAt(place, route) - 1.5f;
            track.Sample(place, Mathf.Clamp(side, -edge, edge), route, out Vector3 ground, out _);
            Vector3 at = new Vector3(ground.x, Mathf.Max(ground.y + 1.6f, eye.y), ground.z);
            Vector3 look = subject + road * Vector3.forward * 3f + Vector3.up * 0.4f;
            Quaternion rotation = Quaternion.LookRotation(look - at);
            float t = Time.unscaledTime * 24f;
            at += rotation * new Vector3(Mathf.PerlinNoise(t, 0f) - 0.5f, Mathf.PerlinNoise(0f, t) - 0.5f, 0f) * (shake * 0.9f);
            shot.transform.SetPositionAndRotation(at, rotation);
        }

        /// <summary>Back on the road at a standstill, so give the player room and a moment to pull away.</summary>
        void Settle()
        {
            player.Protect(tuning.safeSeconds);
            traffic.ClearRoom();
        }

        void Finish()
        {
            Crashing = steering = false;
            LastCrashSeconds = timer;
            SlowMotion.Reset();
            if (Revenge == 0) boost.SetAmount(boost.Amount * tuning.boostKept);
            player.ComeBack(tuning.respawnSpeed);
            Settle();
            shot.Priority = -1;
            chase.Snap();
            Returned?.Invoke();
            race.PlayerCameBack();
        }
    }
}
