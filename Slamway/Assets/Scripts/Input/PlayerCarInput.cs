using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Slamway
{
    /// <summary>Reads the Input System in Update and holds the values for FixedUpdate.</summary>
    public class PlayerCarInput : CarInputSource
    {
        [SerializeField] InputActionAsset actions;

        InputActionMap map;
        InputAction steer, throttle, brake, boost, reset, look;
        float steerValue, throttleValue, brakeValue;
        bool brakeTapped, boostHeld;
        Vector2 lookValue;

        public override float Steer => steerValue;
        public override float Throttle => throttleValue;
        public override float Brake => brakeValue;
        public override bool Boost => boostHeld;
        public override Vector2 Look => lookValue;
        public event Action ResetPressed;

        void Awake()
        {
            map = actions.FindActionMap("Driving", true);
            steer = map.FindAction("Steer", true);
            throttle = map.FindAction("Throttle", true);
            brake = map.FindAction("Brake", true);
            boost = map.FindAction("Boost", true);
            reset = map.FindAction("Reset", true);
            look = map.FindAction("Look", true);
        }

        void OnEnable() => map.Enable();

        void OnDisable()
        {
            map.Disable();
            steerValue = throttleValue = brakeValue = 0f;
            brakeTapped = boostHeld = false;
            lookValue = Vector2.zero;
        }

        void Update()
        {
            steerValue = Mathf.Clamp(steer.ReadValue<float>(), -1f, 1f);
            throttleValue = Mathf.Clamp01(throttle.ReadValue<float>());
            brakeValue = Mathf.Clamp01(brake.ReadValue<float>());
            boostHeld = boost.IsPressed();
            lookValue = look.ReadValue<Vector2>();
            if (brake.WasPressedThisFrame()) brakeTapped = true;
            if (reset.WasPressedThisFrame()) ResetPressed?.Invoke();
        }

        public override bool ConsumeBrakeTap()
        {
            bool tapped = brakeTapped;
            brakeTapped = false;
            return tapped;
        }
    }
}
