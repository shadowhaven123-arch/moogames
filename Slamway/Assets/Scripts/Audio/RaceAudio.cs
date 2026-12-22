using UnityEngine;

namespace Slamway
{
    /// <summary>Slams, wrecks and takedowns, quieter the further away they are. The big moments also push the music down.</summary>
    public class RaceAudio : MonoBehaviour
    {
        [SerializeField] RaceManager race;
        [SerializeField] SoundPool pool;
        [SerializeField] MusicPlayer music;
        [SerializeField] AudioClip[] slams = new AudioClip[0], crashes = new AudioClip[0];
        [Tooltip("You took a rival down, a rival hit you hard, and a rival took you down.")]
        [SerializeField] AudioClip takedown, hardHit, takenDown;
        [Range(0f, 1f)] [SerializeField] float volume = 0.85f, stingVolume = 1f;
        [SerializeField] float hearing = 90f;
        [Tooltip("A rival hitting you faster than this, in m/s, gets the hard hit sound.")]
        [SerializeField] float hardHitSpeed = 8f;

        float sinceTakedown = 10f;

        void OnEnable() { race.Slam += OnSlam; race.Wreck += OnWreck; }
        void OnDisable() { race.Slam -= OnSlam; race.Wreck -= OnWreck; }
        void Update() => sinceTakedown += Time.unscaledDeltaTime;

        void OnSlam(Racer hitter, Racer victim, float speed)
        {
            if (victim.IsPlayer && speed >= hardHitSpeed)
            {
                Vector3 right = victim.transform.right;
                float side = Mathf.Sign(Vector3.Dot(hitter.transform.position - victim.transform.position, right));
                pool.Play(hardHit, stingVolume * Mathf.Lerp(0.8f, 1f, Mathf.InverseLerp(hardHitSpeed, 20f, speed)), Random.Range(0.95f, 1.04f), side * 0.6f);
                music.Duck(0.5f, 0.5f);
                return;
            }
            Play(slams, victim, Mathf.InverseLerp(0f, 12f, speed) * 0.6f + 0.4f);
        }

        void OnWreck(Racer victim, Racer by, WreckCause cause)
        {
            if (victim.IsPlayer)
            {
                bool theirs = by && !by.IsPlayer;
                Play(crashes, victim, theirs ? 0.55f : 1f);
                if (theirs) pool.Play(takenDown, stingVolume);
                music.Duck(theirs ? 0.25f : 0.45f, theirs ? 1.7f : 0.9f);
                return;
            }
            bool mine = by && by.IsPlayer && race.State == RaceState.Racing;
            Play(crashes, victim, mine ? 0.7f : 1f);
            if (!mine || sinceTakedown < 0.7f) return;
            sinceTakedown = 0f;
            pool.Play(takedown, stingVolume);
            music.Duck(0.35f, 1.1f);
        }

        void Play(AudioClip[] clips, Racer where, float strength)
        {
            float distance = Vector3.Distance(where.transform.position, race.Player.transform.position);
            float near = Mathf.Clamp01(1f - distance / hearing);
            pool.PlayAny(clips, volume * strength * near, where.transform.position);
        }
    }
}
