using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 运行时代码画的小图标（不引资源、不依赖字体）。
    ///
    /// 为什么不用字符：UI 字体是子集化的楷体 SDF，**连 ▼ / ▲ / ▾ 都没有字形**
    /// （`UiLayoutCheck` 的 [字形] 一栏会把这件事打出来）。用字形画三角，
    /// 一旦字体缺字就是一个方框，而且换字体又会再坏一次；用 Image + 程序生成的 Sprite
    /// 则永远是清晰的实心三角，缩放也不糊。
    /// </summary>
    public static class UiIcons
    {
        private static Sprite _triangleDown;
        private static Sprite _disc;
        private static Sprite _ring;
        private static Sprite _northArrow;

        /// <summary>向下的实心三角（展开标记）。32×32 纹理，边缘 1px 抗锯齿。</summary>
        public static Sprite TriangleDown
        {
            get
            {
                if (_triangleDown != null) return _triangleDown;

                const int size = 32;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                tex.name = "IronCrown.TriangleDown";
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;

                float cx = (size - 1) * 0.5f;
                float maxHalf = size * 0.5f - 2f;

                for (int y = 0; y < size; y++)
                {
                    // y 向上：t=0 在顶部（宽边），t=1 在底部（顶点）
                    float t = (size - 1 - y) / (float)(size - 1);
                    float halfW = (1f - t) * maxHalf;

                    for (int x = 0; x < size; x++)
                    {
                        float d = halfW - Mathf.Abs(x - cx);
                        float a = Mathf.Clamp01(d + 0.5f);
                        tex.SetPixel(x, y, UiTheme.A(Color.white, a));
                    }
                }

                tex.Apply();
                _triangleDown = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f),
                    100f, 0, SpriteMeshType.FullRect);
                _triangleDown.name = "IronCrown.TriangleDown";
                return _triangleDown;
            }
        }

        /// <summary>圆盘（小地图旋转时的圆形遮罩）。128×128，抗锯齿边缘。</summary>
        public static Sprite Disc
        {
            get
            {
                if (_disc != null) return _disc;

                const int size = 128;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                tex.name = "IronCrown.Disc";
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;

                float c = (size - 1) * 0.5f;
                float radius = size * 0.5f - 1.5f;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float d = radius - Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                        float a = Mathf.Clamp01(d + 0.5f);
                        tex.SetPixel(x, y, UiTheme.A(Color.white, a));
                    }
                }

                tex.Apply();
                _disc = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f),
                    100f, 0, SpriteMeshType.FullRect);
                _disc.name = "IronCrown.Disc";
                return _disc;
            }
        }

        /// <summary>空心光圈（地图编辑器选中效果，对战选区同款）。128×128。</summary>
        public static Sprite Ring
        {
            get
            {
                if (_ring != null) return _ring;

                const int size = 128;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                tex.name = "IronCrown.Ring";
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;

                float c = (size - 1) * 0.5f;
                float outer = size * 0.5f - 1.5f;
                float inner = outer - 7f;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dist = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                        float a = Mathf.Clamp01(dist - inner + 0.5f)
                                * Mathf.Clamp01(outer - dist + 0.5f);
                        tex.SetPixel(x, y, UiTheme.A(Color.white, a));
                    }
                }

                tex.Apply();
                _ring = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f),
                    100f, 0, SpriteMeshType.FullRect);
                _ring.name = "IronCrown.Ring";
                return _ring;
            }
        }

        /// <summary>
        /// 地图北向指针（不是文字“北”）：尖头 + 细柄，默认指向上方。
        /// 64×64，放在小地图边缘时按相机旋转角度转。
        /// </summary>
        public static Sprite NorthArrow
        {
            get
            {
                if (_northArrow != null) return _northArrow;

                const int size = 64;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                tex.name = "IronCrown.NorthArrow";
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;

                // 尖头三角：顶点(32,60)、两翼(52,28)/(12,28)；下方是 6 px 宽的竖直柄。
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        bool inHead = y >= 28 && y <= 60
                                      && Mathf.Abs(x - 32) <= (60 - y) * 0.62f;
                        bool inStem = y >= 6 && y <= 30 && Mathf.Abs(x - 32) <= 3.2f;
                        tex.SetPixel(x, y, UiTheme.A(Color.white, inHead || inStem ? 1f : 0f));
                    }
                }

                tex.Apply();
                _northArrow = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f),
                    100f, 0, SpriteMeshType.FullRect);
                _northArrow.name = "IronCrown.NorthArrow";
                return _northArrow;
            }
        }
    }
}
