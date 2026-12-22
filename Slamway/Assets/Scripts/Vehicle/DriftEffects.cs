using UnityEngine;

namespace Slamway
{
    /// <summary>Tyre smoke and skid marks at the rear wheels.</summary>
    public class DriftEffects : MonoBehaviour
    {
        [SerializeField] CarController car;
        [SerializeField] ParticleSystem[] smoke = new ParticleSystem[2];
        [SerializeField] TrailRenderer[] skids = new TrailRenderer[2];
        [SerializeField] float smokePerMetre = 2.4f;
        [SerializeField] float slipForSmoke = 9f;

        void LateUpdate()
        {
            for (int i = 0; i < 2; i++)
            {
                int wheel = i + 2;
                bool contact = car.Suspension.Contact(wheel);
                bool sliding = contact && !car.Wrecked && car.Speed > 8f && Mathf.Abs(car.SlipAngle) > slipForSmoke;
                if (contact)
                {
                    Transform anchor = car.Suspension.Anchor(wheel);
                    float drop = car.Suspension.Length(wheel) + car.Tuning.wheelRadius - 0.045f;
                    Vector3 point = anchor.position - anchor.up * drop;
                    skids[i].transform.position = point;
                    smoke[i].transform.position = point + Vector3.up * 0.15f;
                }
                skids[i].emitting = sliding;
                ParticleSystem.EmissionModule emission = smoke[i].emission;
                emission.rateOverTime = sliding ? smokePerMetre * car.Speed : 0f;
            }
        }

        public void ClearSkids()
        {
            foreach (TrailRenderer skid in skids) skid.Clear();
        }
    }
}
