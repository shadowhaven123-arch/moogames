using System;
using UnityEngine;

namespace Slamway
{
    /// <summary>Puts the car back on the road when asked, flipped, or off the track.</summary>
    [RequireComponent(typeof(CarController))]
    public class TrackRespawner : MonoBehaviour
    {
        [SerializeField] TrackPath track;
        [SerializeField] PlayerCarInput playerInput;
        [SerializeField] DriftEffects effects;
        [SerializeField] float flippedTime = 1.5f;

        CarController car;
        float flippedTimer;

        /// <summary>Set while the race start drives the car, so a reset can't pull it out of line.</summary>
        public bool Held { get; set; }
        public int RespawnCount { get; private set; }
        public event Action Respawned;

        void Awake() => car = GetComponent<CarController>();
        void OnEnable() { if (playerInput) playerInput.ResetPressed += Respawn; }
        void OnDisable() { if (playerInput) playerInput.ResetPressed -= Respawn; }

        void FixedUpdate()
        {
            bool flipped = Vector3.Dot(transform.up, Vector3.up) < 0.3f && car.Speed < 15f;
            flippedTimer = flipped ? flippedTimer + Time.fixedDeltaTime : 0f;
            if (flippedTimer > flippedTime) { Respawn(); return; }

            float distance = track.Project(transform.position, out float offset, out int route);
            track.Sample(distance, 0f, route, out Vector3 centre, out _);
            if (Mathf.Abs(offset) > track.HalfWidth + 25f || transform.position.y < centre.y - 5f) Respawn();
        }

        public void Respawn()
        {
            if (!car.Locked && !Held) PutBack();
        }

        void PutBack()
        {
            float distance = track.Project(transform.position, out float offset, out int route);
            // Off a road that has been shut for good: carry on along the one that replaced it.
            if (route > 0 && track.Branches[route - 1].closed) { route = 0; offset = 5.6f; }
            float limit = track.HalfWidthAt(distance, route) - (route > 0 ? 2f : 3f);
            // Never face a pillar: move over into the lane beside it.
            foreach (float pillar in track.PillarsOn(route))
            {
                float gap = track.Gap(distance, pillar);
                if (gap > -4f && gap < 60f && Mathf.Abs(offset) < 4f) offset = offset < 0f ? -Mathf.Min(5.6f, limit) : Mathf.Min(5.6f, limit);
            }
            track.Sample(distance, Mathf.Clamp(offset, -limit, limit), route, out Vector3 position, out Quaternion rotation);
            car.Teleport(position + Vector3.up * 0.1f, rotation, 0f);
            if (effects) effects.ClearSkids();
            flippedTimer = 0f;
            RespawnCount++;
            Respawned?.Invoke();
        }
    }
}
