using UnityEngine;

namespace Slamway.EditorTools
{
    /// <summary>Holds one map's generated meshes. Saved as binary, because as text they would be enormous.</summary>
    [PreferBinarySerialization]
    public class MeshStore : ScriptableObject { }
}
