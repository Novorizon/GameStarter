# 场景与 UI 资源生命周期

## 本工程的代码证据

实际导入实现位于 `Packages/com.novorizon.framework*`。本次核对了它们与 `Assets/Plugins/UnityPackages/Packages` 中对应实现的 SHA256，SceneManager、ResourceManager、ResourceManager.Assets、YooAssetSceneLoader、UIManager、UIInstanceFactory 和 UIDestructionObserver 内容一致。没有修改任一 SDK 副本。

`GameSceneManager` 只是 `Game.Framework.Scenes.SceneManager` 的别名。它串行执行 Load/Unload、设置活动场景、记录所管理场景、发布事件；取消等待不打断已启动的原生操作。它属于通用框架服务，不包含营地、塔防或业务跳转规则。

`ResourceManager.CreateSceneLoader()` 检查包就绪后创建 `YooAssetSceneLoader(package)`，适配 `ISceneLoader`。适配器独立记录 SceneHandle，卸载失败保留句柄；Dispose 不擅自释放仍加载的场景，YooAsset 的 sceneUnloaded 回调负责归还。它不只是一个无状态函数转发。

GameStarter 的 GameEntry 和 HotGame 之前只初始化/释放场景管理器，没有 Load/Unload 消费者。现在删除这两处默认装配、释放和别名，不提供替代服务。项目已不依赖 CreateSceneLoader；package API 的删除应由 UnityPackages 任务处理。

有需要的业务可配对使用 `ResourceManager.LoadSceneAsync(location, mode)` / `UnloadSceneAsync(scene)`：资源管理器等待原生加载完成，记录地址和 SceneHandle，卸载时等待原生结果，失败保留记录；Shutdown 等待已有加载并卸载持有的场景，再退役 Package。该入口不是 SceneManager 的全局串行队列替代品，业务仍须明确切换顺序。直接使用 YooAsset 时则由调用方按 SceneHandle 契约负责卸载，不能混用两套所有权。

## UI 选择

`UIManager → UIInstanceFactory → ICancellableUIAssetLoader → ResourceManager.LoadAssetAsync<GameObject>`。工厂持有 prefab、实例及缓存记录，ResourceManager 持有每次加载的 AssetHandle；两次返回同一个 Unity 对象仍是两份引用。

| 方案 | 本工程的实际代价与结论 |
| --- | --- |
| UI 管窗口 prefab 生命周期 | 已有导航、缓存、重复打开、取消与延迟销毁处理。保留此方案，业务负责打开/关闭和业务数据。 |
| 业务预加载后传实例 | 当前工厂按路径创建视图，没有实例接管入口；需要新增所有权转移协议并重复处理取消、缓存和销毁，不采用。 |
| UIManager 直接调用 ResourceManager/YooAsset | UI 程序集目前只依赖 Core、Unity 和 uGUI；这样会改变 SDK 依赖与发行边界，不在项目里分叉实现。 |

保留 `YooAssetUIAssetLoader` 的三个方法：传递窗口取消令牌，取得一次资源引用，配对 Release。SDK 的 DelegateUIAssetLoader 不支持取消令牌，替换会失去及时取消能力。适配器本身不持有另一套句柄或缓存，没有引入 AssetLease/ResourceScope。

关闭窗口不等于立即释放：选择缓存的窗口保留实例与 prefab；清缓存或销毁时先登记 UIDestructionObserver，再 Destroy。实际销毁触发 ReleaseEntry，随后调用 ReleasePrefab。未实例化就取消的成功加载立即归还；晚到结果由工厂继续跟踪并归还。

UI 工厂不单独加载图集。prefab 的依赖随其资源引用保留；业务显式加载的图片、字体、Sprite/图集由取得它们的业务配对 `ResourceManager.Release(asset)`。`SpriteAtlasManager.atlasRequested` 自动绑定没有逐窗口卸载通知，ResourceManager 将这类句柄持有到统一清理。

Unity 没有规定所有游戏必须使用一种 UI Manager。按资源使用者组织生命周期是本工程的设计判断；底层依据是加载/释放配对、普通 Instantiate 不增加资源系统引用，实例存活时不能提前释放 prefab 依赖。参见 [Unity 资源内存管理](https://docs.unity.cn/Packages/com.unity.addressables%401.21/manual/MemoryManagement) 和 [加载与实例化引用](https://docs.unity.cn/Packages/com.unity.addressables%401.19/manual/LoadingAddressableAssets.html)。这些原则不意味着本项目采用 Addressables。

## 退出修复

此前 `UIManager.Release()` 只请求 Destroy，随后资源包就立即清理，可能早于 prefab 引用归还。现在普通 Game 在 Release 前捕获 UI 实例；HotGame 则由 HotUpdateManager 在调用 IGame.Shutdown 前捕获。同步关闭 Manager 后，等待该 UI 实例已有的 `ShutdownAsync()`，最后等待 `ResourceManager.ShutdownAsync()`。

UIManager 的 ShutdownAsync 不调用 ThrowIfUnavailable，Release 后仍能返回未完成的工厂关闭任务；工厂等到 pendingOpens、pendingLateLoads、pendingDestructions 和实例记录全部清空才完成。入口和热更管理器都保存关闭 Task，重复 ShutdownAsync 返回同一个任务；同步 Dispose 触发清理，可控退出等待任务。退出异常在保存的任务内部记录，无 async void、阻塞等待或固定帧延时。

本次修改包含主包代码，发行应重建 Player，不能把新增的 HotUpdateManager.ShutdownAsync 当作已有 V0 主包具备的接口。未修改 HotGame 版本号、代码清单、link.xml、CDN 配置或 Rabbit 验收资源。

## 验证

- Unity 2022.3.62f1 本机 batchmode 导入/脚本编译通过，退出码 0，日志 `Artifacts/SceneUI-compile.log`。沙箱用户首次因许可证不足中止，随后使用已授权本机账户编译成功。
- `dotnet run --project Verification~/SceneUI/SceneUI.csproj -c Release`：使用生产 HotUpdateManager、UIManager/工厂和 Unity 行为模型，下载与 ResourceManager 是测试边界。覆盖 UI 单例 Release 后等待、延迟 Destroy、晚到加载、每次 prefab 只释放一次、资源关闭顺序、重复关闭复用 Task。
- 静态核对：Game/HotGame 不再调用场景服务；UI 适配的取消链与引用配对保持；自动图集责任未改变。
- 模型测试不等于真实 Unity 帧生命周期、IL2CPP 或 V0～V3 CDN 验收。本次未重新执行这些验收；原有完成记录不扩展为本次的通过声明。
