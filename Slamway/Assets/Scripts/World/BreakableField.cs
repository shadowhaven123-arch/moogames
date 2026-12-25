using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Slamway
{
    public enum BreakSound { Plastic, Wood, Metal, Soft }

    /// <summary>
    /// Breaks things and puts them back. The flying bits come from a fixed pool of bodies on the Debris layer, which only
    /// touches the road and walls. Once everything stands again this switches itself off.
    /// </summary>
    public class BreakableField : MonoBehaviour
    {
        [Serializable]
        public class Kind
        {
            public string name;
            [Tooltip("What it breaks into. One mesh means it goes flying whole.")]
            public Mesh[] pieces = new Mesh[0];
            [Tooltip("How far it flies. 1 is a traffic cone, less is heavier.")]
            public float toss = 1f;
            public BreakSound sound;
        }

        [SerializeField] RaceManager race;
        [SerializeField] SoundPool pool;
        [SerializeField] Kind[] kinds = new Kind[0];
        [SerializeField] Material body, beacon;
        [SerializeField] PhysicsMaterial rough;
        [SerializeField] AudioClip[] thumps = new AudioClip[0], cracks = new AudioClip[0], crumples = new AudioClip[0], debris = new AudioClip[0];
        [Tooltip("Most bits flying at once. The oldest vanish first.")]
        [SerializeField] int mostBits = 48;
        [Tooltip("Things come back once no car is within this many metres, and not before some seconds have passed.")]
        [SerializeField] float clear = 150f, rest = 8f;
        [Tooltip("Kept well below a real crash.")]
        [SerializeField, Range(0f, 1f)] float loudest = 0.42f;
        [SerializeField] float slowest = 1.5f;

        const float InView = 450f;

        class Bit { public Rigidbody body; public BoxCollider hull; public MeshFilter shape; public MeshRenderer look; public Breakable of; }
        struct Down { public Breakable thing; public float at; }

        readonly List<Down> broken = new List<Down>();
        Bit[] bits;
        Material[] plain, lit;
        Transform eye;
        int nextBit, nextCheck;
        float lastSound = -1f;

        public int Broken => broken.Count;
        public int Flying { get { int n = 0; foreach (Bit b in bits) if (b.of) n++; return n; } }
        public IReadOnlyList<Kind> Kinds => kinds;
        public event Action<Breakable> Broke;

        void Awake()
        {
            plain = new[] { body };
            lit = new[] { body, beacon };
            bits = new Bit[mostBits];
            for (int i = 0; i < mostBits; i++)
            {
                var go = new GameObject("Bit") { layer = 11 };
                go.SetActive(false);
                go.transform.SetParent(transform, false);
                var bit = bits[i] = new Bit { shape = go.AddComponent<MeshFilter>(), look = go.AddComponent<MeshRenderer>(), hull = go.AddComponent<BoxCollider>() };
                bit.hull.sharedMaterial = rough;
                bit.body = go.AddComponent<Rigidbody>();
                bit.body.mass = 8f;
                bit.body.linearDamping = 0.15f;
                bit.body.angularDamping = 0.4f;
                bit.body.maxAngularVelocity = 25f;
                bit.body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            }
            enabled = false;
        }

        public void Break(Breakable thing, Rigidbody by)
        {
            Vector3 speed = by.linearVelocity;
            if (!thing.gameObject.activeSelf || speed.magnitude < slowest) return;
            Kind kind = kinds[thing.Kind];
            thing.gameObject.SetActive(false);
            broken.Add(new Down { thing = thing, at = Time.time });
            enabled = true;

            Transform from = thing.transform;
            Vector3 flat = Vector3.ProjectOnPlane(speed, Vector3.up), right = Vector3.Cross(Vector3.up, flat).normalized;
            float power = Mathf.Clamp(speed.magnitude / 40f, 0.2f, 1.4f) * kind.toss;
            foreach (Mesh piece in kind.pieces)
            {
                Bit bit = bits[nextBit];
                nextBit = (nextBit + 1) % bits.Length;
                bit.of = thing;
                bit.shape.sharedMesh = piece;
                bit.look.sharedMaterials = piece.subMeshCount > 1 ? lit : plain;
                bit.hull.center = piece.bounds.center;
                bit.hull.size = Vector3.Max(piece.bounds.size * 0.88f, Vector3.one * 0.07f);
                GameObject go = bit.body.gameObject;
                go.SetActive(false);
                go.transform.SetPositionAndRotation(from.position, from.rotation);
                go.SetActive(true);
                bit.body.ResetCenterOfMass();
                bit.body.ResetInertiaTensor();
                // Out to the side the car missed by, so nothing hangs in front of the camera.
                Vector3 middle = from.TransformPoint(piece.bounds.center);
                float side = Vector3.Dot(middle - by.worldCenterOfMass, right);
                side = Mathf.Abs(side) < 0.15f ? Random.value < 0.5f ? -1f : 1f : Mathf.Sign(side);
                bit.body.linearVelocity = flat * Random.Range(0.75f, 1.12f) + right * (side * Random.Range(2.5f, 7f) * power) + Vector3.up * (Random.Range(2.5f, 6f) * power);
                bit.body.angularVelocity = Random.insideUnitSphere * (14f * Mathf.Min(1f, power));
            }
            Sound(kind.sound, speed.magnitude, from.position);
            Broke?.Invoke(thing);
        }

        void Sound(BreakSound sound, float speed, Vector3 where)
        {
            // A row of cones is a rattle, not a wall of noise.
            if (!pool || Time.time - lastSound < 0.07f) return;
            if (!eye) eye = Camera.main ? Camera.main.transform : transform;
            float far = Mathf.InverseLerp(75f, 12f, Vector3.Distance(eye.position, where));
            float loud = loudest * Mathf.Lerp(0.4f, 1f, Mathf.InverseLerp(3f, 55f, speed)) * far;
            if (loud < 0.03f) return;
            lastSound = Time.time;
            switch (sound)
            {
                case BreakSound.Plastic: pool.PlayAny(thumps, loud * 0.8f, where, 1.7f); break;
                case BreakSound.Wood: pool.PlayAny(cracks, loud, where, 1.25f); pool.PlayAny(debris, loud * 0.5f, where, 1.3f, 0.12f); break;
                case BreakSound.Metal: pool.PlayAny(crumples, loud, where, 1.35f); break;
                default: pool.PlayAny(thumps, loud * 0.7f, where, 1.2f); break;
            }
        }

        void Update()
        {
            if (broken.Count == 0) { enabled = false; return; }
            nextCheck = (nextCheck + 1) % broken.Count;
            Down down = broken[nextCheck];
            if (Time.time - down.at < rest || Anyone(down.thing.transform.position)) return;
            PutBack(down.thing);
            broken.RemoveAt(nextCheck);
        }

        bool Anyone(Vector3 near)
        {
            float sqr = clear * clear;
            if (race) foreach (Racer racer in race.Racers) if (racer && racer.isActiveAndEnabled && (racer.transform.position - near).sqrMagnitude < sqr) return true;
            if (!eye) eye = Camera.main ? Camera.main.transform : null;
            if (!eye) return false;
            Vector3 to = near - eye.position;
            // Further off counts too when it is in front, or it would pop up in plain sight.
            return to.sqrMagnitude < (Vector3.Dot(to, eye.forward) > 0f ? InView * InView : sqr);
        }

        void PutBack(Breakable thing)
        {
            foreach (Bit bit in bits) if (bit.of == thing) { bit.of = null; bit.body.gameObject.SetActive(false); }
            thing.gameObject.SetActive(true);
        }
    }
}
