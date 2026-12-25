using System;
using UnityEngine;

namespace Slamway
{
    /// <summary>
    /// The chimney in Meridian City. Boosting past the beacons brings it down across the main road, once a race, and
    /// from then on everyone takes the detour through the power station. A new race loads the scene again and puts it back.
    /// </summary>
    [DefaultExecutionOrder(-65)] // after the cars and traffic know where they are
    public class StackFall : MonoBehaviour
    {
        // ------------------------------------------------ settings
        [Tooltip("Lap distances where boosting sets it off.")]
        [SerializeField] Vector2 zone = new Vector2(1712f, 1870f);
        [Tooltip("Lap distances the stack lands between.")]
        [SerializeField] Vector2 under = new Vector2(1975f, 2048f);
        [SerializeField] int route = 3;
        [SerializeField] float holdSeconds = .35f, fallSeconds = 3.5f, warnFrom = 260f;
        [Tooltip("Slowest and fastest it may fall, so it lands behind a player who keeps going.")]
        [SerializeField] Vector2 rates = new Vector2(.6f, 1.35f);
        // ------------------------------------------------
        const float Spare = .3f, DecideFor = .6f, TurnRoom = 1f, BoostPush = 14f, BoostTop = 97f, OncomingWait = 2.5f, TrappedSeconds = 2.5f;

        [SerializeField] TrackPath track;
        [SerializeField] RaceManager race;
        [SerializeField] TakedownSystem takedowns;
        [SerializeField] TrafficManager traffic;
        [SerializeField] ChaseCamera chase;
        [SerializeField] StackMotion motion;
        [SerializeField] StackCrusher crusher;
        [SerializeField] StackWarning warning;
        [SerializeField] StackPrompt prompt;
        [SerializeField] StackGate[] gates = new StackGate[0];
        [Tooltip("Across the main road where the detour leaves it, and where it comes back.")]
        [SerializeField] RoadBlocker[] entry = new RoadBlocker[0], exit = new RoadBlocker[0];
        [SerializeField] ParticleSystem crackDust, landDust, trailDust;
        [SerializeField] AudioSource voice;
        [SerializeField] AudioClip groan, landing;

        BoostSystem boost;
        TrackRespawner respawner;
        float held, share, rate = 1f, sinceStart, sinceOpen, trapped;
        bool passing, opened;

        public bool Falling { get; private set; }
        public bool Fallen { get; private set; }
        /// <summary>The detour is open and is now the main road.</summary>
        public bool Opened => opened;
        /// <summary>Nobody is left on the old road, and it is shut at both ends.</summary>
        public bool Settled { get; private set; }
        public bool Armed { get; private set; }
        public float Seconds => sinceStart;
        public Vector2 Zone => zone;
        public Vector2 Under => under;
        public event Action Started, Landed;

        void Start()
        {
            boost = race.Player.GetComponent<BoostSystem>();
            respawner = race.Player.GetComponent<TrackRespawner>();
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            // On the step the road moves, the racers still think they are on the main one.
            bool settling = opened && !Settled;
            if (!Falling && !Fallen) Watch(dt);
            else if (Falling) Fall(dt);
            if (settling) Settle(dt);
        }

        void Update()
        {
            if (!Armed || takedowns.CarDrivesItself) return;
            Racer player = race.Player;
            float wait = Mathf.Max(0f, track.Gap(player.Distance, zone.x)) / Mathf.Max(20f, player.Car.ForwardSpeed);
            // Boost lit now has to last until the zone, or it is wasted.
            bool early = wait > 0f && boost.Amount < (wait + holdSeconds) * boost.Tuning.burnRate;
            prompt.Offer(!boost.Ready && !boost.IsBoosting ? "GET BOOST TO DROP THE CHIMNEY" : early ? "SAVE BOOST FOR THE CHIMNEY" : "BOOST TO DROP THE CHIMNEY");
        }

        void Watch(float dt)
        {
            Racer player = race.Player;
            bool playing = race.State == RaceState.Racing || race.State == RaceState.FreeDrive;
            float into = track.Gap(zone.x, player.Distance);
            Armed = playing && traffic.PlayerGoingForward && !player.IsWrecked && player.Route == 0 && into > -warnFrom && player.Car.ForwardSpeed > 5f && track.Gap(player.Distance, zone.y) > (held > 0f ? -40f : 0f); // boost lit inside still counts just past the end
            warning.On = Armed;
            bool pushing = Armed && into > 0f && boost.IsBoosting && !takedowns.CarDrivesItself;
            held = pushing ? held + dt : 0f;
            if (held >= holdSeconds) Drop();
        }

        /// <summary>Starts the fall.</summary>
        void Drop()
        {
            Falling = true;
            Armed = false;
            warning.On = true;
            motion.Break();
            crackDust.Play(true);
            trailDust.Play(true);
            voice.PlayOneShot(groan);
            chase.Shake(.25f);
            prompt.Shout("IT'S COMING DOWN!", 1.4f);
            Started?.Invoke();
        }

        void Fall(float dt)
        {
            sinceStart += dt;
            Pace(dt);
            share = Mathf.Min(1f, share + rate * dt / fallSeconds);
            motion.Pose(share);
            crusher.Sweep();
            chase.Shake(.08f + .2f * share * share);
            if (share >= 1f) Land();
        }

        /// <summary>
        /// Times the landing by where the player will be. Someone who can get through does, with it crashing down
        /// behind them. Anyone too slow finds it already across the road and the detour open.
        /// </summary>
        void Pace(float dt)
        {
            if (share > .9f) return;
            Racer player = race.Player;
            float left = (1f - share) * fallSeconds, near = Eta(track.Gap(player.Distance, under.x)), far = Eta(track.Gap(player.Distance, under.y));
            bool can = far + Spare <= left / rates.x;
            if (sinceStart < DecideFor || can) passing = can;
            float want = far <= 0f ? rates.y : passing ? left / (far + Spare) : near < left ? left / Mathf.Max(.1f, near - .15f) : 1f;
            rate = Mathf.MoveTowards(rate, Mathf.Clamp(want, rates.x, rates.y), 2.5f * dt);
            // Open early for them, but never so late that the road changes under their wheels.
            if (!passing && !opened && sinceStart > DecideFor && Eta(track.Gap(player.Distance, track.From(route))) > TurnRoom)
            {
                Open();
                prompt.Shout("TAKE THE DETOUR", 2.5f);
            }
        }

        /// <summary>Seconds until the player has gone some metres, counting on boost if it is lit.</summary>
        float Eta(float metres)
        {
            if (metres <= 0f) return 0f;
            float v = Mathf.Max(1f, race.Player.Car.ForwardSpeed);
            if (!boost.IsBoosting) return metres / v;
            float top = Mathf.Max(v, BoostTop), run = (top * top - v * v) / (2f * BoostPush);
            return metres < run ? (Mathf.Sqrt(v * v + 2f * BoostPush * metres) - v) / BoostPush : (top - v) / BoostPush + (metres - run) / top;
        }

        void Land()
        {
            Falling = false;
            Fallen = true;
            warning.On = false;
            motion.Land();
            crusher.Land();
            trailDust.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            landDust.Play(true);
            voice.Stop();
            voice.PlayOneShot(landing);
            AudioLevels.MakeRoom(1.2f);
            float away = Vector3.Distance(race.Player.transform.position, transform.position + transform.forward * 46f);
            chase.Shake(Mathf.Lerp(1f, .3f, away / 250f));
            Open();
            Landed?.Invoke();
        }

        void Open()
        {
            if (opened) return;
            opened = true;
            foreach (StackGate gate in gates) gate.Smash();
            traffic.Block(route, under.x, under.y);
            track.Branches[route - 1].hidden = false;   // there may be people on the old road for a while
            track.Reroute(route);
        }

        /// <summary>Shuts the old road behind the last to leave it.</summary>
        void Settle(float dt)
        {
            sinceOpen += dt;
            Racer player = race.Player;
            bool oncoming = false, leaving = false, anyone = false;
            foreach (TrafficVehicle v in traffic.Active)
            {
                if (v.Wrecked || v.Route != route) continue;
                if (v.Direction < 0 && track.Gap(v.Distance, under.x) > 0f) oncoming = true;
                if (v.Direction > 0 && track.Gap(under.x, v.Distance) > 0f) leaving = true;
            }
            foreach (Racer who in race.Racers)
            {
                if (!who.isActiveAndEnabled || who.Route != route) continue;
                anyone = true;
                if (track.Gap(under.x, who.Distance) > 0f) leaving = true;
            }
            if (!oncoming || sinceOpen > OncomingWait) foreach (RoadBlocker b in entry) b.Raise();
            if (!leaving && Fallen) foreach (RoadBlocker b in exit) b.Raise();

            // Caught between the block and the rubble, there is nowhere to go.
            bool stuck = Fallen && player.Route == route && !player.IsWrecked && player.Car.Speed < 6f && track.Gap(track.From(route), player.Distance) > 35f && track.Gap(player.Distance, under.y) > 0f;
            trapped = stuck ? trapped + dt : 0f;
            if (trapped > TrappedSeconds) { trapped = 0f; respawner.Respawn(); }

            if (anyone || !Fallen || !crusher.Solid) return;
            foreach (RoadBlocker b in entry) if (!b.Up) return;
            foreach (RoadBlocker b in exit) if (!b.Up) return;
            track.Branches[route - 1].hidden = true;
            Settled = true;
        }
    }
}
