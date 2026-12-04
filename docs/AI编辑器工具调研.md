# 有没有"给 DSH 上编辑团结引擎"的插件？（2026-12-02 调研）

> 数据来源：GitHub Search API（`api.github.com/search/repositories`，按 star 排序）与各仓库 README，
> 抓取时间 2026-12-02。星数是当天的快照，会变。
> 本项目环境：团结引擎 **1.9.2**（Unity 2022.3.62 基础），Windows，UI 全代码生成。

## 一、结论

1. **没有"DSH + 团结引擎"的专用插件**。DSH 目前这套配置里也**没有装 MCP 连接插件**
   （`~/.dsh/profiles/desktop/node_modules` 里 0 个含 mcp 的包）。
2. 能用的都是 **Unity MCP 系**（MCP 服务端 + Unity 编辑器插件），靠 MCP 协议接进任何宿主，
   DSH 需要先通过插件页接上 MCP。
3. **明确写了支持团结引擎（Tuanjie）的只有几个个人小仓库**，星数 0~9，维护者单人。
4. **星最多的不一定是你要的**：排第一的 `opengame` 虽然星 4.7k 且原生支持 DSH，
   但它生成的是 **HTML5 / Three.js 游戏**，不碰团结工程。

## 二、通用 Unity MCP（星多、成熟，但没声明支持团结）

| 仓库 | ★ | 最近推送 | 引擎要求 | 形态 | 对团结的判断 |
|---|---|---|---|---|---|
| [CoplayDev/unity-mcp](https://github.com/CoplayDev/unity-mcp) | **16,346** | 2026-11-17 | Unity **2021.3 LTS → 6.x** | UPM 包（git URL 装进工程）+ Python 3.10 桥（uv）+ MCP | 版本区间覆盖 2022.3，**理论上可用**；但依赖 Python、用 UPM git 依赖，团结的包管理器没验证过 |
| [IvanMurzak/Unity-MCP](https://github.com/IvanMurzak/Unity-MCP) | **4,756** | 2026-12-02 | Unity **2022.3+** | UPM 包 + `.unitypackage` 安装器 + CLI（`unity-mcp-cli`）+ 本地/云 MCP，可**一键生成 Skills** | 版本**正好命中**团结的 2022.3 基线；有 Skills 形态（DSH 能直接吃技能文件），风险最低的"通用"选项 |
| [AnkleBreaker-Studio/unity-mcp-server](https://github.com/AnkleBreaker-Studio/unity-mcp-server) | 549 | 2026-10-23 | 未写 | Node MCP 服务端，268 个工具 | 工具多但重，未提团结 |
| [hatayama/unity-cli-loop](https://github.com/hatayama/unity-cli-loop) | 608 | — | — | CLI 循环（编辑-编译-跑） | 思路和我们现在的 headless 流程最像，可以参考它的循环设计 |

## 三、明确写"团结引擎"的仓库（星少，但方向对）

| 仓库 | ★ | 最近推送 | 说明 |
|---|---|---|---|
| [dcc-mcp/dcc-mcp-unity](https://github.com/dcc-mcp/dcc-mcp-unity) | 1 | 2026-12-01 | "Unity Editor **and Tuanjie Engine** MCP adapter for typed project, scene, build, test and diagnostic tools, with an optional **Codely** CustomTool bridge"，PyPI 有包，标签含 `agent-skills`/`tuanjie`。**最对口**，但 1 星、单人维护 |
| [James-FS/codely-unity-mcp](https://github.com/James-FS/codely-unity-mcp) | 9 | 2026-10-13 | Node 版 MCP 适配器，专门接 **Codely Unity/Tuanjie Bridge**，带诊断和"编辑器操作 skill" |
| [kpkhxlgy0/unity-debugger-pure-mcp](https://github.com/kpkhxlgy0/unity-debugger-pure-mcp) | 1 | 2026-08-03 | 给 VS Code 调试器配的 MCP，能控制 **Unity 和 Tuanjie** 的调试会话（断点/变量） |
| [QJX-XXXX/tuanjie-codely-bridge-toolkit](https://github.com/QJX-XXXX/tuanjie-codely-bridge-toolkit) | 0 | 2026-11-25 | "Multi-Agent setup toolkit for Tuanjie + Codely Bridge：Skills、EditorWindow、CodelyCLI、MCP" |
| [g82v68xftk-ux/codex-tuanjie-mcp](https://github.com/g82v68xftk-ux/codex-tuanjie-mcp) | 0 | 2026-08-27 | Codex 版 Codely Bridge 适配器，30 多 KB，基本是个实验品 |

共同点：**都绕着"Codely"转**。Codely 是 Unity 中国官方的编程智能体
（[codely.unity.cn](https://codely.unity.cn)，1.9 里替代了已下线的"团结 AI Assistant"），
它提供一条 **Codely Bridge** 通道，上面这些仓库都是把 Codely Bridge 翻译成 MCP 给别的 agent 用。
也就是说：**团结官方的"AI 改工程"路线是 Codely，不是 DSH**；第三方只是桥。

## 四、DSH 原生生态里唯一相关的东西

| 仓库 | ★ | 说明 |
|---|---|---|
| [nexu-io/opengame](https://github.com/nexu-io/opengame) | 4,678 | topics 里直接有 `deepseek-harness`、`dsh`、`agent-skills`；README 有专门的 DeepSeek Harness 接入段（`node integrations/dsh/install.ts`，MCP 工具 12 个，19 个技能手册）。**但它的产物是 HTML5/Three.js 小游戏**，Unity 只在"发布渠道"层面出现（微信/抖音小游戏转换）。 |

注意：这个库 **2026-11-25 才创建**，一周 4.7k 星属于营销驱动的增长，不能当成熟度证据。

## 五、为什么这次没直接装

1. **必须在编辑器里装 UPM 包并常驻**：所有方案都要 Unity 编辑器开着、插件在跑。
   这台机器上起 GUI 有卡死桌面的前科（2026-12-01），装插件= 长期开着编辑器。
2. **`csharp-exec` 类工具等于任意代码执行**：IvanMurzak 的方案能直接在编辑器里跑 C#，
   默认本地无鉴权（`auth=none`，只绑 127.0.0.1）。这台机器上还跑着别的 agent，权限面太大。
3. **兼容性没人验证**：没有一个仓库声明"测过团结 1.9.2"。Unpack 失败、API 缺失都要自己踩。
4. **收益重叠**：现在这套 headless（批处理编译 + `UiLayoutCheck` 量布局 + `SimBench` 跑模拟）
   已经覆盖了 MCP 最有价值的三件事：编译、测试、布局验证。真正缺的是
   "在编辑器里实时改场景/预制体/资源、看截图"——那恰恰需要 GUI 常驻。

## 六、如果要接，建议顺序

1. **先接 DSH 的 MCP**（官方插件页里的 MCP 连接项），别先动 Unity 侧。
2. 编一个**一次性验证清单**：在 `IronCrown` 上装 `dcc-mcp-unity`，
   只测四个只读工具（读场景层级、读控制台、读编译结果、读某物体组件），跑通再说写操作。
3. 出问题就退回 `IvanMurzak/Unity-MCP`（2022.3+ 明确、有 Skills 生成、可本地 `auth=token`）。
4. `CoplayDev/unity-mcp` 星最多但多一层 Python，**不建议**作为第一个尝试。
5. 任何写工具（`csharp-exec`、改资源）都要求先备份工程、并且只在我盯着的时候开。

## 七、和本项目的关系（一句话）

**本轮不接。** 现有 headless 流程已经够用，接入 MCP 的主要代价是"编辑器常驻 + 任意代码执行"，
收益是"实时改场景"。等 HUD 真的迁到 Prefab、需要肉眼调界面时，再按第六节试。
