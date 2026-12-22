using System;
using UnityEngine;

namespace Slamway
{
    /// <summary>One complete lighting set-up: sun or moon, sky, haze and exposure.</summary>
    [Serializable]
    public class LightLook
    {
        public Color sunColour = Color.white;
        public float sunPower = 2.5f, shadowStrength = 1f;
        [Tooltip("Height above the horizon, then compass turn, in degrees.")]
        public Vector2 sunAngles = new Vector2(40f, 130f);
        public Color zenith, horizon, cloudLight, cloudShade;
        [Range(0f, 1f)] public float clouds, stars;
        public Color ambientSky, ambientSide, ambientGround;
        public float fogDensity = .001f, exposure;
        [Tooltip("Street lamps, windows, signs and headlights on.")]
        public bool lit;
        public bool wet;
    }
}
