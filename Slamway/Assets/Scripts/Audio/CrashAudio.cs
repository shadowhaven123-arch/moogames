using UnityEngine;

namespace Slamway
{
    /// <summary>Knocks, scrapes, glass and tumbling metal, plus tyre screech and music that sags in slow motion.</summary>
    public class CrashAudio : MonoBehaviour
    {
        [SerializeField] RaceManager race;
        [SerializeField] CrashSystem crashes;
        [SerializeField] SoundPool pool;
        [SerializeField] AudioSource screech, scrape, music;
        [SerializeField] AudioClip glass;
        [SerializeField] AudioClip[] hits = new AudioClip[0], crunches = new AudioClip[0];
        [Range(0f, 1f)] [SerializeField] float volume = 0.8f, screechVolume = 0.3f, scrapeVolume = 0.8f, crunchVolume = 0.75f;
        [Tooltip("Metres of grinding between crunches, at least and at most.")]
        [SerializeField] Vector2 crunchEvery = new Vector2(4f, 13f);
        [SerializeField] float slowMusicPitch = 0.72f, hearing = 80f;

        CarWreck[] wrecks;
        ImpactSparks bodywork;
        float sinceImpact, sinceKnock, sinceCrunch, toCrunch;

        void OnEnable()
        {
            race.Wreck += OnWreck;
            bodywork = race.Player.GetComponent<ImpactSparks>();
            bodywork.Struck += OnStruck;
            wrecks = new CarWreck[race.Racers.Count];
            for (int i = 0; i < wrecks.Length; i++)
            {
                wrecks[i] = race.Racers[i].GetComponent<CarWreck>();
                wrecks[i].Bumped += OnBump;
            }
        }

        void OnDisable()
        {
            race.Wreck -= OnWreck;
            if (bodywork) bodywork.Struck -= OnStruck;
            foreach (CarWreck wreck in wrecks) if (wreck) wreck.Bumped -= OnBump;
        }

        float Loudness(Vector3 where) => volume * Mathf.Clamp01(1f - Vector3.Distance(where, race.Player.transform.position) / hearing);

        void OnWreck(Racer victim, Racer by, WreckCause cause) => pool.Play(glass, Loudness(victim.transform.position), Random.Range(0.92f, 1.08f));

        // The player clips a wall or some traffic. Real slams between racers have their own sound.
        void OnStruck(float speed, Vector3 where, bool racer)
        {
            if (race.Player.IsWrecked || sinceKnock < 0.09f) return;
            sinceKnock = 0f;
            pool.PlayAny(hits, volume * Mathf.Lerp(0.2f, 1f, Mathf.InverseLerp(1f, 18f, speed)) * (racer ? 0.45f : 1f), where);
        }

        void OnBump(float speed, Vector3 where)
        {
            if (sinceImpact < 0.09f) return;
            sinceImpact = 0f;
            float hard = Mathf.InverseLerp(2f, 22f, speed);
            pool.PlayAny(hits, Loudness(where) * Mathf.Lerp(0.3f, 1f, hard), where, Mathf.Lerp(0.95f, 0.72f, hard)); // a whole car landing is deeper than a knock
        }

        /// <summary>A juddering loop for as long as metal is on something, with panels crumpling at random on top.</summary>
        void Grind(float rub, float dt)
        {
            float hard = Mathf.InverseLerp(4f, 45f, rub);
            scrape.volume = Mathf.MoveTowards(scrape.volume, rub > 0f ? scrapeVolume * Mathf.Lerp(0.35f, 1f, hard) : 0f, dt * (rub > 0f ? 12f : 3.5f));
            if (rub <= 0f) return;
            scrape.pitch = Mathf.Lerp(0.7f, 1.2f, rub / 80f) * Mathf.Lerp(0.6f, 1f, Time.timeScale);
            Transform view = race.Player.transform;
            scrape.panStereo = 0.45f * Mathf.Sign(Vector3.Dot(bodywork.ScrapePoint - view.position, view.right));
            toCrunch -= rub * Time.deltaTime;
            if (toCrunch > 0f || sinceCrunch < 0.07f) return;
            toCrunch = Random.Range(crunchEvery.x, crunchEvery.y);
            sinceCrunch = 0f;
            pool.PlayAny(crunches, crunchVolume * Mathf.Lerp(0.4f, 1f, hard) * Random.Range(0.45f, 1f), bodywork.ScrapePoint, Random.Range(0.85f, 1.12f));
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            sinceImpact += dt;
            sinceKnock += dt;
            sinceCrunch += dt;
            Grind(bodywork.Scraping, dt);
            CarController car = race.Player.Car;
            float slide = car.Suspension.Grounded && !car.Wrecked ? Mathf.InverseLerp(9f, 30f, Mathf.Abs(car.SlipAngle)) * Mathf.InverseLerp(10f, 40f, car.Speed) : 0f;
            screech.volume = Mathf.MoveTowards(screech.volume, slide * screechVolume, dt * 2.5f);
            screech.pitch = Mathf.Lerp(0.85f, 1.12f, car.Speed / car.Tuning.boostTopSpeed) * Mathf.Lerp(0.6f, 1f, Time.timeScale);
            music.pitch = Mathf.MoveTowards(music.pitch, crashes.Crashing ? slowMusicPitch : 1f, dt * 2.2f);
        }
    }
}
