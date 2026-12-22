using System;
using UnityEngine;

namespace Slamway
{
    /// <summary>Turns wall hits into scrapes by swinging the nose along the wall.</summary>
    [RequireComponent(typeof(CarController))]
    public class WallGlance : MonoBehaviour
    {
        [SerializeField] LayerMask wallMask;
        CarController car;

        /// <summary>Speed into the wall in m/s, and where.</summary>
        public event Action<float, Vector3> WallHit;

        void Awake() => car = GetComponent<CarController>();

        void OnCollisionEnter(Collision collision)
        {
            if (!IsWall(collision)) return;
            ContactPoint contact = collision.GetContact(0);
            WallHit?.Invoke(Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal)), contact.point);
            Align(contact.normal);
        }

        void OnCollisionStay(Collision collision)
        {
            if (IsWall(collision)) Align(collision.GetContact(0).normal);
        }

        bool IsWall(Collision collision) =>
            (wallMask & (1 << collision.gameObject.layer)) != 0 && collision.contactCount > 0;

        void Align(Vector3 normal)
        {
            normal.y = 0f;
            if (normal.sqrMagnitude < 0.25f) return;
            normal.Normalize();
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            float into = -Vector3.Dot(forward, normal);
            if (into <= 0f || into > 0.95f) return; // pointing away, or square on
            Vector3 along = Vector3.ProjectOnPlane(forward, normal).normalized;
            // Aim a few degrees off the wall so the car peels away.
            along = (along + normal * 0.06f).normalized;
            float angle = Vector3.SignedAngle(forward, along, Vector3.up) * Mathf.Deg2Rad;
            car.AddWallYaw(angle * car.Tuning.wallAlign);
        }
    }
}
