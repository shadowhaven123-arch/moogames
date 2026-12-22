using UnityEngine;

namespace Slamway
{
    /// <summary>One bend's worth of glowing arrows, hanging in the air and bobbing gently together.</summary>
    public class FloatingArrows : MonoBehaviour
    {
        [SerializeField] float height = 0.16f, seconds = 2.2f;

        Vector3 rest;

        void Awake() => rest = transform.localPosition;
        void Update() => transform.localPosition = rest + Vector3.up * (Mathf.Sin(Time.time * Mathf.PI * 2f / seconds) * height);
    }
}
