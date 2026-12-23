using UnityEngine;

namespace Slamway
{
    public enum ImpactKind { Slam, Wall, Traffic, Landing, Wreck }

    /// <summary>
    /// Builds each hit out of recorded layers: a crack, a thump, folding metal, glass and falling debris. Speed decides
    /// how loud each layer is and whether it is there at all, so a tap is a tap and a wreck is huge.
    /// </summary>
    [RequireComponent(typeof(SoundPool))]
    public class ImpactSounds : MonoBehaviour
    {
        [SerializeField] AudioClip[] cracks = new AudioClip[0], thumps = new AudioClip[0], crumples = new AudioClip[0], glass = new AudioClip[0], debris = new AudioClip[0], wrecks = new AudioClip[0], bashes = new AudioClip[0];
        [Tooltip("Under the takedown sound: how much is left of the low end, and of everything else.")]
        [SerializeField] Vector2 underTakedown = new Vector2(0.32f, 0.22f);
        [Tooltip("Under the takedown sound the debris waits until it is nearly over, seconds.")]
        [SerializeField] float lateDebris = 1.35f;

        SoundPool pool;

        public AudioClip[] Crumples => crumples;

        void Awake() => pool = GetComponent<SoundPool>();

        /// <param name="speed">Speed into whatever was hit, m/s.</param>
        /// <param name="loud">Overall level, for distance.</param>
        /// <param name="making">True when the takedown sound plays on top.</param>
        public void Play(ImpactKind kind, float speed, Vector3 where, float loud, bool making = false)
        {
            float mid = loud * (making ? underTakedown.y : 1f);
            if (making) loud *= underTakedown.x;
            float h;
            switch (kind)
            {
                case ImpactKind.Slam: // car against car: panels punched in. Most are slow sideways hits, so even those must land
                    h = Hard(speed, 1f, 20f);
                    pool.PlayAny(bashes, mid * Mathf.Lerp(0.5f, 1f, h), where, Mathf.Lerp(1.12f, 0.92f, h));
                    pool.PlayAny(thumps, loud * Mathf.Lerp(0.4f, 1f, h), where, 1.1f);
                    pool.PlayAny(crumples, mid * Mathf.Lerp(0.2f, 0.9f, h), where, 1.05f, 0.03f);
                    if (h > 0.3f) pool.PlayAny(cracks, mid * 0.6f * h, where, 0.85f);
                    break;
                case ImpactKind.Wall: // concrete: hard, heavy and over quickly
                    h = Hard(speed, 2f, 24f);
                    pool.PlayAny(cracks, mid * Mathf.Lerp(0.3f, 1f, h), where);
                    pool.PlayAny(thumps, loud * Mathf.Lerp(0.25f, 1f, h), where, 0.9f);
                    if (h > 0.3f) pool.PlayAny(crumples, mid * 0.55f * h, where, 0.85f, 0.03f);
                    if (h > 0.65f) pool.PlayAny(debris, mid * 0.45f * h, where, 1.1f, 0.2f);
                    break;
                case ImpactKind.Traffic: // another car: panels and windows
                    h = Hard(speed, 2f, 30f);
                    pool.PlayAny(crumples, mid * Mathf.Lerp(0.34f, 1f, h), where);
                    pool.PlayAny(cracks, mid * Mathf.Lerp(0.16f, 0.8f, h), where, 0.9f);
                    pool.PlayAny(thumps, loud * Mathf.Lerp(0.18f, 0.95f, h), where);
                    if (h > 0.3f) pool.PlayAny(glass, mid * 0.75f * h, where, 1f, 0.04f);
                    if (h > 0.65f) pool.PlayAny(debris, mid * 0.5f * h, where, 1f, 0.3f);
                    break;
                case ImpactKind.Landing: // a tumbling wreck coming down again
                    h = Hard(speed, 2f, 22f);
                    pool.PlayAny(thumps, loud * Mathf.Lerp(0.2f, 1f, h), where, 0.85f);
                    pool.PlayAny(crumples, mid * Mathf.Lerp(0.15f, 0.85f, h), where, 0.8f, 0.01f);
                    if (h > 0.5f) pool.PlayAny(debris, mid * 0.45f * h, where, 1f, 0.15f);
                    break;
                default: // everything at once, then bits falling for seconds
                    pool.PlayAny(cracks, mid, where, 0.85f);
                    pool.PlayAny(thumps, loud, where, 0.78f);
                    pool.PlayAny(wrecks, mid, where, 0.95f, 0.01f);
                    pool.PlayAny(crumples, mid * 0.8f, where, 0.8f, 0.07f);
                    pool.PlayAny(glass, mid * 0.7f, where, 0.95f, 0.05f);
                    pool.PlayAny(debris, mid * 0.85f, where, 0.95f, making ? lateDebris : 0.5f);
                    break;
            }
        }

        static float Hard(float speed, float soft, float full) => Mathf.InverseLerp(soft, full, speed);
    }
}
