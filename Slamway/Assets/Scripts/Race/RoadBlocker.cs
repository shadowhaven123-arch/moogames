using UnityEngine;

namespace Slamway
{
    /// <summary>A length of hydraulic road block. It lies under the road until told to rise, and waits for anyone on top of it to pass.</summary>
    public class RoadBlocker : MonoBehaviour
    {
        const int Traffic = 1 << 8 | 1 << 9 | 1 << 10;
        const float Seconds = .45f, Depth = 1.25f;

        [SerializeField] Transform plates;
        [SerializeField] BoxCollider[] walls = new BoxCollider[0];

        bool wanted;
        float up;

        public bool Up { get; private set; }

        void Awake()
        {
            foreach (BoxCollider wall in walls) wall.enabled = false;
            plates.gameObject.SetActive(false);
        }

        public void Raise() => wanted = true;

        /// <summary>True when no car or traffic is touching a box, with a little room to spare.</summary>
        public static bool Clear(BoxCollider wall)
        {
            Transform t = wall.transform;
            return !Physics.CheckBox(t.TransformPoint(wall.center), wall.size * .5f + new Vector3(.4f, 0f, .7f), t.rotation, Traffic, QueryTriggerInteraction.Ignore);
        }

        void FixedUpdate()
        {
            if (!wanted || Up) return;
            foreach (BoxCollider wall in walls) if (!Clear(wall)) return;
            Up = true;
            foreach (BoxCollider wall in walls) wall.enabled = true;
            plates.gameObject.SetActive(true);
            plates.localPosition = Vector3.down * Depth;
        }

        void Update()
        {
            if (!Up || up >= 1f) return;
            up = Mathf.Min(1f, up + Time.deltaTime / Seconds);
            float left = 1f - up;
            plates.localPosition = Vector3.down * (Depth * left * left);
        }
    }
}
