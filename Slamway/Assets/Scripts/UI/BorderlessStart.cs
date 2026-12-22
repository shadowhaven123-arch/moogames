using UnityEngine;

namespace Slamway
{
    /// <summary>
    /// Always starts borderless and filling the screen, even for players whose computer remembers a window from an
    /// older version. Alt+Enter still switches to a window and back.
    /// </summary>
    static class BorderlessStart
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        static void Fill()
        {
            // Test builds and automated runs stay in their own small window.
            if (Application.isEditor || Application.isBatchMode || Debug.isDebugBuild) return;
            DisplayInfo screen = Screen.mainWindowDisplayInfo;
            int width = screen.width > 0 ? screen.width : Display.main.systemWidth, height = screen.height > 0 ? screen.height : Display.main.systemHeight;
            Screen.SetResolution(width, height, FullScreenMode.FullScreenWindow);
        }
    }
}
