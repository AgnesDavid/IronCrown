using IronCrown.Sim;
using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 兵的外观档位（2026-12-13 删掉「模型」档，只剩三档）。
    ///
    /// **为什么需要它**：单位一直是"一个胶囊 / 一个立方体 + 手上一个方块"，
    /// 四个步兵兵种形状完全一样，只靠明度深浅区分 —— 在 60 人口的混战里分不清兵种。
    /// 所以给三档，玩家自己在设置里选：
    ///   · <see cref="Simple"/> 极简：每个兵一个几何体，和以前一模一样（最省，人多时最稳）；
    ///   · <see cref="Detailed"/> 精细：每个兵种换用不同基础体 + 一个标志物部件
    ///     （农民圆草帽、步兵盾牌、弓兵箭袋、长枪兵圆枪杆、骑兵马背上的骑手），
    ///     建筑也从"一种方块"变成"每种一个轮廓"；
    ///   · <see cref="Hd"/> 高清：每个兵一个 Prefab + Animator，不在数量和距离上裁剪（见 HdUnits）。
    ///
    /// **「模型」档（Kenney 的 72 面方块人）已删除**：它比极简档还丑（一整块紫红色方块），
    /// 又比精细档多一层贴图开销，玩家反馈"这个都很丑"。当初的代码和资源一并删了。
    ///
    /// 前两档都走 `DrawMeshInstanced`：精细档的代价只是多几个批次，不是"每个兵一个 draw call"。
    /// </summary>
    public static class RenderStyle
    {
        public const int Simple = 0;
        public const int Detailed = 1;
        /// <summary>高清档：KayKit 蒙皮模型（2026-12-13；万兵渲染待做）。</summary>
        public const int Hd = 2;

        public static readonly string[] Names = { "极简", "精细", "高清" };

        public static readonly string[] Hints =
        {
            "（一个兵一个几何体，最省）",
            "（多部件剪影，兵种一眼分得清）",
            "（写实模型 + 动画；全部可见单位）",
        };

        public static int Clamp(int style)
        {
            return Mathf.Clamp(style, 0, Names.Length - 1);
        }

        /// <summary>
        /// 旧存档迁移：删掉「模型」档之前，下标是 0 极简 / 1 精细 / **2 模型** / 3 高清。
        /// 2026-12-15：迁移必须**只做一次**（GameSettings 用 Schema 标记）。
        /// 旧 2 和新 2（高清）在存档里无法区分；因为当前版本写出的 2 就是高清，
        /// 这里保留 2，不能把玩家刚选的高清每次启动都降成精细。
        /// 旧 3（高清）仍然按旧含义迁到 2。
        /// </summary>
        public static int MigrateLegacy(int saved)
        {
            if (saved >= Hd + 1) return Hd;   // 旧 3（高清）→ 2
            return Mathf.Clamp(saved, 0, Hd); // 0/1 不变；2 保留（旧模型 → 高清是历史歧义）
        }
    }

    /// <summary>
    /// 建筑外观档：0/1 = 内置几何体（极简/精细），2 = Kenney 模块拼出来的模型，
    /// 3 = 同一套模型再加一圈垛口 / 角柱（"石砌堡垒"）。
    /// 和兵的 <see cref="RenderStyle"/> 分开，可以各自选。
    /// </summary>
    public static class BuildingStyle
    {
        public const int Simple = 0;
        public const int Detailed = 1;
        public const int Model = 2;
        public const int Fortified = 3;
        /// <summary>高清建筑档：0 A.D. / FingerEmpire 的写实建筑（2026-12-13）。</summary>
        public const int Hd = 4;

        /// <summary>
        /// 设置里只留三档（2026-12-13 玩家要求）：纯方块 / 写实模型+垛口 / 高清。
        /// `GameSettings.BuildStyle` 存的是**菜单下标**（0..2），不是上面这些枚举值 ——
        /// 这样以后再删一档，存档只需要迁移一次。
        /// </summary>
        public static readonly int[] Menu = { Simple, Fortified, Hd };

        public static int FromMenu(int index)
        {
            return Menu[Mathf.Clamp(index, 0, Menu.Length - 1)];
        }

        /// <summary>
        /// 旧存档迁移：0 自动 / 1 纯方块 / 2 带屋顶 / 3 写实模型 / 4 写实+垛口 / 5 高清。
        /// 迁移只允许做一次（GameSettings 的 Schema）。0..2 与当前菜单下标重合，
        /// 其中 2 已经是"高清"——保留它，否则玩家选的高清每次启动都会退回"写实模型+垛口"。
        /// 3/4/5 这些不可能出现在新菜单里的值才继续按旧含义迁移。
        /// </summary>
        public static int MigrateLegacyMenu(int oldStyle)
        {
            if (oldStyle >= 5) return 2;          // 旧 5（高清）
            if (oldStyle == 4) return 1;          // 旧 4（写实+垛口）
            if (oldStyle == 3) return 1;          // 旧 3（写实模型）
            return Mathf.Clamp(oldStyle, 0, 2);   // 0/1 不变；2 保留（新存档里的高清）
        }

        public static int Clamp(int style) { return Mathf.Clamp(style, 0, Hd); }
    }

    /// <summary>
    /// 引擎内置的四种基础网格。不引资源，打包不会丢。
    ///
    /// 注意它们**原生高度不一样**：Cube / Sphere 是 1，Capsule / Cylinder 是 2。
    /// 所以下面的缩放表里，圆形网格的 Y 系数都要给一半，否则"圆柱身子的弓兵"会高出一倍。
    /// </summary>
    public sealed class MeshLibrary
    {
        public Mesh Cube;
        public Mesh Capsule;
        public Mesh Cylinder;
        public Mesh Sphere;
    }

    /// <summary>
    /// 一档风格下：每种兵/建筑用哪块网格 + 缩放系数。
    /// 极简档的所有系数都是 (1,1,1)，也就是**和 2026-12-04 之前逐像素一致**。
    /// </summary>
    public sealed class ShapeSet
    {
        /// <summary>兵的身体（下标 = UnitType）。</summary>
        public readonly Mesh[] UnitBody = new Mesh[5];
        public readonly Vector3[] UnitBodyScale = new Vector3[5];
        /// <summary>兵的标志物部件（下标 = UnitType，null = 没有）。</summary>
        public readonly Mesh[] UnitPart = new Mesh[5];
        /// <summary>兵手里的东西（下标 = UnitType，null = 没有）。</summary>
        public readonly Mesh[] UnitEquip = new Mesh[5];
        public readonly Vector3[] UnitEquipScale = new Vector3[5];
        /// <summary>建筑主体（下标 = BuildingType）。</summary>
        public readonly Mesh[] BuildBody = new Mesh[7];
        public readonly Vector3[] BuildBodyScale = new Vector3[7];
        /// <summary>建筑附加件（下标 = BuildingType，null = 没有）。</summary>
        public readonly Mesh[] BuildPart = new Mesh[7];
        /// <summary>资源点：金 / 木 / 石。</summary>
        public readonly Mesh[] Res = new Mesh[3];
        public readonly Vector3[] ResScale = new Vector3[3];

        public int Style;

        /// <summary>建筑外观档（见 <see cref="BuildingStyle"/>），和兵的 Style 分开。</summary>
        public int BuildStyle;

        /// <summary>这一档用不用"部件"（极简档不用，对应批次永远为空）。</summary>
        public bool HasParts { get { return Style == RenderStyle.Detailed; } }

        public static ShapeSet Build(int style, MeshLibrary lib)
        {
            return Build(style, style, lib);
        }

        public static ShapeSet Build(int unitStyle, int buildingStyle, MeshLibrary lib)
        {
            var s = new ShapeSet
            {
                Style = RenderStyle.Clamp(unitStyle),
                BuildStyle = BuildingStyle.Clamp(buildingStyle),
            };
            var one = Vector3.one;
            for (int i = 0; i < 5; i++) { s.UnitBodyScale[i] = one; s.UnitEquipScale[i] = one; }
            for (int i = 0; i < 7; i++) { s.BuildBodyScale[i] = one; }
            for (int i = 0; i < 3; i++) { s.ResScale[i] = one; }

            FillUnits(s, lib);
            FillBuildings(s, lib);
            FillResources(s, lib);
            return s;
        }

        private static void FillUnits(ShapeSet s, MeshLibrary lib)
        {
            // 资源没加载到时全部退回立方体：宁可难看，也不能"什么都不画"
            Mesh cube = lib.Cube != null ? lib.Cube : lib.Capsule;
            Mesh capsule = lib.Capsule != null ? lib.Capsule : cube;
            Mesh cylinder = lib.Cylinder != null ? lib.Cylinder : capsule;

            // 模型档（Kenney 的 72 面方块人）2026-12-13 已删除：比极简还丑，又多一层贴图开销。
            if (s.Style == RenderStyle.Simple)
            {
                for (int i = 0; i < 5; i++)
                {
                    s.UnitBody[i] = i == (int)UnitType.Cavalry ? cube : capsule;
                    s.UnitPart[i] = null;
                    s.UnitEquip[i] = i == (int)UnitType.Cavalry ? null : cube;
                }
                return;
            }

            // ---- 精细：身体先按兵种分开（光这一步就解决了"四个步兵长得一样"）----
            //
            // 缩放系数是**按内置网格的原生高度**折算的（实测：方块 1、圆柱 2、球 2、胶囊 4 ——
            // 胶囊是 4 不是 2，这一点被 `RenderCheck` 量出来过）。规则是：
            // **精细档不改变身高，只改变形状**，所以同一种兵在两档下的世界高度必须对得上
            // （自检会验，误差超过 12% 就报错）。
            s.UnitBody[(int)UnitType.Peasant] = capsule;
            s.UnitBodyScale[(int)UnitType.Peasant] = new Vector3(1.08f, 0.95f, 1.08f);   // 略矮略胖

            s.UnitBody[(int)UnitType.Soldier] = capsule;
            s.UnitBodyScale[(int)UnitType.Soldier] = new Vector3(1.00f, 1.00f, 1.00f);   // 标准

            s.UnitBody[(int)UnitType.Archer] = cylinder;
            s.UnitBodyScale[(int)UnitType.Archer] = new Vector3(0.84f, 1.90f, 0.84f);    // 细高（圆柱原生高 2）

            s.UnitBody[(int)UnitType.Spearman] = capsule;
            s.UnitBodyScale[(int)UnitType.Spearman] = new Vector3(1.00f, 1.08f, 1.00f);   // 略高

            s.UnitBody[(int)UnitType.Cavalry] = cube;
            // 马身：低、长、方（1.8h 高）。骑手是部件，所以整体剪影比步兵高一点。
            // 注意：极简档的骑兵是 1.0h 的一个方块（老代码就这样，方块没乘胶囊那 4 倍高度），
            // 所以**两档的骑兵外形差别最大** —— 这正是"精细档"存在的意义之一。
            s.UnitBodyScale[(int)UnitType.Cavalry] = new Vector3(1.40f, 1.80f, 1.05f);

            // ---- 手里的东西 ----
            s.UnitEquip[(int)UnitType.Peasant] = cylinder;                       // 圆草帽
            s.UnitEquipScale[(int)UnitType.Peasant] = new Vector3(1f, 0.5f, 1f); // 原生高 2 → 压一半
            s.UnitEquip[(int)UnitType.Soldier] = cube;                           // 剑
            s.UnitEquip[(int)UnitType.Archer] = cube;                            // 弓（细长条）
            s.UnitEquip[(int)UnitType.Spearman] = cylinder;                      // 圆形枪杆
            s.UnitEquipScale[(int)UnitType.Spearman] = new Vector3(1f, 0.5f, 1f);
            s.UnitEquip[(int)UnitType.Cavalry] = null;

            // ---- 标志物部件 ----
            s.UnitPart[(int)UnitType.Peasant] = null;      // 草帽已经够了
            s.UnitPart[(int)UnitType.Soldier] = cube;      // 盾
            s.UnitPart[(int)UnitType.Archer] = cylinder;   // 箭袋
            s.UnitPart[(int)UnitType.Spearman] = null;     // 长枪已经够了
            s.UnitPart[(int)UnitType.Cavalry] = capsule;   // 马背上的骑手
        }

        private static void FillBuildings(ShapeSet s, MeshLibrary lib)
        {
            Mesh cube = lib.Cube != null ? lib.Cube : lib.Capsule;
            Mesh capsule = lib.Capsule != null ? lib.Capsule : cube;
            Mesh cylinder = lib.Cylinder != null ? lib.Cylinder : capsule;
            Mesh sphere = lib.Sphere != null ? lib.Sphere : capsule;

            for (int i = 0; i < 7; i++)
            {
                s.BuildBody[i] = cube;
                s.BuildPart[i] = null;
            }

            // 模型档：用 Kenney 模块拼出来的网格（BuildingModels 里已经归一化成单位立方体，
            // 所以缩放保持 1，实例缩放 (Size, 高度, Size) 会把它拉回正确大小）。
            // 注意：这一档要先于"极简直接返回"判断 —— 兵用极简、建筑用模型是允许的组合。
            if (s.BuildStyle == BuildingStyle.Model || s.BuildStyle == BuildingStyle.Fortified)
            {
                bool fort = s.BuildStyle == BuildingStyle.Fortified;
                bool any = false;
                for (int i = 0; i < 7; i++)
                {
                    var m = BuildingModels.Get((BuildingType)i, fort);
                    if (m == null) continue;
                    s.BuildBody[i] = m;
                    s.BuildBodyScale[i] = Vector3.one;
                    s.BuildPart[i] = null;
                    any = true;
                }
                if (any) return;
                // 一个网格都没加载到（资源缺失）→ 退回下面的几何体，别把建筑画没
            }

            if (s.Style == RenderStyle.Simple) return;

            // 精细：每种建筑一个能认出来的轮廓。
            // 原来主城 / 兵营 / 房屋只是"大小不同的同一个方块"，拉远之后整张图只剩一堆蓝块和红块。
            s.BuildPart[(int)BuildingType.Castle] = cylinder;      // 中央塔楼
            s.BuildPart[(int)BuildingType.Barracks] = cylinder;    // 旗杆
            s.BuildPart[(int)BuildingType.House] = cube;           // 转 45° 当屋顶
            s.BuildPart[(int)BuildingType.Tower] = cube;           // 顶部垛口
            s.BuildPart[(int)BuildingType.Wall] = cube;            // 墙顶压条
            s.BuildPart[(int)BuildingType.Warehouse] = sphere;     // 圆顶

            if (s.BuildStyle != BuildingStyle.Hd)
            {
                // 低模主画面保留圆田；高清档的建筑批只用来投阴影，
                // 方形田地比圆盘更接近高清农场的轮廓（玩家嫌圆形影子难看）。
                s.BuildBody[(int)BuildingType.Farm] = cylinder;
                s.BuildBodyScale[(int)BuildingType.Farm] = new Vector3(1f, 0.5f, 1f);
            }

            s.BuildBody[(int)BuildingType.Tower] = cylinder;       // 圆柱塔身
            s.BuildBodyScale[(int)BuildingType.Tower] = new Vector3(0.9f, 0.5f, 0.9f);
        }

        private static void FillResources(ShapeSet s, MeshLibrary lib)
        {
            Mesh cube = lib.Cube != null ? lib.Cube : lib.Capsule;
            Mesh capsule = lib.Capsule != null ? lib.Capsule : cube;
            Mesh cylinder = lib.Cylinder != null ? lib.Cylinder : capsule;
            Mesh sphere = lib.Sphere != null ? lib.Sphere : capsule;

            if (s.Style == RenderStyle.Simple)
            {
                for (int i = 0; i < 3; i++) s.Res[i] = cube;
                return;
            }

            s.Res[0] = sphere;                                   // 金：圆矿
            s.ResScale[0] = new Vector3(1f, 0.5f, 1f);           // 球原生高 2 → 压一半才和方块一样高
            s.Res[1] = cylinder;                                 // 木：树
            s.ResScale[1] = new Vector3(0.8f, 0.5f, 0.8f);       // 圆柱原生高 2
            s.Res[2] = cube;                                     // 石：方块
        }
    }

    /// <summary>
    /// 实例化批次的布局：一个批次 = 一次 `DrawMeshInstanced` = 一个 draw call。
    ///
    /// 放在这里（而不是藏在 BattleBootstrap 里）是为了让编辑器自检能直接验算：
    /// 网格和材质是不是都填上了、有没有两个兵种撞到同一个批次、下标有没有越界。
    ///
    ///    0..39   单位身体    = (side*2 + 选中) * 5 + 兵种
    ///                       side: 0 玩家 1 蓝方队友 2 红方 3 紫方
    ///   40..79   单位部件    = 40 + 同一个格子（盾/箭袋/骑手；极简档永远为空）
    ///   80..84   手里的东西  = 80 + 兵种（草帽/剑/弓/枪）
    ///   85..105  建筑主体    = 85 + side*7 + 建筑种类      side: 0 蓝 1 红 2 紫
    ///  106..126  建筑附加件  = 106 + side*7 + 建筑种类
    ///  127..129  资源点：金 / 木 / 石
    ///  130       青草
    /// </summary>
    public static class RenderBatchLayout
    {
        public const int Count = 131;

        /// <summary>
        /// 每个批次最多塞多少个实例。2026-12-17：高清兵超过预算会回退到批次渲染，
        /// 这时同屏可能有 1500+ 单位；256 会截掉一部分，扩到 1024（矩阵内存约 8 MB）。
        /// </summary>
        public const int Capacity = 1024;

        /// <summary>青草按格子撒，但大图按密度稀疏：192 图约 9200 丛、256 图约 8200 丛。
        /// 4096 会截断大图（表现为只有下面有草）；40000 会让大图 3.3 万丛拖到 FPS 6。
        /// 12000 覆盖“密度自适应”后的最大量，同时保留余量。</summary>
        public const int GrassCapacity = 12000;

        public const int UnitBodyBase = 0;
        public const int UnitPartBase = 40;
        public const int EquipBase = 80;
        public const int BuildingBase = 85;
        public const int BuildingPartBase = 106;
        public const int Gold = 127;
        public const int Wood = 128;
        public const int Stone = 129;
        public const int Grass = 130;

        public static int UnitSlot(int side, bool selected, UnitType type)
        {
            return (side * 2 + (selected ? 1 : 0)) * 5 + (int)type;
        }

        public static int UnitBodySlot(int slot) { return UnitBodyBase + slot; }
        public static int UnitPartSlot(int slot) { return UnitPartBase + slot; }
        public static int EquipSlot(UnitType t) { return EquipBase + (int)t; }
        public static int BuildingBodySlot(int side, BuildingType t) { return BuildingBase + side * 7 + (int)t; }
        public static int BuildingPartSlot(int side, BuildingType t) { return BuildingPartBase + side * 7 + (int)t; }
    }

    /// <summary>
    /// 部件的摆放（纯数学，不碰任何渲染状态），所以能在 batchmode 里被自检直接调用。
    /// 所有偏移都按"身高 h / 宽度 w"的比例给，换体型系数时不会跑位。
    /// </summary>
    public static class ShapeLayout
    {
        /// <summary>单位标志物部件的缩放尺寸（相对身高/宽度）。没有部件返回 false。</summary>
        public static bool UnitPartScale(int unitType, float h, float w, out Vector3 scale,
                                         int style = RenderStyle.Detailed)
        {
            scale = Vector3.one;
            switch ((UnitType)unitType)
            {
                case UnitType.Soldier:   // 盾
                    scale = new Vector3(w * 0.22f, h * 0.34f, w * 0.30f);
                    return true;
                case UnitType.Archer:    // 箭袋（圆柱原生高 2，已经压过）
                    scale = new Vector3(w * 0.26f, h * 0.21f, w * 0.26f);
                    return true;
                case UnitType.Cavalry:
                    // 精细档的骑手（胶囊原生高 4，所以 Y 系数要乘 4 才是世界高度）
                    scale = new Vector3(w * 0.40f, h * 0.55f, w * 0.40f);
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>单位标志物部件的位置。</summary>
        public static Vector3 UnitPartPos(UnitType type, float x, float z, float h, float w, float bob,
                                          int style = RenderStyle.Detailed)
        {
            switch (type)
            {
                case UnitType.Soldier:
                    // 盾：挂在左侧、略低于肩
                    return new Vector3(x - w * 0.60f, h * 0.52f + bob, z + w * 0.12f);
                case UnitType.Archer:
                    // 箭袋：背在身后
                    return new Vector3(x - w * 0.34f, h * 0.60f + bob, z - w * 0.34f);
                case UnitType.Cavalry:
                    // 骑手：坐在马背上。马身占 [-0.4h .. 1.4h]，所以坐点在 2.5h（骑手自己的高是 2.2h）
                    return new Vector3(x, h * 2.5f + bob, z);
                default:
                    return new Vector3(x, h * 0.5f + bob, z);
            }
        }

        /// <summary>建筑附加件：位置 + 缩放 + 旋转（房屋屋顶要转 45° 才像屋顶）。</summary>
        public static bool BuildingPart(BuildingType type, Vector3 center, float h, float size,
                                       out Vector3 pos, out Vector3 scale, out Quaternion rot)
        {
            pos = center;
            scale = Vector3.one;
            rot = Quaternion.identity;

            float top = center.y + h * 0.5f;

            switch (type)
            {
                case BuildingType.Castle:      // 中央塔楼（圆柱：Y 系数已按原生高 2 折半）
                    pos = new Vector3(center.x, top + h * 0.22f, center.z);
                    scale = new Vector3(size * 0.34f, h * 0.22f, size * 0.34f);
                    return true;

                case BuildingType.Barracks:    // 旗杆
                    pos = new Vector3(center.x + size * 0.32f, top + h * 0.42f, center.z + size * 0.32f);
                    scale = new Vector3(size * 0.07f, h * 0.42f, size * 0.07f);
                    return true;

                case BuildingType.House:       // 屋顶
                    pos = new Vector3(center.x, top + h * 0.13f, center.z);
                    scale = new Vector3(size * 1.12f, h * 0.26f, size * 1.12f);
                    rot = Quaternion.Euler(0f, 45f, 0f);
                    return true;

                case BuildingType.Tower:       // 垛口
                    pos = new Vector3(center.x, top + h * 0.05f, center.z);
                    scale = new Vector3(size * 0.95f, h * 0.10f, size * 0.95f);
                    return true;

                case BuildingType.Wall:        // 墙顶压条
                    pos = new Vector3(center.x, top + h * 0.04f, center.z);
                    scale = new Vector3(size * 0.95f, h * 0.14f, size * 0.95f);
                    return true;

                case BuildingType.Warehouse:   // 圆顶
                    pos = new Vector3(center.x, top + h * 0.10f, center.z);
                    scale = new Vector3(size * 0.90f, h * 0.30f, size * 0.90f);
                    return true;

                default:
                    return false;              // 农场：圆田本身就是它的轮廓
            }
        }
    }
}
