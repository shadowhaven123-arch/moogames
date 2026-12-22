using UnityEngine;

namespace Slamway
{
    /// <summary>
    /// A city has hundreds of lamps but only the near ones need a real light. This keeps a small set of lights
    /// on whichever lamps are closest ahead of the camera, fading them in and out so nothing pops.
    /// </summary>
    public class StreetLamps : MonoBehaviour
    {
        [SerializeField] Vector3[] lamps = new Vector3[0];
        [SerializeField] Color[] colours = new Color[0];
        [SerializeField] int lights = 80;
        [SerializeField] float reach = 190f, fade = 45f, power = 720f, range = 40f, angle = 142f;

        [Tooltip("Shine every way instead of down.")]
        [SerializeField] bool point;

        [Header("Shadows")]
        [Tooltip("How many of the nearest lamps cast shadows, and how far away they can be.")]
        [SerializeField] int shadowLights = 8;
        [SerializeField] float shadowReach = 75f, shadowFade = 32f, shadowStrength = 0.95f;

        Light[] pool;
        int[] holder;       // which light a lamp has, or -1
        int[] lampOf;
        float[] away, nearest;

        /// <summary>Lamps casting shadows right now.</summary>
        public int CastingShadows { get; private set; }

        public void SetLamps(Vector3[] places, Color[] tints) { lamps = places; colours = tints; }
        public int Count => lamps.Length;

        void Start()
        {
            lights = Mathf.Min(lights, lamps.Length);
            pool = new Light[lights];
            lampOf = new int[lights];
            away = new float[lights];
            nearest = new float[lights];
            holder = new int[lamps.Length];
            for (int i = 0; i < holder.Length; i++) holder[i] = -1;
            for (int i = 0; i < lights; i++)
            {
                var light = new GameObject("StreetLight").AddComponent<Light>();
                light.transform.SetParent(transform, false);
                light.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                light.type = point ? LightType.Point : LightType.Spot;
                light.spotAngle = angle;
                light.innerSpotAngle = angle * .45f;
                light.range = range;
                light.shadows = LightShadows.None;
                light.shadowNearPlane = 0.4f;
                light.enabled = false;
                pool[i] = light;
                lampOf[i] = -1;
            }
        }

        void LateUpdate()
        {
            Camera view = Camera.main;
            if (!view) return;
            Vector3 eye = view.transform.position + view.transform.forward * (reach * .45f);
            for (int i = 0; i < lights; i++)
            {
                if (lampOf[i] < 0) continue;
                float strength = Strength(lampOf[i], eye);
                if (strength > 0f) { pool[i].intensity = power * strength; continue; }
                holder[lampOf[i]] = -1;
                lampOf[i] = -1;
                pool[i].enabled = false;
            }
            Fill(eye);
            if (!point) CastShadows(view.transform.position + view.transform.forward * 14f);
        }

        /// <summary>The nearest few lamps cast shadows, each fading in and out so none pop.</summary>
        void CastShadows(Vector3 centre)
        {
            for (int i = 0; i < lights; i++)
                nearest[i] = away[i] = lampOf[i] < 0 ? float.MaxValue : Vector3.Distance(pool[i].transform.position, centre);
            System.Array.Sort(nearest);
            float limit = lights > shadowLights ? Mathf.Min(shadowReach, nearest[shadowLights]) : shadowReach;
            CastingShadows = 0;
            for (int i = 0; i < lights; i++)
            {
                float strength = Mathf.Clamp01((limit - away[i]) / shadowFade) * shadowStrength;
                pool[i].shadows = strength > 0.01f ? LightShadows.Soft : LightShadows.None;
                if (strength <= 0.01f) continue;
                pool[i].shadowStrength = strength;
                CastingShadows++;
            }
        }

        void Fill(Vector3 eye)
        {
            int free = 0;
            for (int n = 0; n < lamps.Length; n++)
            {
                if (holder[n] >= 0 || Strength(n, eye) <= 0f) continue;
                while (free < lights && lampOf[free] >= 0) free++;
                if (free == lights) return;
                lampOf[free] = n;
                holder[n] = free;
                pool[free].transform.position = lamps[n];
                pool[free].color = colours[n];
                pool[free].intensity = power * Strength(n, eye);
                pool[free].enabled = true;
            }
        }

        float Strength(int lamp, Vector3 eye) => Mathf.Clamp01((reach * .75f - Vector3.Distance(lamps[lamp], eye)) / fade);
    }
}
