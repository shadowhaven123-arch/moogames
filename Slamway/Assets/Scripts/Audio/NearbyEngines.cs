using UnityEngine;
using UnityEngine.Audio;

namespace Slamway
{
    /// <summary>
    /// Engines for the closest rivals and traffic, heard from where they are, rising as they come and falling as they go.
    /// A handful of voices is shared out by distance. Near misses get a rush of air.
    /// </summary>
    public class NearbyEngines : MonoBehaviour
    {
        [SerializeField] RaceManager race;
        [SerializeField] TrafficManager traffic;
        [SerializeField] SoundPool pool;
        [SerializeField] AudioMixerGroup group;
        [Tooltip("One for each rival, in the order they are lined up. Traffic carries its own.")]
        [SerializeField] AudioClip[] rivalEngines = new AudioClip[0], whooshes = new AudioClip[0];
        [SerializeField] int voices = 9;
        [SerializeField] float hearing = 95f;
        [Range(0f, 1f)] [SerializeField] float rivalVolume = 1f, trafficVolume = 0.85f, whooshVolume = 1f;
        [Tooltip("1 is how real sound behaves. A little more is easier to notice.")]
        [SerializeField] float doppler = 1.3f;

        class Voice
        {
            public AudioSource Source;
            public Racer Racer;
            public TrafficVehicle Vehicle;
            public float Level, Character;
            public bool Free => !Racer && !Vehicle;
            public Vector3 Place => Racer ? Racer.transform.position : Vehicle.transform.position;
            public bool Silent => Racer ? !Racer.isActiveAndEnabled || Racer.IsWrecked : !Vehicle.isActiveAndEnabled || Vehicle.Wrecked;
        }

        Voice[] all;
        NearMissDetector misses;
        Transform ears;

        /// <summary>How many engines can be heard right now.</summary>
        public int Heard { get; private set; }
        /// <summary>How far movement is bending pitches right now: the most up and the most down.</summary>
        public float Rising { get; private set; } = 1f;
        public float Falling { get; private set; } = 1f;

        void Awake()
        {
            all = new Voice[voices];
            for (int i = 0; i < voices; i++)
            {
                var source = new GameObject("Nearby engine").AddComponent<AudioSource>();
                source.transform.SetParent(transform, false);
                source.outputAudioMixerGroup = group;
                source.loop = true;
                source.playOnAwake = false;
                source.spatialBlend = 1f;
                source.spread = 40f;
                source.dopplerLevel = 0f; // done by hand below, so respawns and camera cuts never make it squeal
                source.rolloffMode = AudioRolloffMode.Logarithmic;
                source.minDistance = 9f;
                source.maxDistance = hearing;
                source.priority = 170;
                all[i] = new Voice { Source = source };
            }
        }

        void OnEnable()
        {
            misses = race.Player.GetComponent<NearMissDetector>();
            if (misses) misses.Missed += OnMiss;
        }

        void OnDisable() { if (misses) misses.Missed -= OnMiss; }

        void OnMiss(NearMiss miss)
        {
            float closing = Mathf.Abs(race.Player.Car.Speed - miss.Vehicle.Speed * miss.Vehicle.Direction);
            float fast = Mathf.InverseLerp(12f, 110f, closing);
            pool.PlayAny(whooshes, whooshVolume * Mathf.Lerp(0.35f, 1f, fast), miss.Vehicle.transform.position, Mathf.Lerp(0.85f, 1.35f, fast));
        }

        void LateUpdate()
        {
            if (!ears) { if (!Camera.main) return; ears = Camera.main.transform; }
            Share();
            float dt = Time.deltaTime, slow = Mathf.Lerp(0.55f, 1f, Time.timeScale);
            Vector3 own = race.Player.Car.Body.linearVelocity;
            Heard = 0;
            Rising = Falling = 1f;
            foreach (Voice v in all)
            {
                if (v.Free) continue;
                Vector3 to = v.Place - ears.position;
                float far = to.magnitude;
                bool quiet = v.Silent || far > hearing;
                v.Level = Mathf.MoveTowards(v.Level, quiet ? 0f : 1f, dt * 6f);
                if (quiet && v.Level <= 0f) { v.Source.Stop(); v.Racer = null; v.Vehicle = null; continue; }
                v.Source.transform.position = v.Place;
                Vector3 theirs;
                float pitch, loud;
                if (v.Racer)
                {
                    CarController car = v.Racer.Car;
                    theirs = car.Body.linearVelocity;
                    pitch = Mathf.Lerp(0.5f, 1.35f, CarAudio.RevsAt(car.Speed / car.Tuning.topSpeed, 5, out _)) * v.Character;
                    loud = rivalVolume * (car.Boosting ? 1f : 0.8f);
                }
                else
                {
                    theirs = v.Vehicle.transform.forward * v.Vehicle.Speed;
                    pitch = Mathf.Lerp(0.6f, 1.15f, v.Vehicle.Speed / 30f) * v.Character;
                    loud = trafficVolume;
                }
                Vector3 way = to / Mathf.Max(far, 0.5f);
                float shift = (343f + Vector3.Dot(own, way) * doppler) / Mathf.Max(170f, 343f + Vector3.Dot(theirs, way) * doppler);
                shift = Mathf.Clamp(shift, 0.6f, 1.7f);
                Rising = Mathf.Max(Rising, shift);
                Falling = Mathf.Min(Falling, shift);
                v.Source.pitch = pitch * shift * slow;
                // The curve never quite reaches silence, so the last stretch is faded by hand.
                v.Source.volume = loud * v.Level * AudioLevels.EngineRoom * Mathf.InverseLerp(hearing, hearing * 0.6f, far);
                Heard++;
            }
        }

        /// <summary>Gives the closest unheard vehicle a voice, one a frame, taking it from the furthest if none is free.</summary>
        void Share()
        {
            float best = hearing * 0.95f;
            Racer racer = null;
            TrafficVehicle vehicle = null;
            for (int i = 0; i < race.Racers.Count; i++)
            {
                Racer r = race.Racers[i];
                if (r.IsPlayer || !r.isActiveAndEnabled || r.IsWrecked) continue;
                float far = Vector3.Distance(r.transform.position, ears.position) * 0.7f; // rivals matter more
                if (far < best && !Has(r, null)) { best = far; racer = r; }
            }
            for (int i = 0; i < traffic.Active.Count; i++)
            {
                TrafficVehicle t = traffic.Active[i];
                if (t.Wrecked) continue;
                float far = Vector3.Distance(t.transform.position, ears.position);
                if (far < best && !Has(null, t)) { best = far; vehicle = t; racer = null; }
            }
            if (!racer && !vehicle) return;
            Voice take = null;
            float furthest = best + 8f;
            foreach (Voice v in all)
            {
                if (v.Free) { take = v; break; }
                float far = Vector3.Distance(v.Place, ears.position) * (v.Racer ? 0.7f : 1f);
                if (far > furthest) { furthest = far; take = v; }
            }
            if (take == null) return;
            take.Racer = racer;
            take.Vehicle = racer ? null : vehicle;
            take.Level = 0f;
            take.Character = racer ? 1f : vehicle.EngineTone;
            take.Source.clip = racer ? EngineOf(racer) : vehicle.Engine;
            take.Source.volume = 0f;
            take.Source.time = Random.value * take.Source.clip.length * 0.95f;
            take.Source.Play();
        }

        public AudioClip EngineOf(Racer rival)
        {
            int number = 0;
            foreach (Racer r in race.Racers)
            {
                if (r == rival) return rivalEngines[number % rivalEngines.Length];
                if (!r.IsPlayer) number++;
            }
            return null;
        }

        bool Has(Racer racer, TrafficVehicle vehicle)
        {
            foreach (Voice v in all) if (racer ? v.Racer == racer : v.Vehicle == vehicle) return true;
            return false;
        }
    }
}
