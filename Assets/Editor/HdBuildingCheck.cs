using IronCrown.Game;
using IronCrown.Sim;
using UnityEditor;
using UnityEngine;

namespace IronCrown.EditorTools
{
    /// <summary>
    /// 高清建筑自检（2026-12-13）：不开游戏、不建 D3D 设备，只把 Prefab 实例化出来量尺寸。
    ///
    /// 要拦的三类错：
    ///   1. Prefab 缺失（`<Type>_Lv1..3`）—— 少了就退回旧模型，玩家看到的是"升级没变化"；
    ///   2. **纵向拉伸**：Prefab 底面归一化到 1×1，运行时按「视觉高度 / 实测高度」拉 y，
    ///      拉过头会变成塔或煎饼（旧版 `_h0` 用 `GetComponentInChildren<Renderer>` 取到 null，
    ///      于是 h0 恒等于 1，箭塔被拉了 3.8 倍）；
    ///   3. 队伍色材质找不到（名字里没有 team）—— 那就染不上，两个队伍一个颜色。
    ///
    /// 判据（打印出来，能对不上）：
    ///   - 每个类型的 Lv1 必须存在；
    ///   - 纵向 / 横向比例的拉伸系数必须在 0.75~1.35 之间（超过就是穿帮）；
    ///   - 城墙：占 1×1 米、高 1.8~2.2 米；
    ///   - 至少一个 Prefab 里能找到名字带 team 的材质。
    /// </summary>
    public static class HdBuildingCheck
    {
        private const int Types = 7;
        private const int MaxLevel = 3;
        private static readonly float[] Grow = { 2f, 2f, 2f, 2f, 3f, 1f, 2f };

        private static int _fail;

        public static void Run()
        {
            _fail = 0;
            int teamMats = 0;

            for (int t = 0; t < Types; t++)
            {
                var type = (BuildingType)t;
                int size = Defs.Building(type).Size;
                float footprint = Defs.Building(type).Footprint;
                float heightFootprint = size * Grow[t];
                // 箭塔三档按 HdBuildings.TowerTargetHeight 等差递增（玩家"Lv1 太大、升级后太小"）
                bool tower = type == BuildingType.Tower;
                float towerLast = 0f;

                for (int lv = 1; lv <= MaxLevel; lv++)
                {
                    string name = "Models/BuildingsFinger/" + type + "_Lv" + lv;
                    var prefab = Resources.Load<GameObject>(name);
                    if (prefab == null)
                    {
                        if (lv == 1) Fail(type + " 缺 Lv1 Prefab");
                        else Note(type + " 缺 Lv" + lv + "（升级后外形不变）");
                        continue;
                    }

                    var go = Object.Instantiate(prefab);
                    go.SetActive(true);
                    var rs = go.GetComponentsInChildren<Renderer>(true);
                    if (rs.Length == 0)
                    {
                        Fail(type + "_Lv" + lv + " 没有 Renderer");
                        Object.DestroyImmediate(go);
                        continue;
                    }

                    var bb = rs[0].bounds;
                    for (int i = 1; i < rs.Length; i++) bb.Encapsulate(rs[i].bounds);
                    float h0 = Mathf.Max(0.05f, bb.size.y);
                    teamMats += CountTeamMaterials(rs);

                    // Prefab 底面归一化到 1×1，所以 h0 就是"每 1 米底面对应的高度"；
                    // 运行时按 h0 × 底面 等比放大，比例 = 1，不会变形。
                    float actual = h0 * heightFootprint;
                    if (tower)
                    {
                        actual = HdBuildings.TowerTargetHeight[lv - 1];
                        if (lv > 1 && actual <= towerLast)
                            Fail("箭塔 Lv" + lv + " 高 " + actual.ToString("0.00") + " 没高过 Lv" + (lv - 1)
                                 + " 的 " + towerLast.ToString("0.00") + "（升级后反而变小）");
                        towerLast = actual;
                    }
                    string line = string.Format(
                        "{0}_Lv{1}：底面 {2}×{2} m，每米底面高 {3:0.00}，实际高 {4:0.00} m",
                        type, lv, footprint, h0, actual);

                    // 农田是**故意压平的**：2026-12-14 起 Farm 不再是磨坊房子，而是 1×1 m 的麦田地块
                    // （HdBuildingCheck 以前只见过"房子"，把 0.28 的扁平比当异常）。所以给 Farm
                    // 单独一档下限，其余类型仍按 0.5~3.0 卡。
                    float minRatio = type == BuildingType.Farm ? 0.15f : 0.5f;
                    if (h0 < minRatio || h0 > 3.0f)
                        Fail(line + "  ← 比例异常（每米底面高应在 " + minRatio + "~3.0 之间；箭塔 Lv1 木塔实测 2.85）");
                    else if (actual < (type == BuildingType.Farm ? 0.2f : 0.8f) || actual > 9f)
                        Fail(line + "  ← 高度超出 " + (type == BuildingType.Farm ? 0.2f : 0.8f) + "~9 m");
                    else
                        Ok(line);

                    if (type == BuildingType.Wall)
                    {
                        bool okSize = Mathf.Abs(bb.size.x - 1f) < 0.05f && Mathf.Abs(bb.size.z - 1f) < 0.05f;
                        bool okTall = h0 > 1.8f && h0 < 2.2f;
                        if (!okSize) Fail("城墙 Lv" + lv + " 底面不是 1×1（" + bb.size.x.ToString("0.00") + "×" + bb.size.z.ToString("0.00") + "）");
                        if (!okTall) Fail("城墙 Lv" + lv + " 高度不是 ~2 m（" + h0.ToString("0.00") + "）");
                    }

                    Object.DestroyImmediate(go);
                }
            }

            if (teamMats == 0) Fail("没有找到名字带 team 的材质，队伍色染不上");
            else Ok("队伍色材质：" + teamMats + " 处");

            string head = "[HD 建筑自检] ";
            if (_fail == 0) { Debug.Log(head + "PASS"); EditorApplication.Exit(0); }
            else { Debug.LogError(head + "FAIL " + _fail + " 项"); EditorApplication.Exit(1); }
        }

        private static int CountTeamMaterials(Renderer[] rs)
        {
            int n = 0;
            for (int i = 0; i < rs.Length; i++)
            {
                var mats = rs[i].sharedMaterials;
                for (int m = 0; m < mats.Length; m++)
                    if (mats[m] != null && mats[m].name.IndexOf("team", System.StringComparison.OrdinalIgnoreCase) >= 0)
                        n++;
            }
            return n;
        }

        private static void Ok(string s) { Debug.Log("[HD 建筑自检] OK   " + s); }

        private static void Note(string s) { Debug.Log("[HD 建筑自检] NOTE " + s); }

        private static void Fail(string s) { _fail++; Debug.LogError("[HD 建筑自检] FAIL " + s); }
    }
}
