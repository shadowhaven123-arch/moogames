using UnityEngine;

namespace Slamway
{
    /// <summary>The FINISH sign. Stays away until the player is on the last lap, then hangs there bobbing gently.</summary>
    public class FloatingSign : MonoBehaviour
    {
        [SerializeField] RaceManager race;
        [Tooltip("Optional. Only lit at night.")]
        [SerializeField] GameObject glow;
        [SerializeField] float height = .35f, seconds = 2.6f;
        [Tooltip("Metres into the last lap before it appears, so it never pops up over the player's head.")]
        [SerializeField] float after = 60f;

        Vector3 rest;

        public bool Shown { get; private set; } = true;

        void Awake() => rest = transform.localPosition;
        void Start() => Show(false);

        public void Show(bool on)
        {
            Shown = on;
            foreach (Transform part in transform) part.gameObject.SetActive(on && (part.gameObject != glow || TimeOfDay.IsNight));
        }

        void Update()
        {
            if (!Shown && race && race.State == RaceState.Racing && race.OnLastLap(after)) Show(true);
            transform.localPosition = rest + Vector3.up * (Mathf.Sin(Time.time * Mathf.PI * 2f / seconds) * height);
        }
    }
}
