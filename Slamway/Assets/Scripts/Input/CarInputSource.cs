using UnityEngine;

namespace Slamway
{
    /// <summary>Anything that can drive a car: the player, a rival, or a test.</summary>
    public abstract class CarInputSource : MonoBehaviour
    {
        public abstract float Steer { get; }
        public abstract float Throttle { get; }
        public abstract float Brake { get; }
        /// <summary>True while the boost button is held.</summary>
        public virtual bool Boost => false;

        /// <summary>Which way the player wants to look: x is left and right, y is ahead and back.</summary>
        public virtual Vector2 Look => Vector2.zero;

        /// <summary>True once per brake press. Called from FixedUpdate, so presses must be latched.</summary>
        public abstract bool ConsumeBrakeTap();
    }
}
