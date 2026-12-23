using UnityEngine;

namespace Slamway
{
    /// <summary>
    /// The player's engine, wind and boost. The engine is six recordings of one car: low, middle and high revs, pulling
    /// and coasting. They fade into each other, so each is only ever played near its real pitch.
    /// </summary>
    public class CarAudio : MonoBehaviour
    {
        [SerializeField] CarController car;
        [SerializeField] BoostSystem boost;
        [SerializeField] AudioSource wind, boostLoop, turbo, oneShots;
        [Tooltip("Low, middle, high.")]
        [SerializeField] AudioSource[] pulling = new AudioSource[0], coasting = new AudioSource[0];
        [Tooltip("The engine note in each recording, Hz.")]
        [SerializeField] float[] notes = { 155f, 240f, 370f };
        [SerializeField] AudioClip boostStart, blowOff, shift;
        [SerializeField] AudioClip[] pops = new AudioClip[0];

        [Header("Engine")]
        [SerializeField] int gears = 5;
        [Tooltip("Engine note at idle and at the red line, Hz.")]
        [SerializeField] float idleNote = 52f, redlineNote = 320f;
        [Range(0f, 1f)] [SerializeField] float engineVolume = 0.95f, turboVolume = 0.24f, popVolume = 0.85f;
        [Tooltip("Seconds the engine drops out for a gear change.")]
        [SerializeField] float shiftSeconds = 0.11f;

        [Header("Wind and boost")]
        [Range(0f, 1f)] [SerializeField] float windVolume = 0.45f;
        [Range(0f, 1f)] [SerializeField] float boostVolume = 0.8f;

        float load, spool, shifting, nextPop, sinceLift = 10f;
        int popsLeft;
        bool onIt;

        /// <summary>0 at idle, 1 at the red line.</summary>
        public float Revs { get; private set; }
        public int Gear { get; private set; }
        public int Shifts { get; private set; }
        public int Pops { get; private set; }

        void OnEnable() => boost.BoostStarted += PlayStart;
        void OnDisable() => boost.BoostStarted -= PlayStart;
        void PlayStart() => oneShots.PlayOneShot(boostStart, boostVolume);

        /// <summary>Each gear starts part way up the revs, so the note climbs, drops and climbs again.</summary>
        public static float RevsAt(float speed, int gears, out int gear)
        {
            float along = Mathf.Clamp(speed, 0f, 0.999f) * gears;
            gear = Mathf.FloorToInt(along);
            float from = gear == 0 ? 0.08f : Mathf.Lerp(0.5f, 0.72f, gear / (gears - 1f)); // higher gears are closer together
            return speed > 1f ? Mathf.Min(speed, 1.12f) : Mathf.Lerp(from, 1f, along - gear);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            float speed = Mathf.Abs(car.ForwardSpeed) / car.Tuning.topSpeed;
            float wanted = RevsAt(speed, gears, out int gear);
            bool power = !car.Wrecked && (car.Throttle > 0.3f || car.Boosting);

            if (gear > Gear && power && speed > 0.05f)
            {
                shifting = shiftSeconds;
                Shifts++;
                oneShots.PlayOneShot(shift, 0.5f);
                if (load > 0.7f && Random.value < 0.6f) Pop(0.7f);
            }
            Gear = gear;
            shifting -= dt;
            Revs = Mathf.Lerp(Revs, Mathf.Max(wanted, car.Throttle * 0.22f), 1f - Mathf.Exp(-(shifting > 0f ? 26f : 14f) * dt));
            load = Mathf.MoveTowards(load, power && shifting <= 0f ? 1f : 0f, dt * (power ? 14f : 9f));

            Lift(power, dt);
            Engine(dt);

            float rush = Mathf.Clamp01(car.Speed / car.Tuning.topSpeed);
            wind.volume = windVolume * rush * rush * (car.Boosting ? 1.4f : 1f);
            wind.pitch = Mathf.Lerp(0.7f, 1.25f, car.Speed / car.Tuning.boostTopSpeed);
            boostLoop.volume = Mathf.MoveTowards(boostLoop.volume, car.Boosting ? boostVolume : 0f, dt * (car.Boosting ? 5f : 2.5f));
        }

        /// <summary>Coming off the throttle at high revs: the turbo sighs and the exhaust cracks a few times.</summary>
        void Lift(bool power, float dt)
        {
            sinceLift += dt;
            if (onIt && !power && !car.Wrecked && Revs > 0.5f && sinceLift > 0.6f)
            {
                sinceLift = 0f;
                popsLeft = Random.Range(2, 5);
                nextPop = Random.Range(0.08f, 0.2f);
                oneShots.PlayOneShot(blowOff, 0.55f * spool);
            }
            onIt = power;
            if (popsLeft <= 0) return;
            if (power || car.Wrecked) { popsLeft = 0; return; }
            if ((nextPop -= dt) > 0f) return;
            nextPop = Random.Range(0.05f, 0.24f);
            popsLeft--;
            Pop(Random.Range(0.5f, 1f));
        }

        void Pop(float loud)
        {
            if (pops.Length == 0) return;
            Pops++;
            oneShots.PlayOneShot(pops[Random.Range(0, pops.Length)], popVolume * loud);
        }

        void Engine(float dt)
        {
            float note = idleNote * Mathf.Pow(redlineNote / idleNote, Revs), slow = Mathf.Lerp(0.55f, 1f, Time.timeScale);
            float all = car.Wrecked ? 0f : engineVolume * AudioLevels.EngineRoom * Mathf.Lerp(0.5f, 1f, Mathf.Clamp01(Revs)) * (shifting > 0f ? 0.4f : 1f);
            for (int i = 0; i < notes.Length; i++)
            {
                // Full at its own note, gone by its neighbours', and the ends carry on outwards.
                float share = 1f;
                if (i > 0) share *= Mathf.Clamp01(Mathf.InverseLerp(Mathf.Log(notes[i - 1]), Mathf.Log(notes[i]), Mathf.Log(note)));
                if (i < notes.Length - 1) share *= Mathf.Clamp01(Mathf.InverseLerp(Mathf.Log(notes[i + 1]), Mathf.Log(notes[i]), Mathf.Log(note)));
                share = Mathf.Sqrt(share);
                Set(pulling[i], all * share * Mathf.Sqrt(load), note / notes[i] * slow);
                Set(coasting[i], all * share * Mathf.Sqrt(1f - load), note / notes[i] * slow);
            }
            spool = Mathf.MoveTowards(spool, load * Mathf.Clamp01(Revs * 1.2f - 0.2f), dt * (load > 0.5f ? 1.6f : 5f));
            Set(turbo, car.Wrecked ? 0f : turboVolume * spool * spool, Mathf.Lerp(0.6f, 1.25f, spool) * slow);
        }

        static void Set(AudioSource source, float volume, float pitch) { source.volume = volume; source.pitch = pitch; }
    }
}
