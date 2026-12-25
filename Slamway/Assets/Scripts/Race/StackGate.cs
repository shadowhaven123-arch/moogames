using UnityEngine;

namespace Slamway
{
    /// <summary>A run of hoarding across one mouth of the detour. The shock of the fall knocks it flat.</summary>
    public class StackGate : MonoBehaviour
    {
        const float Seconds = .4f, SinkSeconds = .7f, Sink = 1.1f;

        [Tooltip("Each hinges about its own foot and falls away from the main road.")]
        [SerializeField] Transform[] panels = new Transform[0];
        [SerializeField] Collider[] walls = new Collider[0];
        [Tooltip("What is left at the sides, shown afterwards.")]
        [SerializeField] GameObject wreckage;
        [SerializeField] ParticleSystem dust;

        Vector3[] feet;
        Quaternion[] turns;
        float age = -1f;

        public bool Open { get; private set; }

        void Awake()
        {
            wreckage.SetActive(false);
            feet = System.Array.ConvertAll(panels, p => p.localPosition);
            turns = System.Array.ConvertAll(panels, p => p.localRotation);
        }

        public void Smash()
        {
            if (Open) return;
            Open = true;
            age = 0f;
            foreach (Collider wall in walls) wall.enabled = false;
            wreckage.SetActive(true);
            dust.Play(true);
        }

        void Update()
        {
            if (age < 0f) return;
            age += Time.deltaTime;
            float fall = Mathf.Clamp01(age / Seconds), sink = Mathf.Clamp01((age - Seconds) / SinkSeconds);
            for (int i = 0; i < panels.Length; i++)
            {
                panels[i].localRotation = turns[i] * Quaternion.Euler(-92f * fall * fall, 0f, 0f);
                panels[i].localPosition = feet[i] + Vector3.down * (Sink * sink);
                if (sink >= 1f) panels[i].gameObject.SetActive(false);
            }
            if (sink >= 1f) age = -1f;
        }
    }
}
