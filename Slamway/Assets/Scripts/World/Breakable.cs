using UnityEngine;

namespace Slamway
{
    /// <summary>
    /// Something light by the road that a car can smash through. Until then it is only a picture and a trigger box, so
    /// cars never bump into it and it costs nothing. BreakableField does the breaking.
    /// </summary>
    public class Breakable : MonoBehaviour
    {
        const int Cars = 1 << 8 | 1 << 9 | 1 << 10;

        [SerializeField] BreakableField field;
        [Tooltip("Which of the field's kinds it is.")]
        [SerializeField] int kind;

        public int Kind => kind;

        void OnTriggerEnter(Collider other)
        {
            if ((Cars & (1 << other.gameObject.layer)) != 0 && other.attachedRigidbody) field.Break(this, other.attachedRigidbody);
        }
    }
}
