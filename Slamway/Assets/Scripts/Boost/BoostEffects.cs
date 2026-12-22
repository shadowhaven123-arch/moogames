using UnityEngine;
using UnityEngine.Rendering;

namespace Slamway
{
    /// <summary>Exhaust flames and motion blur while boosting. The chase camera handles its own part.</summary>
    public class BoostEffects : MonoBehaviour
    {
        [SerializeField] CarController car;
        [SerializeField] ParticleSystem[] flames = new ParticleSystem[0];
        [SerializeField] float flamesPerSecond = 90f;
        [Tooltip("Post-processing used only while boosting.")]
        [SerializeField] Volume blur;
        [SerializeField] float blurIn = 6f, blurOut = 3f;

        // Shows everything faintly for a few frames at the start, so the first real boost doesn't stutter.
        int warmUp = 5;

        void Update()
        {
            if (warmUp > 0)
            {
                warmUp--;
                if (blur) blur.weight = warmUp > 0 ? 0.02f : 0f;
                foreach (ParticleSystem flame in flames) flame.Emit(1);
                return;
            }
            foreach (ParticleSystem flame in flames)
            {
                ParticleSystem.EmissionModule emission = flame.emission;
                emission.rateOverTime = car.Boosting ? flamesPerSecond : 0f;
            }
            if (blur) blur.weight = Mathf.MoveTowards(blur.weight, car.Boosting ? 1f : 0f, (car.Boosting ? blurIn : blurOut) * Time.deltaTime);
        }
    }
}
