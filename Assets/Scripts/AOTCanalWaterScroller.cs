using UnityEngine;

namespace AOT.Shiganshina
{
    /// <summary>
    /// Gentle scrolling animation for the East Canal water surface.
    /// Kept in its own file so Unity can serialize the MonoBehaviour reliably in scenes and builds.
    /// </summary>
    public class AOTCanalWaterScroller : MonoBehaviour
    {
        public Vector2 scrollSpeed = new Vector2(0.015f, 0.085f);
        private Material _mat;
        private Vector2 _offset;

        private void Awake()
        {
            var r = GetComponent<Renderer>();
            if (r != null) _mat = r.material;
        }

        private void Update()
        {
            if (_mat == null || !_mat.HasProperty("_BaseMap")) return;
            _offset += scrollSpeed * Time.deltaTime;
            _mat.SetTextureOffset("_BaseMap", _offset);
        }
    }
}
