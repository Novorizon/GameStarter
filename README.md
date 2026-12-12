# GameStarter

独立 Unity 2022.3.62f1 启动工程。`GameEntry` 决定是否执行 HotUpdate 以及启动普通 Game 或 HotGame；`HotUpdateManager` 更新 YooAsset 资源并加载 HybridCLR 代码。依赖 UnityPackages `v0.1.0-preview.35` 对应的固定提交 `5bf37118c412ce6f188340fe75661e54c0d91515`，包含 Story、Localization 和 Diagnostics。工程使用固定 Git 来源，不依赖相邻仓库或本地 file: 路径。

Novorizon SDK 包由 manifest 固定 Git 提交，不在 `Packages` 下重复嵌入；嵌入包会优先于 Git 依赖，验证脚本会拒绝这类覆盖。HybridCLR 按模块配置保留嵌入安装。

## 从哪里开始

- [Unity 云端编译与验收](Documentation/UnityValidation.zh-CN.md)：从 GitHub 获取、导入全部示例、Editor/Player 脚本编译、Play、IL2CPP 和补丁。
- [Demo 入口](Documentation/Demos.zh-CN.md)：示例前置条件和预期结果。
- [更新站部署](Deployment/README.md)：Nginx、目录与上传顺序。
- [IL2CPP、裁剪与 HybridCLR](Documentation/HotUpdate/IL2CPPAndHybridCLR.zh-CN.md)：反射保留、AOT 元数据、方法桥接和新主包判定。
- [V0～V3 热更新历史记录](Documentation/HotUpdate/AcceptanceV0V3.zh-CN.md)：保留已完成轮次的结论；专用测试代码和产物均已删除。
- [验证范围](VALIDATION.md)：模型回归与原生验收分别记录。
- [SDK 协作](Documentation/SDKCoordination.zh-CN.md)：包维护分工、接口需求和固定提交交付。
- [塔防业务原型](Documentation/TowerDefense/README.zh-CN.md)：当前玩法、业务表、逻辑/表现分层、账号与结算契约、UI 与地图方案。
- [Meshy 模型制作清单](Documentation/Game/MeshyBrief.zh-CN.md)：模型优先级、尺寸、坐标轴、动作和挂点。
- [业务接入规划](Documentation/Game/ClientPlan.zh-CN.md)：Cube 塔防参考、剧情模块、实际服务器核对、卡牌等级和演出设计。
- [海岛营地大厅](Documentation/Game/IslandCamp.zh-CN.md)：漂流序章、帐篷/围栏/庭院/家园建设、任务领取与塔防补给。
- [塔防本轮交付记录](Documentation/TowerDefense/Delivery.zh-CN.md)：实际 Unity 画面/通关结果、已实现边界和仍待补验的项目。

## 本地与云端交接

使用 GitHub 上的同一开发分支交接。离开当前电脑或云端任务前，先保存 Unity 场景、Prefab 和配置，再 commit 并 push；另一端接手时先确认分支与提交，再拉取最新内容。关闭本地电脑后，未推送的修改不会自动出现在云端。

两端使用 Unity 2022.3.62f1，测试入口为 `Assets/Scenes/Bootstrap.unity`。接手先读 `AGENTS.md` 和[海岛营地约定](Documentation/Game/IslandCamp.zh-CN.md)：当前画面是大海岛中的营地区域，探索和全岛小地图暂不开发；3D 继续占位，正式模型由用户通过 Meshy 提供。SDK 固定版本与维护分工按仓库约定处理。

Unity 安装、许可证和 VPN 按各自运行环境确认；玩家本地存档不随 Git 同步。代码与项目资源通过 GitHub 接续，不依赖两个环境共享磁盘。

## 启动与业务

打开 Assets/Scenes/Bootstrap.unity 后 Play，先显示启动进度，再进入海岛营地大厅；首次进入播放漂流序章。打开“海岛手记”领取补给，逐步建设营地；点击“出征 · 守卫哨站”进入塔防，完成后返回营地刷新材料、任务和战绩。

Player 的热更路径如下；Editor 使用已编译程序集，默认启用 YooAsset 编辑器模拟模式。

```text
Unity 场景中的 GameEntry
  → await ResourceManager.InitializeAsync(resourceMode, token)
  → enableHotUpdate：HotUpdateManager.HotUpdateAsync
      → 资源远程更新：ResourceManager.DownloadAsync
      → enableHotGame：HotUpdateManager.StartHotGameAsync
      → 否则：GameEntry.StartGameAsync
  → Game 初始化公共 Manager、读取 Luban 表、调用 ClientFlow
```

`GameEntry` 是场景入口和启动顺序的 owner：在 Inspector 配置热更与资源模式开关，持有启动取消令牌并直接调用 `ResourceManager.InitializeAsync(resourceMode, token)`。启用 HotUpdate 时，再由 `HotUpdateManager` 选择资源/代码流程；资源不可用时停止，不提前启动 Game 或 HotGame。

| GameEntry 开关 | 默认值 | 作用 |
| --- | --- | --- |
| `enableHotUpdate` | `true` | 检查并下载资源更新；关闭时直接使用内置资源和编译代码 |
| `enableHotGame` | `true` | 资源更新后是否通过 HybridCLR 加载 HotGame DLL；Editor 始终使用编译代码 |
| `resourceMode` | `Game.Resource.ResourceMode.Online` | Online 允许远程资源；Offline 只使用内置资源 |
| `simulateResourcesInEditor` | `true` | Editor 优先使用资源模拟；关闭后执行真实资源文件系统配置，内置/远端来源还取决于模式和所选发行上下文。Player 不使用此模拟开关 |

`Offline` 直接使用 Player 内置 YooAsset Package，不检查远端；`Online` 通过 YooAsset Manifest 检查并下载缺失资源，失败时尝试内置 Package。资源模式不代表账号服务器已经登录，也不会自动连接业务服务器。

`ResourceManager` 负责 YooAsset、Package、Manifest、缺失资源下载、下载进度、版本就绪状态以及 Package 关闭/重置。`HotUpdateManager` 调用这一资源入口，并在资源准备完成后按固定地址读取 DLL/AOT 元数据、启动 HotGame。没有另一套发行选择或代码下载系统。

`GameEntry` 退出时先取消启动，再按 `HotUpdateManager → ResourceManager` 顺序释放，并转发应用暂停/焦点事件。`HotUpdateManager` 关闭 `HotGame`，后者集中释放其业务与其余 Manager；资源下载和日常资源引用仍由 `ResourceManager` 管理。

Online 的 `InitializeAsync` 只创建 YooAsset 和 DefaultPackage，远程 Manifest 与缺失资源由 `DownloadAsync` 处理；Offline 和 EditorSimulation 初始化会挂载本地清单。远程下载完成后才进入 Game/HotGame。启动界面显示 ResourceManager 提供的实际字节进度。


`HotGame` 是代码热更入口：初始化公共 Manager，并向主包报告当前 DLL 版本。具体游戏可以从这里调用自己的业务入口；框架启动链不固定调用 `ClientFlow`、营地或塔防。

普通 Game 和 HotGame 不默认创建场景管理器；业务需要场景时直接调用 ResourceManager 的加载/卸载入口。UI 保留可取消的 YooAssetUIAssetLoader 接线，由 UI 工厂管理窗口 prefab 引用和实例缓存。退出先关闭窗口并等待引用归还，再关闭资源包。Editor 使用已编译程序集；关闭 HotUpdate 时直接启动普通 Game。职责和验证见[场景与 UI 资源生命周期](Documentation/SceneUIResources.zh-CN.md)。

正式 Player 不包含命令行探针、验收动画、V0～V3 标记或测试专用启动参数，也不会在构建前临时向 `Assets` 注入运行时代码。热更验收使用正常发行配置构建的 IL2CPP 客户端，连接测试服务器与测试 CDN；服务器逐次发布资源或 HotGame DLL，客户端按正常启动流程下载并运行。`Game` 中的共享契约和更新步骤必须配套主包基线；已有 IL2CPP 主包必须重建，不能只发布业务 DLL。

## 海岛营地与塔防

塔防保留在 `Assets/Scripts/HotGame/TowerDefense` 作为可选业务示例，不属于 UnityPackages 通用框架，也不再由 GameStarter 启动入口自动运行。换其他游戏时从普通 Game 或 HotGame 接入自己的业务模块，继续复用资源、UI、数据和网络能力。

首次打开可执行 `Tools → Novorizon → GameStarter → Prepare Startup Font` 同步启动及公共 TMP 字体。打开 `Assets/Scenes/Bootstrap.unity` 并 Play，日志先出现 `PLAYER_PAGE_READY`，出征后出现 `TOWER_DEFENSE_READY forest-diorama-1`。也可用 `Create Prototype Scene` 创建独立场景，它仍通过 AOT GameEntry 进入同一业务流程。

当前加载 14 张表：8 张战斗配置、主题/旅程任务/等级 3 张、营地等级/营地任务 2 张和原 Example。营地有四个建设阶段，任务与塔防提供本地材料；头像打开玩家成长/旅程档案，出征准备展示关卡、波次和补给，确认后加载战场；关卡有 6 波、7 个固定建造位置、3 塔型、4 怪物型和 7 张强化卡。先选塔卡，才显示可建区域；部署后点击已有塔查看实际射程和升级。卡牌显示表中的品级与图标，抽取仍使用原单池权重。局内预告下一波敌人和奖励，手动/后台/失焦/返回确认暂停相互独立；新出征使用新种子，重开保留原种子。

地图是 imagegen 生成的低多边形台地式 2D 预渲染图，包含砂岩道路、池塘和木桥。出生位置、关卡目标和建造数据随 Luban 表与地图 JSON 发布。固定 55° 正交相机呈现 3D 石塔、蓝顶基地和怪物，UI 使用松绿、铜金九宫格面板和 3×3 图标图集。所有文字使用 TMP。图片与动态 SDF 字体通过 YooAsset 加载，每次加载引用由对应业务在使用结束后归还，资源按 maps/ui/fonts 分类。字体许可随包保留在 `Assets/StreamingAssets/ThirdPartyLicenses/Noto-CJK.txt`。3D 使用简单几何体占位，正式模型由用户通过 Meshy 提供。移动真机和最终性能尚未验收。

当前玩法、输入链路、布局截图和真实 Unity 验收范围见[交付记录](Documentation/TowerDefense/Delivery.zh-CN.md)。原生表现由 `Game.Editor.TowerDefenseValidation.Run` 验证；带 `--novorizon-phone-layout` 可检查 19.5:9 编辑器横屏布局。当前没有真实登录或发奖后端，Editor 图形验收不代表手机真机、IL2CPP 或声音已通过。

## Luban 与设置

| 内容 | 路径 |
| --- | --- |
| 普通表和翻译表的 Excel 与表定义 | Data/Luban/Data、Data/Luban/Defines |
| 热更表代码 | Assets/Scripts/HotGame/Generated/Data，Game.Data.Generated 程序集 |
| YooAsset 表数据和清单 | Assets/Datas/Luban |
| 音量/按键设置 | Assets/Scripts/Game/GameSettings.cs |

生成表关闭 autoReferenced，AOT 不引用 cfg.Tables。表结构可在现有 AOT 能力与程序集拓扑范围内随补丁更新。表已通过 YooAsset 字节加载器接好，不需逐表注册：

```csharp
var row = DataManager.Get<cfg.Tables>().TbExample.Get(1);
GameSettings.SetMasterVolume(0.8f);
GameSettings.SetGroupVolume(AudioGroup.Music, 0.5f);
await GameSettings.RebindAsync("Move", 0);
```

在 **Luban → 表工具** 打开表工具。

1. 在「更新配置」中选择操作。登记新表时选 Excel，工具读取 `##var` 和 `##type`，用文件名生成表名和行类型，并优先选择 `id` 或 `key` 作主键。同步字段时选已登记的 Excel，工具按文件路径匹配表。移动或重命名后，选择「更新 Excel 路径」，先选已登记的表，再浏览到新的 Excel。点「查看改动」后点「确认更新」。只改数据行可以直接导出。
2. `Data/Luban/luban.conf` 同时包含普通表和翻译表，生成的 `cfg.Tables` 中也包含 `TbTranslation`。在「导出」中独立勾选二进制、JSON、C#，点「浏览…」可以更改输出目录。GameStarter 默认把二进制写入 `Assets/Datas/Luban`，把配套 C# 写入 `Assets/Scripts/HotGame/Generated/Data`。
3. 点「仅校验」或「导出」。二进制导出默认生成预读清单。仅查看数据时选 JSON，游戏仍使用原来的二进制加载流程。导出成功后 Unity 自动刷新并显示脚本编译结果。

用专用子目录存放不同配置和格式的输出。工具在 `Library/LubanEditor` 中记录自己发布的产物，后续导出可清理已删除表的旧产物；上一次导出前留下且未被登记的 C# 和 JSON 需要核对后手动清理。XML 同步支持普通、单行表头。带继承或共享结构的表按原 XML 定义维护。

设置在音频和输入初始化后恢复，修改、后台、失焦和退出时保存。手动修改设置后才替换无效存档。

## 构建与发行

Tools → Novorizon → GameStarter：

- **2. Build Resources** 构建当前平台的 YooAsset 资源。
- **3. Build New Player** 生成代码资源、构建内置 YooAsset Package 和 IL2CPP Player。
- **4. Export Update** 编译 HotGame DLL，并构建包含普通资源、DLL 和 AOT 元数据的同一个 YooAsset 更新包。

输出在 `Artifacts/Publish/assets/<app>/<platform>/DefaultPackage/`。先上传 Bundle 与 Manifest，最后替换 YooAsset 版本指针。下载根为 https://15000.top/game-updates/（443），游戏 TCP 为 15000.top:22370，统一配置在 `HotUpdateReleaseConfiguration`。模板不自动连接业务服务器。AOT、契约和程序集拓扑发生不兼容变化时需重建主包。

## 更新与维护

```sh
python3 Tools~/sync-packages.py --ref 5bf37118c412ce6f188340fe75661e54c0d91515
python3 Tools~/verify.py --dotnet /path/to/dotnet
```

固定 Git 标签不会自动更新。模型回归不代替 Unity 导入、图形或 IL2CPP；原生结果按验收环境生成的日志和报告核对。导入包示例只用于验证副本，不提交回模板。

DLL 和 AOT 补充元数据现已纳入 YooAsset 同一资源版本，默认先统一下载全部缺失资源，再校验并加载代码。构建、职责与上传顺序见 [统一下载](Documentation/UnifiedDownloads.zh-CN.md)，原 UnityWebRequest 实现保存在 [备份分支](Documentation/UnityWebRequestBackup.zh-CN.md)。
