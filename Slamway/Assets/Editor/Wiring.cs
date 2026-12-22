using UnityEditor;
using UnityEngine;

namespace Slamway.EditorTools
{
    /// <summary>Sets private serialized fields by name, and fails loudly if a field was renamed.</summary>
    public static class Wiring
    {
        public static void Set(Object target, string field, object value)
        {
            var serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(field);
            if (property == null) throw new System.Exception(target.GetType().Name + " has no field " + field);
            if (value is Object[] list)
            {
                property.arraySize = list.Length;
                for (int i = 0; i < list.Length; i++) property.GetArrayElementAtIndex(i).objectReferenceValue = list[i];
            }
            else if (value is LayerMask mask) property.intValue = mask.value;
            else if (value is float number) property.floatValue = number;
            else if (value is int whole) property.intValue = whole;
            else if (value is bool on) property.boolValue = on;
            else if (value is string text) property.stringValue = text;
            else property.objectReferenceValue = (Object)value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        public static T TuningAsset<T>(string path) where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset) return asset; // never overwrite hand tuning
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        public static void Layer(int index, string name)
        {
            var tags = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            tags.FindProperty("layers").GetArrayElementAtIndex(index).stringValue = name;
            tags.ApplyModifiedPropertiesWithoutUndo();
        }

        public static GameObject Shape(PrimitiveType type, string name, Transform parent, Vector3 position,
            Vector3 scale, Material material, Vector3 euler = default)
        {
            GameObject shape = GameObject.CreatePrimitive(type);
            shape.name = name;
            Object.DestroyImmediate(shape.GetComponent<Collider>());
            shape.transform.SetParent(parent, false);
            shape.transform.localPosition = position;
            shape.transform.localRotation = Quaternion.Euler(euler);
            shape.transform.localScale = scale;
            shape.GetComponent<MeshRenderer>().sharedMaterial = material;
            return shape;
        }
    }
}
