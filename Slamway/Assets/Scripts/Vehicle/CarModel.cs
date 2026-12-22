using UnityEngine;

namespace Slamway
{
    /// <summary>Goes on the top of any car model prefab, so models can be swapped without code changes.</summary>
    public class CarModel : MonoBehaviour
    {
        [Tooltip("Leans in corners. Holds the body, doors, hood and bumpers, but not the wheels.")]
        public Transform leaningBody;
        [Tooltip("Front left, front right, rear left, rear right.")]
        public Transform[] wheels = new Transform[4];
    }
}
