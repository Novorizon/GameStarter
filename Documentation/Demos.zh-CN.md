# Demo 入口

GameStarter 的主示例位于 `Assets/Scenes/Bootstrap.unity`。GameEntry 根据开关选择普通启动或 HotUpdate，准备资源后启动 `Game`；代码热更时由 `HotGame` 进入同一套业务。`Game` 初始化输入和其余系统、恢复设置、加载 Luban 表并进入业务。Editor 使用已编译程序集。

| 内容 | 代码/操作 | 预期 |
| --- | --- | --- |
| 网络 | [Network Loopback](../Packages/com.novorizon.framework/Samples~/Network/README.md) · [接入指南与流程图](../Packages/com.novorizon.framework/Documentation~/Network/README.md) | 从 Package Manager 导入后单独打开 `NetworkLoopback.unity`，演示回显、推送和重连 |
| 输入 | Assets/Resources/InputActions.inputactions | Gameplay Map 的 Move/Confirm；重绑定由 GameSettings 保存 |
| Luban | Data/Luban、Assets/Scripts/HotGame/Generated/Data、Assets/Datas/Luban | YooAsset 读取真实 bytes，日志出现 LUBAN_EXAMPLE |
| 设置 | Assets/Scripts/Game/GameSettings.cs | 音量与绑定跨启动恢复，失焦/后台/退出保存 |
| 资源与热更 | `GameEntry` 启动主包 `HotUpdateManager`，由它先调用 YooAsset，再按配置启动 Game 或 HotGame | 先准备同一个 YooAsset Package；远端失败时尝试内置资源 |
| 启动进度 | StartupScreen、StartupMessage、DownloadProgress | 无下载显示启动步骤；有下载显示字节进度，准备完成且业务就绪后退出启动展示 |
| 业务接入 | `Game.InitializeAsync` 直接启动业务，`HotGame` 只作为 HybridCLR 入口 | 不使用继承基类；公共 Manager 由 `Game` 初始化/释放，资源与热更生命周期由 GameEntry 收尾 |
| 塔防原型 | Assets/Scenes/Bootstrap.unity，或 Tools → Novorizon → Tower Defense → Create Prototype Scene | 走相同入口和真实表；玩法、已测/未测边界见[塔防交付记录](TowerDefense/Delivery.zh-CN.md) |
| 海岛营地 | Bootstrap → 首次漂流序章 → 海岛营地大厅 | 手记领奖、四阶段建设、出征与返回；使用 SDK StoryPlayer，地图/剧情/TMP 资源走 YooAsset |

HotGame 使用 `Resources/InputActions` 和 `Gameplay` 初始化输入。历史 Editor 模拟启动记录见[入口验收](Validation/EntryStartup/)。

包示例的完整目录见 [UnityPackages Demo 索引](https://github.com/Novorizon/UnityPackages/blob/v0.1.0-preview.35/Documentation/Samples.zh-CN.md)。云端通过 ImportSamples 导入后统一编译，操作见 [Unity 验收](UnityValidation.zh-CN.md)。

Framework Demo 和 UI Demo 可从 Tools → Novorizon → Demos 创建独立场景；ECS QuickStart 和 RTree 在空场景挂示例组件。资源 Demo 需要 DefaultPackage 配置，GPU 示例需要配套烘焙资源。不要把演示控制器直接挂到正式 Bootstrap 场景中。
