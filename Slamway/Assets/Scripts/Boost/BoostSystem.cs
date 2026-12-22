using System;
using UnityEngine;

namespace Slamway
{
    public enum BoostSource { None, NearMiss, Oncoming, Drift, Airtime, Slam }

    /// <summary>The boost meter: fills from risky driving, empties while the boost button is held.</summary>
    [DefaultExecutionOrder(-110)] // decides before the car drives
    [RequireComponent(typeof(CarController))]
    public class BoostSystem : MonoBehaviour
    {
        [SerializeField] BoostTuning tuning;
        [SerializeField] NearMissDetector nearMisses;
        [SerializeField] TrafficManager traffic;

        CarController car;
        float airTimer, oncomingTimer, oncomingGone;
        bool mustRelease;

        public BoostTuning Tuning => tuning;
        public float Amount { get; private set; }
        public float Fill => Amount / Capacity;
        /// <summary>Grows with takedowns.</summary>
        public float Capacity { get; private set; }
        public bool IsBoosting { get; private set; }
        public bool Ready => Amount >= tuning.minimumToStart;
        /// <summary>What is filling the meter right now, not counting one-off awards.</summary>
        public BoostSource Filling { get; private set; }

        /// <summary>Metres driven against the traffic without a real break. 0 when not doing it.</summary>
        public float OncomingDistance { get; private set; }
        /// <summary>0 at first, 1 once it pays the full rate.</summary>
        public float OncomingHeat => Mathf.Clamp01(oncomingTimer / tuning.oncomingRamp);

        public event Action BoostStarted, BoostEnded;
        /// <summary>One-off awards, with the amount.</summary>
        public event Action<BoostSource, float> Awarded;

        void Awake()
        {
            car = GetComponent<CarController>();
            Capacity = tuning.capacity;
            Amount = tuning.startAmount;
        }

        void OnEnable() => nearMisses.Missed += OnNearMiss;
        void OnDisable()
        {
            nearMisses.Missed -= OnNearMiss;
            Stop();
        }

        void OnNearMiss(NearMiss miss)
        {
            float amount = tuning.nearMiss + Mathf.Min(tuning.maxChainBonus, (miss.Chain - 1) * tuning.perChainLink);
            if (miss.Oncoming) amount += tuning.headOnBonus;
            Award(BoostSource.NearMiss, amount);
        }

        public void Award(BoostSource source, float amount)
        {
            Add(amount);
            Awarded?.Invoke(source, amount);
        }

        public void SetAmount(float amount) => Amount = Mathf.Clamp(amount, 0f, Capacity);

        public void Refill() => SetAmount(Capacity);

        /// <summary>Makes the bar longer, by a share of its normal length.</summary>
        public void GrowBar(float share, float limit) => Capacity = Mathf.Min(tuning.capacity * limit, Capacity + tuning.capacity * share);

        void Add(float amount) => SetAmount(Amount + amount);

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            if (car.Wrecked) { Stop(); Filling = BoostSource.None; airTimer = 0f; EndOncoming(); return; }
            EarnWhileDriving(dt);

            bool held = !car.Locked && car.Input && car.Input.Boost;
            if (!held) mustRelease = false;
            if (IsBoosting)
            {
                Add(-tuning.burnRate * dt);
                // Running dry needs a fresh press, so boost never stutters on and off.
                if (Amount <= 0f) mustRelease = true;
                if (!held || mustRelease) Stop();
            }
            else if (held && !mustRelease && Ready)
            {
                IsBoosting = true;
                BoostStarted?.Invoke();
            }
            car.Boosting = IsBoosting;
        }

        void EarnWhileDriving(float dt)
        {
            Filling = BoostSource.None;
            airTimer = car.Suspension.GroundedWheels == 0 ? airTimer + dt : 0f;
            if (car.Speed < tuning.minimumSpeed) { EndOncoming(); return; }

            if (traffic.PlayerOffset < -tuning.oncomingDepth && traffic.PlayerGoingForward)
            {
                Earn(BoostSource.Oncoming, Mathf.Lerp(tuning.oncoming, tuning.oncomingFull, OncomingHeat));
                oncomingTimer += dt;
                oncomingGone = 0f;
                OncomingDistance += car.Speed * dt;
            }
            else if (OncomingDistance > 0f && (oncomingGone += dt) > tuning.oncomingGrace) EndOncoming();
            if (car.Drift.IsDrifting) Earn(BoostSource.Drift, tuning.drift);
            if (airTimer > tuning.minimumAirtime) Earn(BoostSource.Airtime, tuning.airtime);

            void Earn(BoostSource source, float perSecond)
            {
                Filling = source;
                Add(perSecond * dt);
            }
        }

        void EndOncoming() => OncomingDistance = oncomingTimer = oncomingGone = 0f;

        void Stop()
        {
            if (!IsBoosting) return;
            IsBoosting = false;
            car.Boosting = false;
            BoostEnded?.Invoke();
        }
    }
}
