using UnityEngine;

namespace Slamway
{
    /// <summary>Opens the race on the front of the player's car, then swings round behind it for the countdown.</summary>
    [DefaultExecutionOrder(-55)] // tells the chase camera what to do just before it moves
    public class StartShot : MonoBehaviour
    {
        [SerializeField] RaceManager race;
        [SerializeField] ChaseCamera chase;
        [Tooltip("Where the view starts and where it has drifted to when the swing begins. 180 is dead ahead of the car, looking back.")]
        [SerializeField] float fromAngle = 208f, toAngle = 160f;

        bool staging;

        void LateUpdate()
        {
            // Smooth between physics steps.
            float left = race.CountdownLeft - (Time.time - Time.fixedTime);
            if (race.State != RaceState.Countdown || !race.Rolling || left <= race.CountdownSeconds)
            {
                if (staging) chase.Stage(0f, 0f);
                staging = false;
                return;
            }
            if (!staging) chase.Snap();
            staging = true;
            float swing = Mathf.Clamp01(1f - (left - race.CountdownSeconds) / race.SwingSeconds);
            float drift = 1f - Mathf.Clamp01((left - race.CountdownSeconds - race.SwingSeconds) / race.FrontSeconds);
            // Leaves gently and settles gently.
            float eased = swing * swing * swing * (swing * (swing * 6f - 15f) + 10f);
            chase.Stage(Mathf.Lerp(Mathf.Lerp(fromAngle, toAngle, drift), 0f, eased), 1f - eased);
        }
    }
}
