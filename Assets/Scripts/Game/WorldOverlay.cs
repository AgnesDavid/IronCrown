using IronCrown.Sim;
using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 世界空间的表现层：地面选中光环。
    ///
    /// 血条和数值已经搬到屏幕空间的 UnitLabels 去了（那里文字永远清晰、大小不随缩放变化）。
    /// 这里只留脚下的光环 —— 它是"贴着地面"的东西，放世界空间才自然。
    /// </summary>
    public sealed class WorldOverlay : MonoBehaviour
    {
        private int _capacity = 512;

        private Mesh _quad;
        private Material _ringMat;
        private MaterialPropertyBlock _block;

        private Matrix4x4[] _ringM;
        private Vector4[] _ringC;

        private Camera _cam;
        private bool _ready;

        public void Init(Camera cam)
        {
            _cam = cam;
            _block = new MaterialPropertyBlock();
            _capacity = Mathf.Clamp(SimTuning.UiSelectionRingCap, 64, 2048);
            _ringM = new Matrix4x4[_capacity];
            _ringC = new Vector4[_capacity];

            _quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            if (_quad == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Quad);
                _quad = tmp.GetComponent<MeshFilter>().sharedMesh;
                Destroy(tmp);
            }

            var shader = Shader.Find("IronCrown/Overlay");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                Debug.LogWarning("[IronCrown] 找不到 IronCrown/Overlay 着色器，选中光环关闭。");
                return;
            }

            _ringMat = new Material(shader) { name = "Overlay.Ring" };
            _ringMat.SetFloat("_Ring", 1f);

            _ready = true;
        }

        public void Draw(World world, SelectionSystem selection)
        {
            if (!_ready || _cam == null) return;

            int ringCount = 0;

            for (int i = 0; i < world.Units.Count && ringCount < _capacity; i++)
            {
                var u = world.Units[i];
                if (!u.Alive) continue;
                if (selection == null || !selection.IsSelected(u.Id)) continue;

                // 屏幕外的不画：框选一支大部队时一半在镜头外，省下来的就是实打实的 draw call
                if (!OnScreen(u.X, u.Z)) continue;

                _ringM[ringCount] = Matrix4x4.TRS(
                    new Vector3(u.X, 0.04f, u.Z),
                    Quaternion.Euler(90f, 0f, 0f),
                    new Vector3(2.0f, 2.0f, 1f));
                _ringC[ringCount] = new Vector4(0.4f, 1f, 0.55f, 0.85f);
                ringCount++;
            }

            DrawBatch(_ringMat, _ringM, _ringC, ringCount);
        }

        /// <summary>粗略的视口测试（留 5% 余量，避免贴边的光环突然消失）。</summary>
        private bool OnScreen(float x, float z)
        {
            if (_cam == null) return true;
            Vector3 vp = _cam.WorldToViewportPoint(new Vector3(x, 0.04f, z));
            return vp.z > 0f && vp.x > -0.05f && vp.x < 1.05f && vp.y > -0.05f && vp.y < 1.05f;
        }

        private void DrawBatch(Material mat, Matrix4x4[] matrices, Vector4[] colors, int count)
        {
            if (count <= 0 || mat == null) return;

            for (int i = 0; i < count; i++)
            {
                _block.SetVector("_Color", colors[i]);
                RenderStats.AddMesh();
                Graphics.DrawMesh(_quad, matrices[i], mat, 0, _cam, 0, _block);
            }
        }
    }
}
