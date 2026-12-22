using UnityEngine;

namespace Slamway
{
    /// <summary>Every handling number for one kind of car. Safe to edit while the game is playing.</summary>
    [CreateAssetMenu(menuName = "Slamway/Car Tuning")]
    public class CarTuning : ScriptableObject
    {
        [Header("Engine (m/s, 1 m/s = 2.24 mph)")]
        public float topSpeed = 75f;
        [Tooltip("Acceleration from a standstill, m/s^2.")]
        public float launchAcceleration = 19f;
        [Tooltip("Higher keeps the car pulling hard for longer before it nears top speed.")]
        public float powerCurve = 1.8f;
        public float brakeDeceleration = 34f;
        public float coastDeceleration = 2.5f;
        public float reverseSpeed = 14f;
        public float reverseAcceleration = 12f;

        [Header("Boost")]
        public float boostTopSpeed = 98f;
        [Tooltip("Extra push while boosting, m/s per second.")]
        public float boostAcceleration = 20f;
        [Tooltip("How fast speed above the normal top speed fades when boost ends.")]
        public float overspeedDrag = 7f;

        [Header("Steering")]
        [Tooltip("How fast steering moves toward the input, per second.")]
        public float steerSpeed = 4.8f;
        public float steerReturnSpeed = 7.5f;
        [Tooltip("Tightest circle at parking speed, metres.")]
        public float minTurnRadius = 7f;
        [Tooltip("Most the car can turn at low speed, radians per second.")]
        public float maxTurnRate = 1.5f;
        [Tooltip("Cornering force without drifting, m/s^2. Higher means tighter fast corners.")]
        public float cornerAcceleration = 29f;

        [Header("Grip and stability")]
        [Tooltip("How fast sideways sliding is removed, per second.")]
        public float grip = 7f;
        [Tooltip("Limit on sideways grip, m/s^2. Lower lets hits shove the car further.")]
        public float maxGripAcceleration = 60f;
        [Tooltip("How hard the nose is pulled to its target angle.")]
        public float slipCorrection = 4.5f;
        public float yawResponse = 14f;
        public float maxYawRate = 3.2f;
        [Tooltip("How fast the car swings round when knocked backwards, radians per second.")]
        public float spinRecoveryRate = 3.5f;

        [Header("Drift start and end")]
        public float driftMinSpeed = 18f;
        [Range(0f, 1f)] public float driftMinSteer = 0.25f;
        [Tooltip("A brake tap still counts if steering follows within this time.")]
        public float driftTapWindow = 0.25f;
        [Tooltip("Time without steering into the drift before it ends.")]
        public float driftReleaseTime = 0.32f;
        [Tooltip("Time off the throttle before the drift ends.")]
        public float driftLiftTime = 0.7f;
        [Tooltip("Seconds for full grip to return after a drift.")]
        public float gripReturnTime = 0.24f;

        [Header("Drift shape")]
        [Tooltip("Car angle in degrees when steering fully in, not steering, and steering out.")]
        public float driftAngleIn = 40f;
        public float driftAngleNeutral = 24f;
        public float driftAngleOut = 8f;
        [Tooltip("Cornering force m/s^2 when steering fully in, not steering, and steering out.")]
        public float driftCornerIn = 62f;
        public float driftCornerNeutral = 34f;
        public float driftCornerOut = -10f;
        public float driftMaxTurnRate = 1.7f;
        [Tooltip("Degrees per second the drift angle can change.")]
        public float driftAngleSpeed = 420f;
        [Tooltip("How fast steering follows the stick in a drift, per second.")]
        public float driftSteerSpeed = 22f;
        [Tooltip("How quickly the line bends when you steer in a drift. Higher is snappier.")]
        public float driftTurnResponse = 30f;
        [Tooltip("How hard the nose is pulled to the drift angle.")]
        public float driftSlipCorrection = 12f;
        [Tooltip("How hard the car is turned in a drift, and the fastest it may swing, radians per second.")]
        public float driftYawResponse = 26f;
        public float driftMaxYawRate = 5f;
        [Tooltip("Speed lost while drifting at full angle, m/s^2.")]
        public float driftDrag = 0.8f;

        [Header("Suspension (per wheel)")]
        public float suspensionLength = 0.4f;
        public float wheelRadius = 0.36f;
        public float springStrength = 62000f;
        public float springDamping = 5200f;

        [Header("Air and gravity")]
        [Tooltip("Added to normal gravity, m/s^2. Higher makes jumps shorter and snappier.")]
        public float extraGravity = 8f;
        [Tooltip("Extra downward pull at top speed while on the road, m/s^2.")]
        public float downforce = 6f;
        public float airLevelling = 14f;
        public float airLevellingDamping = 5f;
        public float airYawRate = 0.5f;

        [Header("Walls")]
        [Tooltip("How strongly a wall scrape turns the nose along the wall.")]
        public float wallAlign = 7f;
    }
}
