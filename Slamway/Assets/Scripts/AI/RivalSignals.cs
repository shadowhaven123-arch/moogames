using UnityEngine;

namespace Slamway
{
    /// <summary>The warnings a rival gives: headlights flash before a hit, brake lights flare before a brake check.</summary>
    public class RivalSignals : MonoBehaviour
    {
        [SerializeField] RivalDriver mind;
        [SerializeField] CarController car;
        [SerializeField] GameObject[] flashes = new GameObject[0], brakes = new GameObject[0];

        void Update()
        {
            bool alive = !car.Wrecked && mind.isActiveAndEnabled;
            bool check = mind.Move == RivalMove.BrakeCheck;
            bool warning = alive && mind.Phase == AttackPhase.Tell;
            Show(flashes, warning && !check && Mathf.Repeat(Time.time * 7f, 1f) < 0.55f);
            Show(brakes, alive && (warning && check || car.Brake > 0.1f));
        }

        static void Show(GameObject[] parts, bool on)
        {
            foreach (GameObject part in parts) if (part.activeSelf != on) part.SetActive(on);
        }
    }
}
