using UnityEngine;

namespace Slamway
{
    /// <summary>Engine, wind and boost sounds, driven by what the car is doing.</summary>
    public class CarAudio : MonoBehaviour
    {
        [SerializeField] CarController car;
        [SerializeField] BoostSystem boost;
        [SerializeField] AudioSource engine, wind, boostLoop, oneShots;
        [SerializeField] AudioClip boostStart;

        [Header("Engine")]
        [SerializeField] int gears = 5;
        [SerializeField] float idlePitch = 0.4f, redlinePitch = 1.55f;
        [Range(0f, 1f)] [SerializeField] float engineVolume = 0.42f;

        [Header("Wind and boost")]
        [Range(0f, 1f)] [SerializeField] float windVolume = 0.35f;
        [Range(0f, 1f)] [SerializeField] float boostVolume = 0.6f;

        float pitch = 0.4f, load;

        void OnEnable() => boost.BoostStarted += PlayStart;
        void OnDisable() => boost.BoostStarted -= PlayStart;
        void PlayStart() => oneShots.PlayOneShot(boostStart, boostVolume);

        void Update()
        {
            float dt = Time.deltaTime;
            float speed = Mathf.Abs(car.ForwardSpeed) / car.Tuning.topSpeed;
            // Each gear starts part way up the revs, so the note climbs, drops and climbs again.
            float along = Mathf.Min(speed, 0.999f) * gears;
            int gear = Mathf.FloorToInt(along);
            float revs = gear == 0 ? along : Mathf.Lerp(0.55f, 1f, along - gear);
            if (speed > 1f) revs = speed; // past the normal top speed only boost gets you
            revs = Mathf.Max(revs, car.Throttle * 0.25f);
            pitch = Mathf.Lerp(pitch, Mathf.LerpUnclamped(idlePitch, redlinePitch, revs), 1f - Mathf.Exp(-12f * dt));
            load = Mathf.Lerp(load, Mathf.Max(car.Throttle, car.Boosting ? 1f : 0f), 1f - Mathf.Exp(-8f * dt));
            float slow = Mathf.Lerp(0.55f, 1f, Time.timeScale);
            engine.pitch = pitch * slow;
            engine.volume = (car.Wrecked ? 0f : 1f) * engineVolume * Mathf.Lerp(0.45f, 1f, load);

            float rush = Mathf.Clamp01(car.Speed / car.Tuning.topSpeed);
            wind.volume = windVolume * rush * rush * (car.Boosting ? 1.4f : 1f);
            wind.pitch = Mathf.Lerp(0.7f, 1.25f, car.Speed / car.Tuning.boostTopSpeed);

            boostLoop.volume = Mathf.MoveTowards(boostLoop.volume, car.Boosting ? boostVolume : 0f, dt * (car.Boosting ? 5f : 2.5f));
        }
    }
}
