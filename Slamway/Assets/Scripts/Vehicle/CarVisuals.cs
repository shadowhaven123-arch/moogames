using UnityEngine;

namespace Slamway
{
    /// <summary>Wheel spin, steering and body lean. Looks only, no effect on driving.</summary>
    public class CarVisuals : MonoBehaviour
    {
        [SerializeField] CarController car;
        [Tooltip("Put any car model prefab under this car and assign it here.")]
        [SerializeField] CarModel model;
        [SerializeField] float maxWheelAngle = 24f;
        [Tooltip("Metres the wheels are drawn inboard of the springs, so they sit under the arches.")]
        [SerializeField] float wheelInset = 0.08f;
        [SerializeField] float rollDegrees = 6.5f;
        [SerializeField] float pitchDegrees = 3.8f;
        [Tooltip("How stiffly the body follows, and how fast its sway dies away. Low settling lets it rock, which reads as weight.")]
        [SerializeField] float swayStiffness = 75f, swaySettling = 9.5f;

        float roll, pitch, rollSpeed, pitchSpeed, spin, wheelAngle, lastSpeed, smoothedAccel;

        void Sway(ref float angle, ref float speed, float target, float dt)
        {
            speed += ((target - angle) * swayStiffness - speed * swaySettling) * dt;
            angle += speed * dt;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || car.Wrecked) return;

            float accel = (car.ForwardSpeed - lastSpeed) / dt;
            lastSpeed = car.ForwardSpeed;
            smoothedAccel = Mathf.Lerp(smoothedAccel, Mathf.Clamp(accel / 25f, -1f, 1f), 1f - Mathf.Exp(-5f * dt));

            float load = Mathf.Clamp01(car.Speed / 30f);
            float lean = car.Drift.IsDrifting ? car.Drift.Direction * 1.3f : car.Steer;
            float ease = 1f - Mathf.Exp(-8f * dt);
            // Small steps, so a slow frame can't make the springs run away.
            int steps = Mathf.Clamp(Mathf.CeilToInt(dt / 0.01f), 1, 10);
            float step = Mathf.Min(dt, 0.1f) / steps;
            for (int i = 0; i < steps; i++)
            {
                Sway(ref roll, ref rollSpeed, lean * rollDegrees * load, step);
                Sway(ref pitch, ref pitchSpeed, -smoothedAccel * pitchDegrees, step);
            }
            model.leaningBody.localRotation = Quaternion.Euler(pitch, 0f, roll);

            // In a drift the front wheels point where the car is going.
            float target = car.Drift.IsDrifting
                ? Mathf.Clamp(-car.SlipAngle * 0.8f, -maxWheelAngle, maxWheelAngle)
                : car.Steer * maxWheelAngle * Mathf.Lerp(1f, 0.35f, load);
            wheelAngle = Mathf.Lerp(wheelAngle, target, ease * 1.4f);
            spin = Mathf.Repeat(spin + car.ForwardSpeed / car.Tuning.wheelRadius * Mathf.Rad2Deg * dt, 360f);

            for (int i = 0; i < model.wheels.Length; i++)
            {
                Transform anchor = car.Suspension.Anchor(i);
                model.wheels[i].localPosition = anchor.localPosition + Vector3.down * car.Suspension.Length(i)
                    - Vector3.right * (Mathf.Sign(anchor.localPosition.x) * wheelInset);
                model.wheels[i].localRotation = Quaternion.Euler(0f, i < 2 ? wheelAngle : 0f, 0f) * Quaternion.Euler(spin, 0f, 0f);
            }
        }
    }
}
