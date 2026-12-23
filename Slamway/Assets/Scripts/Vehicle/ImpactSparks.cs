using System;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Slamway
{
    public enum Struck { Wall, Traffic, Racer }

    /// <summary>Sparks wherever the car hits or scrapes something that isn't the road.</summary>
    public class ImpactSparks : MonoBehaviour
    {
        [SerializeField] ParticleSystem sparks;
        [SerializeField] LayerMask ignore;
        [Tooltip("Sparks per m/s of speed into the surface.")]
        [SerializeField] float hitAmount = 7f;
        [SerializeField] int maxPerHit = 140;
        [Tooltip("Sparks per metre scraped.")]
        [SerializeField] float scrapeAmount = 8f;
        [SerializeField] float minScrapeSpeed = 6f;

        Rigidbody body;
        float owed;

        /// <summary>A wreck sliding on its roof should spark on the road too.</summary>
        public bool IncludeRoad { get; set; }
        public int Emitted { get; private set; }
        /// <summary>Speed into whatever was hit, where, and what it was.</summary>
        public event Action<float, Vector3, Struck> Hit;
        /// <summary>How fast the bodywork is rubbing on something right now, m/s.</summary>
        public float Scraping => Time.time - lastScrape < 0.1f ? scrapeSpeed : 0f;
        public Vector3 ScrapePoint { get; private set; }
        float lastScrape = -1f, scrapeSpeed;

        void Awake() => body = GetComponent<Rigidbody>();

        void OnCollisionEnter(Collision collision)
        {
            if (Skip(collision)) return;
            ContactPoint contact = collision.GetContact(0);
            float into = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal));
            Hit?.Invoke(into, contact.point, collision.gameObject.TryGetComponent(out Racer _) ? Struck.Racer : collision.gameObject.TryGetComponent(out TrafficVehicle _) ? Struck.Traffic : Struck.Wall);
            Throw(contact, Mathf.Min(maxPerHit, Mathf.RoundToInt(10f + into * hitAmount)), 1f);
        }

        void OnCollisionStay(Collision collision)
        {
            if (Skip(collision)) return;
            float speed = collision.relativeVelocity.magnitude;
            // Two cars side by side barely move against each other, but it still grinds.
            float rub = collision.gameObject.TryGetComponent(out CarController _) ? Mathf.Max(speed, body.linearVelocity.magnitude * 0.35f) : speed;
            if (rub >= minScrapeSpeed) { lastScrape = Time.time; scrapeSpeed = rub; ScrapePoint = collision.GetContact(0).point; }
            if (speed < minScrapeSpeed) return;
            owed += speed * scrapeAmount * Time.fixedDeltaTime;
            int count = Mathf.FloorToInt(owed);
            owed -= count;
            if (count > 0) Throw(collision.GetContact(Random.Range(0, collision.contactCount)), count, 0.6f);
        }

        bool Skip(Collision collision) =>
            collision.contactCount == 0 || !IncludeRoad && (ignore & (1 << collision.gameObject.layer)) != 0;

        void Throw(ContactPoint contact, int count, float strength)
        {
            Vector3 away = contact.normal;
            var shot = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                // Slower than the car, so they stream back past the camera.
                Vector3 kick = away * Random.Range(0.5f, 5f) + Vector3.up * Random.Range(1f, 7f) + Random.insideUnitSphere * 4f;
                shot.position = contact.point + Vector3.up * Random.Range(-0.3f, 0.3f) + away * 0.08f;
                shot.velocity = body.linearVelocity * Random.Range(0.8f, 1.02f) + kick * strength;
                sparks.Emit(shot, 1);
            }
            Emitted += count;
        }
    }
}
