using UnityEngine;

namespace Slamway
{
    /// <summary>Keeps the dark patch on the road under a vehicle, fading as it leaves the ground.</summary>
    [DefaultExecutionOrder(50)]
    public class GroundShadow : MonoBehaviour
    {
        static readonly int StrengthId = Shader.PropertyToID("_Strength"), SizeId = Shader.PropertyToID("_Size");

        [SerializeField] MeshRenderer patch;
        [SerializeField] LayerMask ground;
        [SerializeField] float strength = 0.82f, fadeHeight = 2.5f;
        [Tooltip("Width, length and softness of the edge, metres.")]
        [SerializeField] Vector3 size = new Vector3(2.8f, 5.4f, 0.55f);

        MaterialPropertyBlock block;

        /// <summary>How dark the patch is now, 0 to 1.</summary>
        public float Darkness { get; private set; }

        void Awake() => block = new MaterialPropertyBlock();

        void LateUpdate()
        {
            Vector3 from = transform.position + Vector3.up;
            Vector3 flat = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            bool hit = Physics.Raycast(from, Vector3.down, out RaycastHit under, fadeHeight + 1f, ground, QueryTriggerInteraction.Ignore);
            Darkness = hit && flat.sqrMagnitude > 0.01f ? strength * Mathf.Clamp01(1f - Mathf.Max(0f, under.distance - 1.1f) / fadeHeight) : 0f;
            patch.enabled = Darkness > 0.01f;
            if (!patch.enabled) return;
            Vector3 along = Vector3.ProjectOnPlane(flat, under.normal);
            // A quad faces -z, so it looks down and its top points forwards.
            patch.transform.SetPositionAndRotation(under.point + under.normal * 0.025f, Quaternion.LookRotation(-under.normal, along));
            block.SetFloat(StrengthId, Darkness);
            block.SetVector(SizeId, size);
            patch.SetPropertyBlock(block);
        }
    }
}
