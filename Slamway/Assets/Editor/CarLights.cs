using System.Collections.Generic;
using UnityEngine;

namespace Slamway.EditorTools
{
    /// <summary>Adds headlight beams and soft glows round the lamps. NightLights switches them on after dark.</summary>
    public static class CarLights
    {
        public static void Add(GameObject car, CarController driver, Vector3 front, Vector3 back, int beams, float power, float range)
        {
            var parts = new List<Object>();
            for (int i = 0; i < beams; i++)
            {
                var beam = new GameObject("Headlight" + i).AddComponent<Light>();
                beam.transform.SetParent(car.transform, false);
                beam.transform.localPosition = new Vector3(beams == 1 ? 0f : i == 0 ? -front.x : front.x, front.y, front.z + .05f);
                beam.transform.localRotation = Quaternion.Euler(2.2f, beams == 1 ? 0f : i == 0 ? -3f : 3f, 0f);
                beam.type = LightType.Spot;
                beam.spotAngle = 74f;
                beam.innerSpotAngle = 30f;
                beam.range = range * 1.4f;
                beam.intensity = power * 2.4f;
                beam.color = new Color(.93f, .96f, 1f);
                // Only the player's: two shadows sweeping ahead read well, twenty would cost too much.
                beam.shadows = beams == 2 ? LightShadows.Soft : LightShadows.None;
                beam.shadowNearPlane = .3f;
                beam.cullingMask = ~(1 << PlayerCarBuilder.DebrisLayer);
                parts.Add(beam.gameObject);
            }
            Material white = Palette.Additive("HeadGlow", new Color(1.6f, 1.7f, 1.9f, .42f), Palette.SoftPuff()), red = Palette.Additive("TailGlow", new Color(1.2f, .05f, .03f, .28f), Palette.SoftPuff());
            foreach (float side in new[] { -1f, 1f })
            {
                parts.Add(Glow(car.transform, "HeadGlow", new Vector3(side * front.x, front.y, front.z + .04f), 0f, .55f, white));
                parts.Add(Glow(car.transform, "TailGlow", new Vector3(side * back.x, back.y, back.z - .10f), 180f, .5f, red));
            }
            var lights = car.AddComponent<NightLights>();
            Wiring.Set(lights, "parts", parts.ToArray());
            if (driver) Wiring.Set(lights, "car", driver);
        }

        /// <summary>The dark patch on the road underneath. Day and night.</summary>
        public static void AddGroundShadow(GameObject car, float width, float length)
        {
            var size = new Vector3(width + .75f, length + .75f, .5f);
            GameObject patch = Wiring.Shape(PrimitiveType.Quad, "GroundShadow", car.transform, Vector3.up * .03f, new Vector3(size.x, size.y, 1f), Palette.Load("GroundShadow", "Slamway/ContactShadow"), new Vector3(90f, 0f, 0f));
            patch.layer = LiveReflections.HiddenLayer;
            var look = patch.GetComponent<MeshRenderer>();
            look.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            look.receiveShadows = false;
            var shadow = car.AddComponent<GroundShadow>();
            Wiring.Set(shadow, "patch", look);
            Wiring.Set(shadow, "ground", (LayerMask)(1 << PlayerCarBuilder.RoadLayer));
            var s = new UnityEditor.SerializedObject(shadow);
            s.FindProperty("size").vector3Value = size;
            s.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Bright flashes a rival uses as a warning, day and night.</summary>
        public static void AddSignals(GameObject car, RivalDriver mind)
        {
            Material white = Palette.Additive("HeadFlash", new Color(5f, 5.2f, 5.6f, .9f), Palette.SoftPuff()), red = Palette.Additive("BrakeFlare", new Color(6f, .15f, .08f, .9f), Palette.SoftPuff());
            var flashes = new List<Object>(); var brakes = new List<Object>();
            foreach (float side in new[] { -1f, 1f })
            {
                flashes.Add(Glow(car.transform, "HeadFlash", new Vector3(side * .66f, .62f, 2.2f), 0f, 1.1f, white));
                brakes.Add(Glow(car.transform, "BrakeFlare", new Vector3(side * .66f, .74f, -2.3f), 180f, .95f, red));
            }
            foreach (Object o in flashes) ((GameObject)o).SetActive(false);
            foreach (Object o in brakes) ((GameObject)o).SetActive(false);
            var signals = car.AddComponent<RivalSignals>();
            Wiring.Set(signals, "mind", mind);
            Wiring.Set(signals, "car", car.GetComponent<CarController>());
            Wiring.Set(signals, "flashes", flashes.ToArray());
            Wiring.Set(signals, "brakes", brakes.ToArray());
        }

        static GameObject Glow(Transform car, string name, Vector3 at, float turn, float size, Material material)
        {
            // A quad faces -z, so half a turn points it forwards.
            GameObject glow = Wiring.Shape(PrimitiveType.Quad, name, car, at, Vector3.one * size, material, new Vector3(0f, 180f + turn, 0f));
            var look = glow.GetComponent<MeshRenderer>();
            look.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            look.receiveShadows = false;
            return glow;
        }
    }
}
