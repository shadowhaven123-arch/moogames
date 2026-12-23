using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;

namespace Slamway.EditorTools
{
    /// <summary>
    /// Makes Assets/Audio/Game.mixer: Effects (muffling, echo, limiter), Music (muffling) and Clean (nothing at all).
    /// Unity has no public way to build a mixer from code, so this reaches into the editor's own.
    /// </summary>
    public static class MixerBuilder
    {
        const string Path = "Assets/Audio/Game.mixer";
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        public static AudioMixer Mixer()
        {
            var made = AssetDatabase.LoadAssetAtPath<AudioMixer>(Path);
            if (made) return made;
            try { return Make(); }
            catch { AssetDatabase.DeleteAsset(Path); throw; } // never leave half a mixer behind
        }

        public static AudioMixerGroup Group(string name)
        {
            foreach (AudioMixerGroup group in Mixer().FindMatchingGroups(string.Empty)) if (group.name == name) return group;
            throw new Exception("No mixer group " + name);
        }

        static Type Find(string name) => typeof(EditorWindow).Assembly.GetType("UnityEditor.Audio." + name, true);

        static object Call(object on, string method, params object[] with)
        {
            foreach (MethodInfo m in on.GetType().GetMethods(Any))
                if (m.Name == method && m.GetParameters().Length == with.Length) return m.Invoke(on, with);
            throw new MissingMethodException(on.GetType().Name, method);
        }

        static AudioMixer Make()
        {
            Type controllers = Find("AudioMixerController");
            object mixer = controllers.GetMethod("CreateMixerControllerAtPath", Any).Invoke(null, new object[] { Path });
            object master = controllers.GetProperty("masterGroup", Any).GetValue(mixer);
            object snapshot = controllers.GetProperty("TargetSnapshot", Any).GetValue(mixer);

            object Add(string name)
            {
                object group = Call(mixer, "CreateNewGroup", name, false);
                Call(mixer, "AddChildToParent", group, master);
                return group;
            }
            object Effect(object group, string kind, int place, params (string, float)[] values)
            {
                object effect = Activator.CreateInstance(Find("AudioMixerEffectController"), Any, null, new object[] { kind }, null);
                AssetDatabase.AddObjectToAsset((Object)effect, Path);
                Call(effect, "PreallocateGUIDs");
                Call(group, "InsertEffect", effect, place);
                foreach ((string name, float value) in values) Call(effect, "SetValueForParameter", mixer, snapshot, name, value);
                return effect;
            }
            void Expose(object group, object effect, string parameter, string name)
            {
                object guid = Call(effect, "GetGUIDForParameter", parameter);
                object path = Activator.CreateInstance(Find("AudioEffectParameterPath"), Any, null, new[] { group, effect, guid }, null);
                Call(mixer, "AddExposedParameter", path);
                PropertyInfo property = controllers.GetProperty("exposedParameters", Any);
                var list = (Array)property.GetValue(mixer);
                for (int i = 0; i < list.Length; i++)
                {
                    object item = list.GetValue(i);
                    if (!item.GetType().GetField("guid", Any).GetValue(item).Equals(guid)) continue;
                    item.GetType().GetField("name", Any).SetValue(item, name);
                    list.SetValue(item, i);
                }
                property.SetValue(mixer, list);
            }

            object effects = Add("Effects"), music = Add("Music");
            Add("Clean");
            // Echo as measured in the recorded underpass: about a second and a half, darker as it fades.
            object echo = Effect(effects, "SFX Reverb", 1, ("Dry Level", 0f), ("Room", -6000f), ("Room HF", -900f), ("Decay Time", 1.6f), ("Decay HF Ratio", .55f),
                ("Reflections", -300f), ("Reflect Delay", .012f), ("Reverb", 200f), ("Reverb Delay", .02f), ("Diffusion", 85f), ("Density", 100f));
            object dull = Effect(effects, "Lowpass Simple", 2, ("Cutoff freq", SpaceAudio.Open));
            Effect(effects, "Compressor", 3, ("Threshold", -7f), ("Attack", 4f), ("Release", 90f), ("Make up gain", 0f));
            object dullMusic = Effect(music, "Lowpass Simple", 1, ("Cutoff freq", SpaceAudio.Open));
            Expose(effects, echo, "Room", "Echo");
            Expose(effects, dull, "Cutoff freq", "EffectsCutoff");
            Expose(music, dullMusic, "Cutoff freq", "MusicCutoff");
            EditorUtility.SetDirty((Object)mixer);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(Path);
            Debug.Log("[Slamway] Made " + Path);
            return AssetDatabase.LoadAssetAtPath<AudioMixer>(Path);
        }
    }
}
