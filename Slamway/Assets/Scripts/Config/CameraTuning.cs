using UnityEngine;

namespace Slamway
{
    [CreateAssetMenu(menuName = "Slamway/Camera Tuning")]
    public class CameraTuning : ScriptableObject
    {
        [Header("Position (metres)")]
        public float distance = 5.1f;
        [Tooltip("Change in distance at top speed. Negative pulls in, because the wide view pushes the car away.")]
        public float distanceAtSpeed = -0.9f;
        public float height = 2.35f;
        [Tooltip("Height change at top speed. Too low and the car hides the traffic ahead.")]
        public float heightAtSpeed = 0.15f;
        public float lookHeight = 1.05f;
        public float lookAhead = 9f;

        [Header("Turning")]
        [Tooltip("0 follows the nose, 1 follows the direction of travel.")]
        [Range(0f, 1f)] public float followTravel = 0.7f;
        public float yawSharpness = 7f;
        public float pitchSharpness = 6f;
        public float heightSharpness = 14f;
        [Tooltip("Camera lean in corners, degrees.")]
        public float lean = 2.5f;

        [Header("Looking around")]
        [Tooltip("How far the look stick has to be pushed.")]
        [Range(0.1f, 0.95f)] public float lookPush = 0.5f;
        [Tooltip("How fast the view swings to the side and back.")]
        public float lookSharpness = 13f;

        [Header("Opening shot of the race")]
        public float stageDistance = 5.4f;
        public float stageHeight = 0.95f;
        public float stageLookHeight = 0.75f;
        public float stageFov = 52f;
        [Tooltip("Metres ahead of the car the side and back views aim. Lower keeps the car nearer the middle.")]
        public float lookAroundAhead = 5f;
        [Tooltip("Closest the view may come to the car when a wall is in the way.")]
        public float lookClosest = 2.4f;

        [Header("Field of view")]
        public float fov = 62f;
        public float fovAtSpeed = 90f;
        public float fovSharpness = 4f;

        [Header("Speed rumble")]
        public float rumble = 0.03f;
        public float rumbleFrequency = 19f;

        [Header("Boost")]
        public float boostFov = 16f;
        public float boostDistance = 0.7f;
        public float boostRumble = 0.05f;
        [Tooltip("How fast the boost view kicks in and lets go.")]
        public float boostIn = 7f;
        public float boostOut = 2.5f;

        [Header("Wind streaks")]
        [Tooltip("Speed where streaks begin, as a share of top speed.")]
        [Range(0f, 1f)] public float streaksFrom = 0.55f;
        public float streaksPerSecond = 70f;
    }
}
