using System;
using UnityEngine;

namespace Slamway
{
    /// <summary>
    /// Swaps the car for its crumpled twin and throws parts off it. Every part and its physics shell is made
    /// once and reused, so crashing never creates or destroys anything.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public class CarWreck : MonoBehaviour
    {
        [SerializeField] CrashTuning tuning;
        [SerializeField] GameObject cleanModel, wreckedModel;
        [Tooltip("Pieces of the wrecked model that can come off, in no special order.")]
        [SerializeField] Transform[] parts = new Transform[0];
        [Tooltip("One physics body per part, in the same order.")]
        [SerializeField] Rigidbody[] shells = new Rigidbody[0];
        [SerializeField] ParticleSystem glass;

        Transform[] homes;
        Vector3[] places;
        bool[] off;
        Rigidbody body;
        float sinceBump;

        public GameObject CleanModel => cleanModel;
        public bool Broken { get; private set; }
        public int PartsOff { get; private set; }
        /// <summary>A wreck hit something again after the first impact. Speed and place.</summary>
        public event Action<float, Vector3> Bumped;

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            homes = new Transform[parts.Length];
            places = new Vector3[parts.Length];
            off = new bool[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                homes[i] = parts[i].parent;
                places[i] = parts[i].localPosition;
                shells[i].transform.SetParent(null, true);
            }
        }

        void OnDestroy()
        {
            foreach (Rigidbody shell in shells) if (shell) Destroy(shell.gameObject);
        }

        public void Break(Vector3 hitPoint)
        {
            if (Broken) return;
            Broken = true;
            sinceBump = 0f;
            cleanModel.SetActive(false);
            wreckedModel.SetActive(true);
            ThrowGlass(hitPoint, tuning.glassShards);
            for (int i = 0; i < tuning.firstHitParts; i++) ThrowPart(NearestPart(hitPoint));
        }

        public void Restore()
        {
            for (int i = 0; i < parts.Length; i++)
            {
                if (!off[i]) continue;
                off[i] = false;
                parts[i].SetParent(homes[i], false);
                parts[i].localPosition = places[i];
                parts[i].localRotation = Quaternion.identity;
                shells[i].gameObject.SetActive(false);
            }
            PartsOff = 0;
            Broken = false;
            wreckedModel.SetActive(false);
            cleanModel.SetActive(true);
        }

        int NearestPart(Vector3 point)
        {
            int best = -1;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < parts.Length; i++)
            {
                if (off[i]) continue;
                float distance = (parts[i].position - point).sqrMagnitude * UnityEngine.Random.Range(0.6f, 1.5f);
                if (distance < bestDistance) { bestDistance = distance; best = i; }
            }
            return best;
        }

        void ThrowPart(int i)
        {
            if (i < 0) return;
            off[i] = true;
            PartsOff++;
            Rigidbody shell = shells[i];
            shell.transform.SetPositionAndRotation(parts[i].position, parts[i].rotation);
            shell.gameObject.SetActive(true);
            parts[i].SetParent(shell.transform, true);
            Vector3 out01 = (parts[i].position - body.worldCenterOfMass).normalized;
            shell.linearVelocity = body.GetPointVelocity(parts[i].position)
                + (out01 + Vector3.up * UnityEngine.Random.Range(0.4f, 1.2f)) * (tuning.partSpeed * UnityEngine.Random.Range(0.6f, 1.3f));
            shell.angularVelocity = UnityEngine.Random.insideUnitSphere * 11f;
        }

        void ThrowGlass(Vector3 point, int count)
        {
            var shard = new ParticleSystem.EmitParams();
            Vector3 cabin = transform.TransformPoint(new Vector3(0f, 1.05f, 0f));
            for (int i = 0; i < count; i++)
            {
                shard.position = Vector3.Lerp(cabin, point, UnityEngine.Random.Range(0f, 0.35f)) + UnityEngine.Random.insideUnitSphere * 0.7f;
                shard.velocity = body.linearVelocity * UnityEngine.Random.Range(0.75f, 1.05f) + UnityEngine.Random.insideUnitSphere * 7f + Vector3.up * 3f;
                glass.Emit(shard, 1);
            }
        }

        void FixedUpdate() { if (Broken) sinceBump += Time.fixedDeltaTime; }

        void OnCollisionEnter(Collision collision)
        {
            if (!Broken || sinceBump < 0.08f || collision.contactCount == 0) return;
            ContactPoint contact = collision.GetContact(0);
            float into = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal));
            if (into < tuning.nextPartSpeed) return;
            sinceBump = 0f;
            ThrowPart(NearestPart(contact.point));
            ThrowGlass(contact.point, tuning.glassShards / 5);
            Bumped?.Invoke(into, contact.point);
        }
    }
}
