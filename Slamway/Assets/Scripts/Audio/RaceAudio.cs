using UnityEngine;

namespace Slamway
{
    /// <summary>Slams, wrecks and takedowns, quieter the further away they are. The big moments also push the music down.</summary>
    public class RaceAudio : MonoBehaviour
    {
        [SerializeField] RaceManager race;
        [SerializeField] SoundPool pool;
        [SerializeField] MusicPlayer music;
        [SerializeField] ImpactSounds impacts;
        [Tooltip("You took a rival down, a rival hit you hard, and a rival took you down.")]
        [SerializeField] AudioClip takedown, hardHit, takenDown;
        [Range(0f, 1f)] [SerializeField] float volume = 0.86f, stingVolume = 1f;
        [SerializeField] float hearing = 90f;
        [Tooltip("A rival hitting you faster than this, in m/s, gets the hard hit sound.")]
        [SerializeField] float hardHitSpeed = 8f;

        float sinceTakedown = 10f;

        void OnEnable() { race.Slam += OnSlam; race.Wreck += OnWreck; }
        void OnDisable() { race.Slam -= OnSlam; race.Wreck -= OnWreck; }
        void Update() => sinceTakedown += Time.unscaledDeltaTime;

        void OnSlam(Racer hitter, Racer victim, float speed)
        {
            if (hitter.IsPlayer || victim.IsPlayer) AudioLevels.MakeRoom(0.18f);
            if (victim.IsPlayer && speed >= hardHitSpeed)
            {
                Vector3 right = victim.transform.right;
                float side = Mathf.Sign(Vector3.Dot(hitter.transform.position - victim.transform.position, right));
                pool.Play(hardHit, stingVolume * Mathf.Lerp(0.8f, 1f, Mathf.InverseLerp(hardHitSpeed, 20f, speed)), Random.Range(0.95f, 1.04f), side * 0.6f);
                music.Duck(0.5f, 0.5f);
                return;
            }
            if (hitter.IsPlayer) music.Duck(0.65f, 0.2f);
            impacts.Play(ImpactKind.Slam, speed, victim.transform.position, (hitter.IsPlayer || victim.IsPlayer ? 1f : volume) * Near(victim));
        }

        void OnWreck(Racer victim, Racer by, WreckCause cause)
        {
            if (victim.IsPlayer)
            {
                bool theirs = by && !by.IsPlayer;
                impacts.Play(ImpactKind.Wreck, victim.Car.Speed, victim.transform.position, volume * (theirs ? 0.6f : 1f));
                if (theirs) pool.PlayClean(takenDown, stingVolume);
                music.Duck(theirs ? 0.25f : 0.45f, theirs ? 1.7f : 0.9f);
                return;
            }
            bool mine = by && by.IsPlayer && race.State == RaceState.Racing;
            impacts.Play(ImpactKind.Wreck, victim.Car.Speed, victim.transform.position, volume * Near(victim), mine);
            if (!mine || sinceTakedown < 0.7f) return;
            sinceTakedown = 0f;
            pool.PlayClean(takedown, stingVolume);
            music.Duck(0.35f, 1.1f);
            AudioLevels.MakeRoom(1.4f);
        }

        float Near(Racer who) => Mathf.Clamp01(1f - Vector3.Distance(who.transform.position, race.Player.transform.position) / hearing);
    }
}
