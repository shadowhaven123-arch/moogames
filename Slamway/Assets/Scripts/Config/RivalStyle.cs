using System;
using UnityEngine;

namespace Slamway
{
    /// <summary>What makes one rival drive differently from the next.</summary>
    [Serializable]
    public class RivalStyle
    {
        public string name = "Rival";
        [Tooltip("How often they pick fights, next to a normal rival.")]
        public float fights = 1f;
        [Tooltip("How much they like each move: side slam, rear shunt, wall squeeze, brake check.")]
        public Vector4 moves = Vector4.one;
        [Tooltip("How much they prefer hitting the player.")]
        public float playerBias = 1f;
        [Tooltip("How far they roam up and down the pack, metres, and how long that takes, seconds.")]
        public float roam = 50f, roamSeconds = 30f;
        [Tooltip("How much they dislike oncoming lanes, and how often they go there on purpose, times a minute.")]
        public float oncomingCost = 70f, dares = 0f;
        [Tooltip("How full the boost bar gets before they spend it, 0 to 1.")]
        public float boostAt = 0.7f;
        [Tooltip("Slips a minute: running wide, dozing behind traffic or lifting off.")]
        public float mistakes = 1f;
        [Tooltip("How slowly they forgive. 3 is three times as slow.")]
        public float memory = 1f;
    }
}
