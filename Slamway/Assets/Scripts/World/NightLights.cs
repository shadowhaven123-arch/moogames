using UnityEngine;

namespace Slamway
{
    /// <summary>Headlights and tail glow, only switched on at night.</summary>
    public class NightLights : MonoBehaviour
    {
        [SerializeField] GameObject[] parts = new GameObject[0];
        [Tooltip("Optional. Lights go out while this car is wrecked.")]
        [SerializeField] CarController car;

        bool on = true;

        void OnEnable() => Switch(TimeOfDay.IsNight);
        void Update() { if (car) Switch(TimeOfDay.IsNight && !car.Wrecked); }

        void Switch(bool now)
        {
            if (now == on && parts.Length > 0 && parts[0].activeSelf == now) return;
            on = now;
            foreach (GameObject part in parts) part.SetActive(now);
        }
    }
}
