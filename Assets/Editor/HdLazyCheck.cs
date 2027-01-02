using System;
using System.Reflection;
using IronCrown.Game;
using IronCrown.Sim;
using UnityEditor;
using UnityEngine;

namespace IronCrown.EditorTools
{
    /// <summary>
    /// 0.326 高清按需初始化自检（无窗口批处理）。
    ///
    /// 背景：0.325 之前每次 LoadWorld 都无条件建 HdUnitsRoot / HdBuildingsRoot，即使当前外观是
    /// 默认「精细兵 + 纯方块建筑」。HdUnits.Init 会加载 5 个高清兵种、量身高/步频并构建 VAT；
    /// HdBuildings.Init 会加载 21 个建筑 Prefab 并拆部件 —— 非高清档完全用不上。
    ///
    /// 这里用反射调用真正的 BattleBootstrap.EnsureHdRenderersForCurrentStyle()，验证：
    ///   1. 非高清：两个渲染器都不创建；
    ///   2. 仅小兵高清：只建 HdUnits，之后切建筑高清再补建 HdBuildings（不重复建 HdUnits）；
    ///   3. 仅建筑高清：只建 HdBuildings，不建 HdUnits；
    /// 同时打印初始化耗时，作为 0.326 优化收益的证据（不是 FPS 提升）。
    /// </summary>
    public static class HdLazyCheck
    {
        private static int _fail;
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;

        public static void Run()
        {
            _fail = 0;
            int oldRender = GameSettings.RenderStyle;
            int oldBuild = GameSettings.BuildStyle;
            int oldHd = GameSettings.HdBudgetIndex;
            bool oldUseVat = HdUnits.UseVat;
            GameObject root = null;
            try
            {
                root = new GameObject("HdLazyCheck");
                var camGo = new GameObject("HdLazyCheckCam");
                camGo.transform.SetParent(root.transform, false);
                var cam = camGo.AddComponent<Camera>();
                var world = World.CreateDefault(96);
                if (world == null) throw new Exception("World.CreateDefault(96) 返回 null");

                string q = PerformanceProfile.QualityBudgetDescription();
                Debug.Log("[高清按需] 当前画质档：" + q);
                bool qualityDesc = !string.IsNullOrEmpty(q) && q.Contains("级联") && q.Contains("MSAA");

                // A. 默认外观（0.325 之前默认也是这里）：不加载任何高清渲染器。
                GameSettings.RenderStyle = RenderStyle.Detailed;
                GameSettings.BuildStyle = 0;
                GameObject aGo = NewBootstrap(root, world, cam, "A-nonHd");
                BattleBootstrap a = aGo.GetComponent<BattleBootstrap>();
                long aMs = InvokeEnsure(a);
                bool aOk = GetField(a, "_hdUnits") == null && GetField(a, "_hdBuildings") == null;
                Debug.Log("[高清按需] 非高清：HdUnits=" + (GetField(a, "_hdUnits") != null) + " HdBuildings="
                          + (GetField(a, "_hdBuildings") != null) + "，耗时 " + aMs + " ms");
                if (!aOk) Fail("非高清外观仍创建了高清渲染器");

                // B. 仅小兵高清：先只建 HdUnits；再切建筑高清，只补建 HdBuildings，不重建 HdUnits。
                GameSettings.RenderStyle = RenderStyle.Hd;
                GameSettings.BuildStyle = 0;
                GameObject bGo = NewBootstrap(root, world, cam, "B-unitHd");
                BattleBootstrap b = bGo.GetComponent<BattleBootstrap>();
                long b1Ms = InvokeEnsure(b);
                object unitsB = GetField(b, "_hdUnits");
                object buildingsB = GetField(b, "_hdBuildings");
                bool b1Ok = unitsB != null && buildingsB == null && ((HdUnits)unitsB).Ready;
                Debug.Log("[高清按需] 仅小兵高清：HdUnits=" + (unitsB != null) + "（Ready="
                          + (unitsB != null && ((HdUnits)unitsB).Ready) + "） HdBuildings=" + (buildingsB != null)
                          + "，耗时 " + b1Ms + " ms");
                if (!b1Ok) Fail("仅小兵高清时 HdUnits/HdBuildings 创建不符合预期");

                GameSettings.BuildStyle = 2;   // 菜单下标 2 = 高清建筑
                long b2Ms = InvokeEnsure(b);
                object unitsB2 = GetField(b, "_hdUnits");
                object buildingsB2 = GetField(b, "_hdBuildings");
                bool b2Ok = ReferenceEquals(unitsB, unitsB2) && buildingsB2 != null
                            && ((HdBuildings)buildingsB2).Ready;
                Debug.Log("[高清按需] 再切建筑高清：复用 HdUnits=" + ReferenceEquals(unitsB, unitsB2)
                          + "，HdBuildings=" + (buildingsB2 != null) + "（Ready="
                          + (buildingsB2 != null && ((HdBuildings)buildingsB2).Ready) + "），耗时 "
                          + b2Ms + " ms");
                if (!b2Ok) Fail("切到建筑高清后没有补建 HdBuildings，或重复创建了 HdUnits");

                // B2. 切回非高清：已建组件不销毁（避免来回切时反复加载），但要 SetWorld 复位上一局状态。
                GameSettings.RenderStyle = RenderStyle.Detailed;
                GameSettings.BuildStyle = 0;
                long b3Ms = InvokeEnsure(b);
                bool b3Ok = ReferenceEquals(unitsB, GetField(b, "_hdUnits"))
                            && ReferenceEquals(buildingsB2, GetField(b, "_hdBuildings"));
                Debug.Log("[高清按需] 切回非高清：保留已建组件并复位（不重新加载），耗时 " + b3Ms + " ms");
                if (!b3Ok) Fail("切回非高清时销毁/重建了已建高清组件");

                // C. 仅建筑高清：不建 HdUnits，只建 HdBuildings。
                GameSettings.RenderStyle = RenderStyle.Detailed;
                GameSettings.BuildStyle = 2;
                GameObject cGo = NewBootstrap(root, world, cam, "C-buildingHd");
                BattleBootstrap c = cGo.GetComponent<BattleBootstrap>();
                long cMs = InvokeEnsure(c);
                object unitsC = GetField(c, "_hdUnits");
                object buildingsC = GetField(c, "_hdBuildings");
                bool cOk = unitsC == null && buildingsC != null && ((HdBuildings)buildingsC).Ready;
                Debug.Log("[高清按需] 仅建筑高清：HdUnits=" + (unitsC != null) + " HdBuildings="
                          + (buildingsC != null) + "（Ready="
                          + (buildingsC != null && ((HdBuildings)buildingsC).Ready) + "），耗时 " + cMs + " ms");
                if (!cOk) Fail("仅建筑高清时 HdUnits/HdBuildings 创建不符合预期");

                if (qualityDesc && aOk && b1Ok && b2Ok && b3Ok && cOk)
                    Debug.Log("[高清按需自检] PASS：默认外观跳过两个高清渲染器；按需/切换补建与复用正常");
                else
                {
                    if (!qualityDesc) Fail("画质档诊断字符串不完整：" + q);
                    Debug.LogError("[高清按需自检] FAIL " + _fail + " 项");
                }
            }
            catch (Exception e)
            {
                Fail("异常：" + e);
            }
            finally
            {
                GameSettings.RenderStyle = oldRender;
                GameSettings.BuildStyle = oldBuild;
                GameSettings.HdBudgetIndex = oldHd;
                HdUnits.UseVat = oldUseVat;
                if (root != null) UnityEngine.Object.DestroyImmediate(root);
            }

            if (_fail == 0)
            {
                Debug.Log("[高清按需自检] PASS");
                EditorApplication.Exit(0);
            }
            else
            {
                Debug.LogError("[高清按需自检] FAIL " + _fail + " 项");
                EditorApplication.Exit(1);
            }
        }

        private static GameObject NewBootstrap(GameObject root, World world, Camera cam, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            var bs = go.AddComponent<BattleBootstrap>();
            SetField(bs, "_world", world);
            SetField(bs, "_cam", cam);
            return go;
        }

        private static long InvokeEnsure(BattleBootstrap bs)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            MethodInfo m = typeof(BattleBootstrap).GetMethod("EnsureHdRenderersForCurrentStyle", Flags);
            if (m == null) throw new MissingMethodException("BattleBootstrap.EnsureHdRenderersForCurrentStyle");
            m.Invoke(bs, null);
            sw.Stop();
            return sw.ElapsedMilliseconds;
        }

        private static void SetField(object obj, string name, object value)
        {
            FieldInfo f = obj.GetType().GetField(name, Flags);
            if (f == null) throw new MissingFieldException(obj.GetType().Name + "." + name);
            f.SetValue(obj, value);
        }

        private static object GetField(object obj, string name)
        {
            FieldInfo f = obj.GetType().GetField(name, Flags);
            if (f == null) throw new MissingFieldException(obj.GetType().Name + "." + name);
            return f.GetValue(obj);
        }

        private static void Fail(string s)
        {
            _fail++;
            Debug.LogError("[高清按需自检] FAIL " + s);
        }
    }
}
