using System;
using UnityEngine;

namespace Slamway
{
    /// <summary>
    /// Decides when the car is drifting and what the drift should look like: a car angle and a turn rate.
    /// CarController does the pushing. Angles are signed: positive means the nose points right of travel.
    /// </summary>
    public class DriftController : MonoBehaviour
    {
        float tapTimer, releaseTimer, liftTimer, airTimer;

        public bool IsDrifting { get; private set; }
        public int Direction { get; private set; }
        public float TargetAngle { get; private set; }
        public float TurnRate { get; private set; }
        /// <summary>0 while drifting, back up to 1 as the tyres hook up again.</summary>
        public float GripBlend { get; private set; } = 1f;
        public float Distance { get; private set; }
        public float Duration { get; private set; }

        public event Action DriftStarted;
        /// <summary>Distance in metres, then duration in seconds.</summary>
        public event Action<float, float> DriftEnded;

        public void Step(CarTuning t, float dt, float steer, float throttle, bool brakeTapped,
            float speed, float slipAngle, bool grounded, float cornerScale = 1f, float turning = 0f)
        {
            tapTimer = brakeTapped ? t.driftTapWindow : tapTimer - dt;

            if (tapTimer > 0f && grounded && speed > t.driftMinSpeed && Mathf.Abs(steer) >= t.driftMinSteer)
            {
                int wanted = steer > 0f ? 1 : -1;
                if (!IsDrifting) Begin(wanted, slipAngle, turning);
                else if (wanted != Direction) Flick(wanted);
                tapTimer = 0f;
            }

            if (!IsDrifting)
            {
                GripBlend = Mathf.MoveTowards(GripBlend, 1f, dt / Mathf.Max(0.01f, t.gripReturnTime));
                TargetAngle = Mathf.MoveTowards(TargetAngle, 0f, t.driftAngleSpeed * dt);
                return;
            }

            Duration += dt;
            Distance += speed * dt;

            float into = steer * Direction;
            float angle = into >= 0f
                ? Mathf.Lerp(t.driftAngleNeutral, t.driftAngleIn, into)
                : Mathf.Lerp(t.driftAngleNeutral, t.driftAngleOut, -into);
            float corner = into >= 0f
                ? Mathf.Lerp(t.driftCornerNeutral, t.driftCornerIn, into)
                : Mathf.Lerp(t.driftCornerNeutral, t.driftCornerOut, -into);

            float rate = Mathf.Min(corner * cornerScale / Mathf.Max(speed, 1f), t.driftMaxTurnRate);
            TargetAngle = Mathf.MoveTowards(TargetAngle, angle * Direction, t.driftAngleSpeed * dt);
            TurnRate = Mathf.Lerp(TurnRate, rate * Direction, 1f - Mathf.Exp(-t.driftTurnResponse * dt));

            // Steering hard the other way means "get me out", so it counts for more than just letting go.
            releaseTimer = into < 0.1f ? releaseTimer + dt * (into < -0.6f ? 1.6f : 1f) : 0f;
            liftTimer = throttle < 0.1f ? liftTimer + dt : 0f;
            airTimer = grounded ? 0f : airTimer + dt;

            if (releaseTimer > t.driftReleaseTime || liftTimer > t.driftLiftTime || airTimer > 0.6f
                || speed < t.driftMinSpeed * 0.7f)
                End();
        }

        void Begin(int direction, float slipAngle, float turning)
        {
            IsDrifting = true;
            Direction = direction;
            TargetAngle = slipAngle;
            TurnRate = turning; // carry on bending the way the car already was
            GripBlend = 0f;
            Distance = Duration = 0f;
            releaseTimer = liftTimer = airTimer = 0f;
            DriftStarted?.Invoke();
        }

        void Flick(int direction)
        {
            Direction = direction;
            releaseTimer = 0f;
        }

        void End()
        {
            IsDrifting = false;
            TurnRate = 0f;
            DriftEnded?.Invoke(Distance, Duration);
        }

        public void Cancel()
        {
            if (IsDrifting) End();
            GripBlend = 1f;
            TargetAngle = 0f;
            tapTimer = 0f;
        }
    }
}
