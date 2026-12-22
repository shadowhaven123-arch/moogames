using UnityEngine;
using UnityEngine.UI;

namespace Slamway
{
    /// <summary>Lights the chosen map tab and swaps the sun for the moon.</summary>
    public class MenuDressing : MonoBehaviour
    {
        [SerializeField] Image[] tabs;
        [SerializeField] Image time;
        [SerializeField] Sprite tabOn, tabOff, day, night;

        void LateUpdate()
        {
            for (int i = 0; i < tabs.Length; i++) Put(tabs[i], i == GameChoice.Map ? tabOn : tabOff);
            Put(time, GameChoice.Night ? night : day);
        }

        static void Put(Image image, Sprite sprite) { if (image.sprite != sprite) image.sprite = sprite; }
    }
}
