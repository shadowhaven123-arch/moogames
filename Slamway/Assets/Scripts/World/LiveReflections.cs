using UnityEngine;
using UnityEngine.Rendering;

namespace Slamway
{
    /// <summary>Keeps a reflection of the surroundings just above the player, so passing buildings slide over the paint.</summary>
    [RequireComponent(typeof(ReflectionProbe))]
    public class LiveReflections : MonoBehaviour
    {
        [SerializeField] Transform target;
        [Tooltip("Rest between two pictures of the surroundings, in seconds.")]
        [SerializeField] float rest = .1f;
        [SerializeField] Vector3 offset = new Vector3(0f, 1.6f, 0f);

        /// <summary>TransparentFX: seen by cameras, left out of reflections.</summary>
        public const int HiddenLayer = 1;

        ReflectionProbe probe;
        int ticket = -1;
        float next;

        void Awake()
        {
            probe = GetComponent<ReflectionProbe>();
            QualitySettings.realtimeReflectionProbes = true;
            // The player's own bodywork, lights and smoke sit right beside the probe and would fill it.
            Hide(target.root);
        }

        /// <summary>Other cars come close enough to fill it too, and their lit paint would then tint the whole street.</summary>
        void Start()
        {
            foreach (Racer racer in FindObjectsByType<Racer>()) Hide(racer.transform);
            foreach (TrafficVehicle vehicle in FindObjectsByType<TrafficVehicle>(FindObjectsInactive.Include)) Hide(vehicle.transform);
        }

        static void Hide(Transform car)
        {
            foreach (Renderer part in car.GetComponentsInChildren<Renderer>(true))
                if (!part.GetComponent<Collider>()) part.gameObject.layer = HiddenLayer;
        }

        void OnEnable() => ticket = -1;

        void LateUpdate()
        {
            if (ticket >= 0)
            {
                if (!probe.IsFinishedRendering(ticket)) return;
                ticket = -1;
                next = Time.unscaledTime + rest;
            }
            if (Time.unscaledTime < next) return;
            transform.position = target.position + offset;
            ticket = probe.RenderProbe();
        }
    }
}
