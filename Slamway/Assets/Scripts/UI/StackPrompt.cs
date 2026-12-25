using UnityEngine;
using UnityEngine.UI;

namespace Slamway
{
    /// <summary>One short line saying the chimney can be dropped, and then which way to go.</summary>
    public class StackPrompt : MonoBehaviour
    {
        [SerializeField] Text text;
        [SerializeField] Color ready = new Color(1f, .62f, .2f), warn = new Color(1f, .25f, .2f);

        float left;
        bool held;

        void Awake() => text.enabled = false;

        /// <summary>Shows for as long as it is called each frame.</summary>
        public void Offer(string words) { if (left <= 0f) Put(words, ready); held = true; }
        public void Shout(string words, float seconds) { Put(words, warn); left = seconds; }

        void Put(string words, Color colour)
        {
            if (text.text != words) text.text = words;
            text.color = colour;
            text.enabled = true;
        }

        void LateUpdate()
        {
            if (left > 0f) left -= Time.deltaTime;
            if (left <= 0f && !held) { text.enabled = false; return; }
            held = false;
            text.transform.localScale = Vector3.one * (1f + .04f * Mathf.Sin(Time.time * 14f));
        }
    }
}
