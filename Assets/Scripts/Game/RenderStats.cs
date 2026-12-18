using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 每帧的绘制调用计数器：`DrawMeshInstanced` 调了几次、一共提交了多少个实例、
    /// 单次 `DrawMesh` 调了几次。HUD 的信息行会显示它，用来判断"到底是不是被 draw call 拖住了"。
    ///
    /// 为什么要有这个：`Rendering Statistics`（Game 视图 Stats）和 Frame Debugger 都要开着窗口看，
    /// 而这台机器上启动 exe 有卡死桌面的前科。把数字抄进 HUD，就能在玩家正常游玩时顺手读到；
    /// 再配合 `-logFile`，跑一次就能把数据带回来，不用我反复起进程。
    ///
    /// 计数是**代码层的调用次数**，不是 GPU 侧的 batch 数：一个 `DrawMeshInstanced` 就是一个 batch，
    /// 但材质/贴图不同时 Unity 仍可能拆成多个 batch。所以这个数字是**下限**，不是精确值。
    /// </summary>
    public static class RenderStats
    {
        // 本帧
        public static int InstancedCalls;
        public static int Instances;
        public static int MeshCalls;
        public static int ShadowCalls;
        public static int ShadowInstances;

        // 上一帧（HUD 读这个，避免"读到一半"）
        public static int LastInstancedCalls;
        public static int LastInstances;
        public static int LastMeshCalls;
        public static int LastShadowCalls;
        public static int LastShadowInstances;

        public static int LastTotalCalls { get { return LastInstancedCalls + LastMeshCalls; } }

        public static void BeginFrame()
        {
            LastInstancedCalls = InstancedCalls;
            LastInstances = Instances;
            LastMeshCalls = MeshCalls;
            LastShadowCalls = ShadowCalls;
            LastShadowInstances = ShadowInstances;

            InstancedCalls = 0;
            Instances = 0;
            MeshCalls = 0;
            ShadowCalls = 0;
            ShadowInstances = 0;
        }

        /// <summary>一次 `DrawMeshInstanced`，带 <paramref name="count"/> 个实例。</summary>
        public static void AddInstanced(int count)
        {
            InstancedCalls++;
            Instances += count;
        }

        /// <summary>一次 `DrawMesh`。</summary>
        public static void AddMesh()
        {
            MeshCalls++;
        }

        /// <summary>一次 `Graphics.DrawMesh` 之外的 draw call（比如 UI 之外的 Immediate 绘制）。</summary>
        public static void AddMesh(int count)
        {
            MeshCalls += count;
        }

        /// <summary>一次会投进 shadow map 的批次（普通投影或 ShadowsOnly 代理）。</summary>
        public static void AddShadow(int count)
        {
            ShadowCalls++;
            ShadowInstances += count;
        }
    }
}
