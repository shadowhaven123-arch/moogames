using UnityEngine;

namespace Slamway
{
    /// <summary>Headlights and tail glow, only switched on at night.</summary>
    public class NightLights : MonoBehaviour
    {
        [SerializeField] GameObject[] parts = new GameObject[0];
        [Tooltip("Optional. Lights go out while this car is wrecked.")]
        [SerializeField] CarController car;

        [Tooltip("Beams dim when something is closer ahead than this, metres, so its paint isn't burnt out.")]
        [SerializeField] float dimWithin = 13f;
        [Tooltip("The dimmest they go.")]
        [SerializeField, Range(0f, 1f)] float dimmest = 0.02f;

        const int CarMask = 1 << 8 | 1 << 9 | 1 << 10;
        static readonly RaycastHit[] hits = new RaycastHit[8];
        Light[] beams = new Light[0];
        float[] full = new float[0];
        float level = 1f, wanted = 1f, look;
        bool on = true;

        void Awake()
        {
            if (!car) return;
            var found = new System.Collections.Generic.List<Light>();
            foreach (GameObject part in parts) if (part.TryGetComponent(out Light beam)) found.Add(beam);
            beams = found.ToArray();
            full = System.Array.ConvertAll(beams, b => b.intensity);
        }

        void OnEnable() => Switch(TimeOfDay.IsNight);
        void Update()
        {
            if (!car) return;
            Switch(TimeOfDay.IsNight && !car.Wrecked);
            if (!on) return;
            if ((look -= Time.deltaTime) <= 0f) { look = 0.04f; wanted = Level(); }
            // Down quickly, back up gently.
            level = Mathf.MoveTowards(level, wanted, (wanted < level ? 12f : 2.5f) * Time.deltaTime);
            for (int i = 0; i < beams.Length; i++) beams[i].intensity = full[i] * level;
        }

        /// <summary>Light on a surface grows with the square of closeness, so the beam shrinks by the same.</summary>
        float Level()
        {
            Transform from = car.transform;
            int n = Physics.SphereCastNonAlloc(from.position + from.up * 0.7f, 0.8f, from.forward, hits, dimWithin + 2f, CarMask, QueryTriggerInteraction.Ignore);
            float near = dimWithin;
            for (int i = 0; i < n; i++) if (hits[i].transform.root != from.root) near = Mathf.Min(near, hits[i].distance - 1.4f);
            float share = Mathf.Max(0f, near) / dimWithin;
            return Mathf.Max(dimmest, share * share);
        }

        void Switch(bool now)
        {
            if (now == on && parts.Length > 0 && parts[0].activeSelf == now) return;
            on = now;
            foreach (GameObject part in parts) part.SetActive(now);
        }
    }
}
