using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Slamway.EditorTools
{
    public static class WindowsBuild
    {
        [MenuItem("Slamway/Build Windows Game")]
        public static void Build()
        {
            BuildReport report = BuildPipeline.BuildPlayer(EditorBuildSettings.scenes, "Builds/Windows/Slamway.exe",
                BuildTarget.StandaloneWindows64, BuildOptions.None);
            Directory.CreateDirectory("Builds/Windows/DJ");
            File.WriteAllText("Builds/Windows/DJ/READ ME.txt", "Put your DJ recordings in this folder: .wav, .mp3 or .ogg, any names, as many as you like.\r\n"
                + "One plays at the start of each race. Every clip gets a turn before any repeats.\r\n"
                + "There is no need to rebuild the game. Windows Sound Recorder saves .m4a unless you pick WAV or MP3 in its settings.\r\n");
            Directory.CreateDirectory("Builds/Windows/Music/Menu");
            File.WriteAllText("Builds/Windows/Music/READ ME.txt", "Songs in this folder replace the built-in ones: .wav, .mp3 or .ogg, any names, as many as you like.\r\n"
                + "They play in a random order in the menu and in races, and none repeats until all have played.\r\n"
                + "Songs in the Menu folder only play in the menu. Take every song out to get the built-in ones back.\r\n");
            Debug.Log("[Slamway] Build " + report.summary.result + ", errors " + report.summary.totalErrors);
            if (report.summary.result != BuildResult.Succeeded) throw new System.Exception("Build failed");
        }
    }
}
