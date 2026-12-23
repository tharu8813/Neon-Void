using UnityEngine;

namespace NeonVoid.Presentation
{
    /// <summary>Destroys a runtime material together with the object it was made for.</summary>
    [DisallowMultipleComponent]
    public sealed class OwnedMaterial : MonoBehaviour
    {
        private Material _material;
        public void Own(Material material) => _material = material;
        private void OnDestroy() { if (_material != null) Destroy(_material); }
    }
}
