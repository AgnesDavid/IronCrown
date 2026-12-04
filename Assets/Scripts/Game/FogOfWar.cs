using IronCrown.Sim;
using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 战争迷雾的渲染：把 Sim 的可见/已探索格子写进一张 96×96 的纹理，
    /// 再用一个平铺在地面上的 quad 盖住地图。可见处 alpha=0，已探索处半暗，未探索全黑。
    /// 这样整张地图只需要 1 个 draw call，比逐格画方块便宜几个数量级。
    /// </summary>
    public sealed class FogOfWar : MonoBehaviour
    {
        public bool flipY;

        private World _world;
        private Texture2D _tex;
        private Color32[] _pixels;
        private Material _mat;
        private MeshRenderer _renderer;
        private float _timer;

        /// <summary>设置里关掉迷雾时只关渲染；逻辑上的可见/已探索仍然照常算（AI 和单位视野依赖它）。</summary>
        public void SetVisible(bool visible)
        {
            if (_renderer != null) _renderer.enabled = visible;
        }

        /// <summary>迷雾现在是不是真的在画（诊断用）。</summary>
        public bool Visible { get { return _renderer != null && _renderer.enabled; } }

        public void Init(World world)
        {
            _world = world;

            int size = world.Map.Size;
            _tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            _tex.filterMode = FilterMode.Bilinear;
            _tex.wrapMode = TextureWrapMode.Clamp;
            _pixels = new Color32[size * size];

            var shader = Shader.Find("IronCrown/Fog");
            if (shader == null)
            {
                Debug.LogWarning("[IronCrown] 找不到 IronCrown/Fog 着色器，迷雾关闭。");
                enabled = false;
                return;
            }

            _mat = new Material(shader);
            _mat.mainTexture = _tex;

            var quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            if (quad == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad = tmp.GetComponent<MeshFilter>().sharedMesh;
                Destroy(tmp);
            }

            var go = new GameObject("Fog");
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(0f, 0.35f, 0f);
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = new Vector3(size, size, 1f);

            go.AddComponent<MeshFilter>().sharedMesh = quad;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _mat;
            _renderer = mr;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            Refresh();
        }

        private void Update()
        {
            if (_world == null || _tex == null) return;
            _timer -= Time.unscaledDeltaTime;
            if (_timer > 0f) return;
            _timer = 0.2f;
            Refresh();
        }

        /// <summary>重开一局后重新绑定。</summary>
        public void Rebind(World world)
        {
            _world = world;
            Refresh();
        }

        private void Refresh()
        {
            int size = _world.Map.Size;
            for (int y = 0; y < size; y++)
            {
                int srcRow = flipY ? (size - 1 - y) : y;
                int rowBase = y * size;
                int srcBase = srcRow * size;
                for (int x = 0; x < size; x++)
                {
                    bool visible = _world.VisibleCells[srcBase + x];
                    bool explored = _world.ExploredCells[srcBase + x];

                    Color32 c;
                    if (visible) c = new Color32(0, 0, 0, 0);
                    else if (explored) c = new Color32(4, 6, 10, 120);
                    else c = new Color32(2, 3, 6, 235);

                    _pixels[rowBase + x] = c;
                }
            }
            _tex.SetPixels32(_pixels);
            _tex.Apply(false);
        }
    }
}
