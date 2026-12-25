using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Slamway
{
    /// <summary>Turns one map into its day or night version when the scene starts.</summary>
    [DefaultExecutionOrder(-200)]
    public class TimeOfDay : MonoBehaviour
    {
        /// <summary>A shared material whose glow depends on the time of day.</summary>
        [Serializable]
        public struct Glow
        {
            public Material material;
            [ColorUsage(false, true)] public Color day, night;
        }

        [SerializeField] LightLook day = new LightLook(), night = new LightLook();
        [SerializeField] Light sun;
        [SerializeField] Material sky, road, roadPlain, street, water;
        [SerializeField] Texture2D dryRoad, dryRoadBumps, wetRoad, wetRoadBumps, dryPlain, wetPlain;
        [SerializeField] Glow[] glows = new Glow[0];
        [SerializeField] Volume grade;
        [Tooltip("Things that only exist at night.")]
        [SerializeField] GameObject[] nightOnly = new GameObject[0];
        [SerializeField] TrackPath track;
        [Tooltip("From and to, in metres round the lap, for each stretch under cover.")]
        [SerializeField] Vector2[] tunnels = new Vector2[0];
        [SerializeField] float tunnelLight = .3f;
        [SerializeField] Vector2 waterDrift = new Vector2(.006f, .004f);

        float cover;

        /// <summary>0 in the open, 1 deep inside a tunnel.</summary>
        public float Cover => cover;
        public static bool IsNight { get; private set; }
        public LightLook Look { get; private set; }

        void Awake() => Apply(GameChoice.Night);

        public void Apply(bool atNight)
        {
            LightLook look = Look = atNight ? night : day;
            IsNight = look.lit;
            sun.color = look.sunColour;
            sun.intensity = look.sunPower;
            sun.shadowStrength = look.shadowStrength;
            sun.transform.rotation = Quaternion.Euler(look.sunAngles.x, look.sunAngles.y, 0f);

            sky.SetColor("_Zenith", look.zenith);
            sky.SetColor("_Horizon", look.horizon);
            sky.SetColor("_CloudLight", look.cloudLight);
            sky.SetColor("_CloudShade", look.cloudShade);
            sky.SetFloat("_Clouds", look.clouds);
            sky.SetFloat("_Stars", look.stars);
            sky.SetColor("_SunColor", look.sunColour * (atNight ? 1.2f : 14f));
            sky.SetFloat("_SunSize", atNight ? .012f : .009f);
            sky.SetVector("_SunDirection", -sun.transform.forward);
            RenderSettings.skybox = sky;
            RenderSettings.sun = sun;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = look.horizon;
            RenderSettings.fogDensity = look.fogDensity;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            cover = 0f;
            Ambient(1f);

            Pave(road, look.wet ? wetRoad : dryRoad, look.wet, atNight);
            Pave(roadPlain, look.wet ? wetPlain : dryPlain, look.wet, atNight);
            street.SetColor("_BaseColor", look.wet ? new Color(.68f, .68f, .7f) : Color.white);
            foreach (Glow glow in glows) glow.material.SetColor("_EmissionColor", atNight ? glow.night : glow.day);
            foreach (GameObject thing in nightOnly) thing.SetActive(look.lit);
            if (grade && grade.profile.TryGet(out ColorAdjustments colour)) colour.postExposure.Override(look.exposure);
        }

        void Pave(Material surface, Texture2D picture, bool wet, bool atNight)
        {
            if (!surface) return;
            surface.SetTexture("_BaseMap", picture);
            surface.SetColor("_BaseColor", wet || atNight ? Color.white : new Color(1.35f, 1.33f, 1.3f));
            surface.SetFloat("_BumpScale", wet ? .22f : .45f);
            surface.SetFloat("_DetailNormalMapScale", wet ? .12f : .3f);
            surface.SetTexture("_BumpMap", wet ? wetRoadBumps : dryRoadBumps);
        }

        void Ambient(float amount)
        {
            RenderSettings.ambientSkyColor = Look.ambientSky * amount;
            RenderSettings.ambientEquatorColor = Look.ambientSide * amount;
            RenderSettings.ambientGroundColor = Look.ambientGround * amount;
        }

        void LateUpdate()
        {
            if (water) water.SetTextureOffset("_BaseMap", waterDrift * Time.time);
            if (tunnels.Length == 0 || !Camera.main) return;
            // Daylight can't reach far into a tunnel.
            float at = track.Project(Camera.main.transform.position, out float side, out int route), inside = 0f;
            foreach (Vector2 t in tunnels)
                if (route == 0 && Mathf.Abs(side) < 16f) inside = Mathf.Max(inside, Mathf.Min(Mathf.InverseLerp(t.x - 8f, t.x + 25f, at), Mathf.InverseLerp(t.y + 8f, t.y - 25f, at)));
            if (Mathf.Abs(inside - cover) < .004f) return;
            cover = inside;
            Ambient(Mathf.Lerp(1f, tunnelLight, cover));
        }
    }
}
