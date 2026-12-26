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
        private Transform _quad;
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
            Reallocate(size);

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
            // 迷雾平面要高于地形起伏（山抬到 0.9，见 BattleBootstrap.TerrainHeight），
            // 否则山会从迷雾里"戳出来"——未探索的山峰能看见，等于免费侦察。
            go.transform.position = new Vector3(0f, 1.2f, 0f);
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = new Vector3(size, size, 1f);
            _quad = go.transform;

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
            long perf = PerfAudit.Start();
            UpdateBody();
            PerfAudit.Add(PerfAudit.Fog, perf);
        }

        private void UpdateBody()
        {
            if (_world == null || _tex == null) return;
            _timer -= Time.unscaledDeltaTime;
            if (_timer > 0f) return;
            _timer = 0.2f;
            Refresh();
        }

        /// <summary>
        /// 重开一局后重新绑定。
        ///
        /// **必须按新地图尺寸重来**：开局时的世界是固定的 96×96（BattleBootstrap.mapSize），
        /// 而点「开始游戏」会按设置重建（64/96/128 或编辑器存的自定义图）。
        /// 以前这里只换 `_world` 不换贴图，128 的地图会在 Refresh 里写到 96×96 的数组外面
        /// → IndexOutOfRangeException → 异常打断按钮回调，启动页永远关不掉（2026-12-04 实测）。
        /// Minimap 早就这么做了（`if (_tex.width == size) return;`），这里漏了同一道闸。
        /// </summary>
        public void Rebind(World world)
        {
            _world = world;
            if (_world == null) return;

            int size = _world.Map.Size;
            if (_tex == null || _tex.width != size) Reallocate(size);
            Refresh();
        }

        /// <summary>按地图边长重建贴图、像素缓冲和迷雾平面；材质/平面还没建好时只建数组。</summary>
        private void Reallocate(int size)
        {
            _tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            _tex.filterMode = FilterMode.Bilinear;
            _tex.wrapMode = TextureWrapMode.Clamp;
            _pixels = new Color32[size * size];

            if (_mat != null) _mat.mainTexture = _tex;
            if (_quad != null) _quad.localScale = new Vector3(size, size, 1f);
        }

        /// <summary>当前迷雾贴图边长（0 = 还没建）。换图自检用。</summary>
        public int TextureSize { get { return _tex != null ? _tex.width : 0; } }

        /// <summary>迷雾平面覆盖的世界边长（0 = 没有平面，比如缺 shader）。换图自检用。</summary>
        public float QuadExtent { get { return _quad != null ? _quad.localScale.x : 0f; } }

        private void Refresh()
        {
            if (_world == null || _tex == null || _pixels == null) return;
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
