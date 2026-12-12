# YooAsset 统一热更流程

`HotUpdate` 包含普通资源热更和 `HotGame` 代码热更。DLL、AOT 补充元数据、Luban 数据、美术和配置都作为同一个 YooAsset `DefaultPackage` 的资源发布。客户端不再读取独立的 `release.json`，也没有发行选择、签名、回退记录或第二套代码下载器。

## 固定启动流程

```text
GameEntry
  → ResourceManager.InitializeAsync(resourceMode)
  → enableHotUpdate ? HotUpdateManager.HotUpdateAsync() : 使用内置资源
  → 远端不可用时由 GameEntry 调用 ResourceManager.ReinitializeAsync(Offline)
  → HotUpdateManager.StartHotGameAsync()
  → HotGame.InitializeAsync()
```

- `enableHotUpdate` 关闭时，Player 使用内置 YooAsset 资源包中的 HotGame DLL 和 AOT 元数据。
- `enableHotUpdate` 开启时，YooAsset 先更新资源，再从可用的资源包读取 HotGame DLL 和 AOT 元数据。远端资源不可用时，`GameEntry` 切换到内置包。
- Editor 直接启动已编译的 `HotGame`。`simulateResourcesInEditor` 决定 YooAsset 是否使用编辑器模拟模式。

YooAsset 根据远端 Package Manifest 与本地缓存判断文件是否缺失。它不需要判断某个文件是美术资源还是 DLL；二者都按资源地址、哈希和缓存状态处理。只有资源全部准备完成后，`StartHotGameAsync` 才读取代码资源。

## 模块职责

`ResourceManager` 只封装 YooAsset：

- 初始化、重置和关闭 `DefaultPackage`；
- 通过 `ReinitializeAsync` 重置后按指定模式重新初始化；
- 更新 Package Manifest；
- 下载当前版本缺失的全部资源；
- 提供下载进度和资源加载/释放接口。

`HotUpdateManager` 只协调本项目的固定热更流程：

- 调用 `ResourceManager.DownloadAsync`；
- 从 `HotUpdate/code.json` 读取固定代码地址；
- 读取 AOT 元数据和 HotGame DLL 字节；
- 调用 `HotGameLoader` 并持有返回的 `IGame`；
- 向启动画面提供进度并在退出时关闭 HotGame。

`GameEntry` 决定资源准备方式。资源就绪后，它调用 `HotUpdateManager` 启动 `HotGame`。游戏模块由 `HotGame.InitializeAsync` 统一初始化。

## IGame 与反射

`IGame` 是主包和游戏代码之间的生命周期契约，只定义 `InitializeAsync` 和 `Shutdown`。它替代官方示例中把入口 `Type` 直接 `AddComponent` 到 GameObject、再依赖 `MonoBehaviour.Start` 的做法。它不替代 DLL 加载和入口类型查找。

HotGame 启动时仍需执行一次：

1. `Assembly.Load` 加载每个 HotGame 程序集；
2. `Assembly.GetType` 找到配置的入口类型；
3. `Activator.CreateInstance` 创建入口；
4. 后续通过 `IGame` 直接调用，不再使用 `MethodInfo.Invoke`。

这些操作只在启动时发生一次，对帧率没有实际影响。普通业务运行阶段是正常的接口调用。

## 代码资源地址

构建工具固定生成：

```text
HotUpdate/code.json
HotUpdate/AOT/<assembly>.dll.bytes
HotUpdate/HotGame/<assembly>.dll.bytes
```

`code.json` 只保存入口类型、AOT 元数据地址和 HotGame 程序集地址。资源版本、下载和缓存完全由 YooAsset 管理。

每次 `LoadAssetAsync<T>` 成功都会持有一份 YooAsset 引用；用完调用 `ResourceManager.Release(asset)`。场景使用 `ResourceManager.CreateSceneLoader()`。

## 构建与发布

Tools → Novorizon → GameStarter：

- `2. Build Resources` 构建当前平台的 YooAsset 包。
- `3. Build New Player` 生成 AOT 元数据与首版 HotGame DLL，打入内置 YooAsset 包，再构建 IL2CPP Player。
- `4. Export Update` 编译新的 HotGame DLL，构建包含全部普通资源和代码资源的 YooAsset 更新包，输出到 `Artifacts/Publish/assets/<app>/<platform>/DefaultPackage/`。

上传时先传 Bundle 和 Manifest，最后替换 Package 的版本指针。`resourceCdnUrl` 必须指向 `DefaultPackage` 目录。AOT API、主包契约或热更程序集依赖拓扑发生不兼容变化时，仍需发布新 Player。

## 失败处理

远端资源不可用时，`HotUpdateManager` 把失败结果返回 `GameEntry`。`GameEntry` 再调用 `ResourceManager.ReinitializeAsync(ResourceMode.Offline, token)` 尝试使用 Player 内置资源，并在成功后把当前资源模式改为 `Offline`。资源仍不可用则停止启动并显示错误。DLL 已经由 CLR 加载后不能在同一进程卸载或换版，因此代码加载失败不会继续尝试另一套 DLL，用户下次启动时重新走完整流程。
