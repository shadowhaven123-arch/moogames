using UnityEngine;

namespace Slamway
{
    /// <summary>Knocks, scrapes and tumbling metal, plus tyre screech and music that sags in slow motion.</summary>
    public class CrashAudio : MonoBehaviour
    {
        [SerializeField] RaceManager race;
        [SerializeField] CrashSystem crashes;
        [SerializeField] SoundPool pool;
        [SerializeField] ImpactSounds impacts;
        [SerializeField] AudioSource screech, scrape, music;
        [Range(0f, 1f)] [SerializeField] float volume = 0.85f, screechVolume = 0.42f, scrapeVolume = 1f, crunchVolume = 1f;
        [Tooltip("Metres of grinding between crunches, at least and at most.")]
        [SerializeField] Vector2 crunchEvery = new Vector2(4f, 13f);
        [SerializeField] float slowMusicPitch = 0.72f, hearing = 80f;

        CarWreck[] wrecks;
        ImpactSparks bodywork;
        float sinceImpact, sinceKnock, sinceCrunch, toCrunch;

        void OnEnable()
        {
            bodywork = race.Player.GetComponent<ImpactSparks>();
            bodywork.Hit += OnStruck;
            wrecks = new CarWreck[race.Racers.Count];
            for (int i = 0; i < wrecks.Length; i++)
            {
                wrecks[i] = race.Racers[i].GetComponent<CarWreck>();
                wrecks[i].Bumped += OnBump;
            }
        }

        void OnDisable()
        {
            if (bodywork) bodywork.Hit -= OnStruck;
            foreach (CarWreck wreck in wrecks) if (wreck) wreck.Bumped -= OnBump;
        }

        float Loudness(Vector3 where) => volume * Mathf.Clamp01(1f - Vector3.Distance(where, race.Player.transform.position) / hearing);

        // The player clips a wall or some traffic. Real slams between racers have their own sound.
        void OnStruck(float speed, Vector3 where, Struck what)
        {
            if (race.Player.IsWrecked || sinceKnock < 0.09f) return;
            sinceKnock = 0f;
            ImpactKind kind = what == Struck.Racer ? ImpactKind.Slam : what == Struck.Traffic ? ImpactKind.Traffic : ImpactKind.Wall;
            impacts.Play(kind, speed, where, volume * (what == Struck.Racer ? 0.45f : 1f));
        }

        void OnBump(float speed, Vector3 where)
        {
            if (sinceImpact < 0.09f) return;
            sinceImpact = 0f;
            impacts.Play(ImpactKind.Landing, speed, where, Loudness(where));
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
            pool.PlayAny(impacts.Crumples, crunchVolume * Mathf.Lerp(0.4f, 1f, hard) * Random.Range(0.45f, 1f), bodywork.ScrapePoint, Random.Range(0.85f, 1.12f));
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
