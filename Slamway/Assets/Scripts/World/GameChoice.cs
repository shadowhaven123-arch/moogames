using UnityEngine;

namespace Slamway
{
    /// <summary>What the player picked in the menu. Survives loading a scene.</summary>
    public static class GameChoice
    {
        public const string MenuScene = "MainMenu";
        public static bool Night;
        public static int Map;
        /// <summary>No laps: take down as many rivals as possible before running out of crashes.</summary>
        public static bool RoadRage;

        /// <summary>Most takedowns in one Road Rage on this map.</summary>
        public static int BestRage(string scene) => PlayerPrefs.GetInt("RoadRageBest." + scene, 0);
        public static void SaveRage(string scene, int takedowns) => PlayerPrefs.SetInt("RoadRageBest." + scene, takedowns);
    }
}
