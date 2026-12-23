using UnityEngine;
using UnityEngine.Audio;

namespace Slamway
{
    /// <summary>Drives the mixer: echo under cover, and the world going dull in a crash until it snaps back.</summary>
    public class SpaceAudio : MonoBehaviour
    {
        public const float Open = 22000f;

        [SerializeField] AudioMixer mixer;
        [SerializeField] CrashSystem crashes;
        [SerializeField] AudioLowPassFilter music;
        [Tooltip("The first hit is heard in full for this long, real seconds.")]
        [SerializeField] float clearHit = 0.2f;
        [Tooltip("Everything above this is gone in slow motion, Hz: during the impact, then while steering the wreck.")]
        [SerializeField] float dullImpact = 520f, dullSteering = 800f;
        [Tooltip("Echo level in the open and under cover, dB.")]
        [SerializeField] float openEcho = -60f, coveredEcho = -5f;

        TimeOfDay place;
        float timer;

        /// <summary>Highest pitch that gets through, Hz.</summary>
        public float Cutoff { get; private set; } = Open;
        public float Echo { get; private set; }

        void OnEnable()
        {
            place = FindAnyObjectByType<TimeOfDay>();
            crashes.Crashed += OnCrash;
            crashes.Returned += SnapBack;
            Echo = openEcho;
            SnapBack();
        }

        void OnDisable()
        {
            crashes.Crashed -= OnCrash;
            crashes.Returned -= SnapBack;
            Cutoff = Open;
            Echo = openEcho;
            Send();
        }

        void OnCrash(WreckCause cause) => timer = 0f;
        void SnapBack() { Cutoff = Open; Send(); }

        void LateUpdate()
        {
            float dt = SlowMotion.RealDelta;
            timer += dt;
            if (crashes.Crashing && timer > clearHit)
            {
                float wanted = crashes.CanSteer ? dullSteering : dullImpact;
                Cutoff = Mathf.Exp(Mathf.Lerp(Mathf.Log(Cutoff), Mathf.Log(wanted), 1f - Mathf.Exp(-9f * dt)));
            }
            // Loudness is heard in ratios, so most of the way in is already most of the echo.
            float cover = place ? place.Cover : 0f;
            Echo = Mathf.Lerp(openEcho, coveredEcho, Mathf.Sqrt(cover));
            Send();
        }

        void Send()
        {
            if (music)
            {
                music.enabled = Cutoff < Open * 0.7f;
                music.cutoffFrequency = Mathf.Min(Open, Cutoff * 1.4f);
            }
            if (!mixer) return;
            mixer.SetFloat("EffectsCutoff", Cutoff);
            mixer.SetFloat("Echo", Echo * 100f); // the reverb counts in hundredths of a dB
        }
    }
}
