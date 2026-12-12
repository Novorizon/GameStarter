# GameStarter 与 UnityPackages 的协作

[GameStarter · UnityPackages](codex://threads/01a1baa5-b83d-7812-8ff6-0e0498fdc2bd) 维护通用包、包版本、依赖闭包、聚合目录及发行；本对话维护 GameStarter、具体业务和 Unity 接入验收。GameStarter 有需求时先交接，不同时在 SDK 中实现另一份修改。

## 交接方法

有实际问题或接口需求时，以 SDK 仓库的 Issue 或 PR 作为持久需求记录。需求尚不明确时先提供下面的信息，避免仅说“改一下初始化”。双方确认接口语义后，SDK 维护方交付 PR 与固定 SHA；GameStarter 再升级、验证并反馈结果。

应用具备跨对话发送工具时，可以直接把需求发给包方。若采用需求队列，两个对话应约定何时检查未关闭项。

```text
现象与重现：具体触发条件、输入、日志；哪些是已验证事实。
当前输入：GameStarter 提交、SDK SHA、Unity 版本、平台和资源模式。
期望行为：先后顺序、错误和取消如何处理；哪些工作不得提前执行。
所需接口：签名、参数、返回值、状态语义及资源归属。
兼容要求：旧接口如何处理，是否影响 AOT/主包基线、数据或发行格式。
验收条件：模型回归与真实 Unity 分开说明，需要哪些通过证据。
交付：SDK PR、固定 SHA、变更说明、测试结果和未验证项。
```

等待 SDK 时，本项目继续处理不依赖新接口的业务、界面、数据和接入准备。接口尚未交付的部分明确标注等待，不靠测试桩或临时分叉宣称已完成。

### GPU Animation 仅保留 URP

- 当前 GameStarter 使用 URP，项目资源中未找到对 GPU Animation 两个 Built-in shader GUID 的引用。SDK 包仍并列提供 Built-in 与 URP shader。
- SDK 待交付：移除 GPU Animation 的 Built-in shader 和对应示例材质或配置，保留 URP Lit、Unlit 和现有运行时 API。将包内示例与文档统一到 URP，复用仍被 URP shader 使用的共享 HLSL。
- 验收使用 Unity 2022.3 与 URP 14。核对材质和 Samples 的 shader 引用，并验证 URP 下基本播放、单次动作、批量实例和阴影。交付固定 SDK SHA 后更新 GameStarter 的包引用。

### 合并 Framework 程序集并重命名 Ability 编辑器程序集

- `Game.Framework.Core` 已直接使用 Unity 的 API。将 `Game.Framework.Unity` 的源码并入 `Game.Framework.Core`，保留脚本 GUID、命名空间和公开接口，并同步 ECS、UI、YooAsset 适配、GpuAnimator 与包内示例等程序集的引用。
- 将 `Game.Ability.Editor.Odin` 程序集改名为 `Game.Ability.Editor`。保留编辑器限制和 `ODIN_INSPECTOR` 条件，缺少 Odin 时继续提供安装提示。
- GameStarter 当前加载的 SDK checkout 提交为 `526345540f23ea5934f271108447166dcccf6473`。拿到新 SDK 固定提交后，同步 `Game`、`Game.Editor`、`Game.HotUpdate` 以及 HybridCLR 类型保留配置，在 Unity 2022.3.62f1 验证编译。

## 已完成的接入基线

启动与资源管理最初在 [UnityPackages PR #15](https://github.com/Novorizon/UnityPackages/pull/15) 和 [GameStarter PR #18](https://github.com/Novorizon/GameStarter/pull/18) 接入。当前主工程的调用顺序如下。

| 阶段 | 接口与约束 |
| --- | --- |
| 资源系统初始化 | `ResourceManager.InitializeAsync(resourceMode, token)`；Online 只创建 YooAsset/Package，Offline 和 EditorSimulation 挂载本地清单 |
| 更新执行 | 主包 `Game.HotUpdateManager` 先更新唯一的 YooAsset Package，再按固定地址读取代码资源 |
| 内容下载 | `ResourceManager.DownloadAsync(options, token)` 更新 Manifest、下载缺失资源并提供进度和就绪状态 |
| 离线选择 | `HotUpdateManager` 返回远端失败结果，`GameEntry` 调用 `ResourceManager.ReinitializeAsync(Offline)` 使用 Player 内置 Package |
| 退出 | GameEntry 取消本次启动，由主包管理器先关闭业务模块，再释放 ResourceManager |

当前 HybridCLR 接口固定在 SDK 提交 `9990bc8d739e13b70cdbb00cb8282a4397eb75c8`。该版本提供 `IGame`、`HotGameLoader` 和固定的 `HotGameCodeLayout`；资源仍由 YooAsset 模块管理。

## 主包管理器直调热更模块

调用链是 `GameEntry → Game.HotUpdateManager → ResourceManager / HotGameLoader`。`ResourceManager` 更新一个 YooAsset Package；成功后，主包管理器从 `HotUpdate/code.json` 读取 AOT 元数据和 DLL 地址，再调用 `HotGameLoader.LoadAndStartAsync`。SDK 补充 AOT 元数据、加载 DLL、创建实现 `IGame` 的入口并等待它报告就绪。返回的 `IGame` 由主包管理器负责关闭。

项目采用确定流程，不再由 SDK 选择发行，不再维护 `HotUpdateSession`、`SelectedRelease`、签名清单、失败发行记录或代码独立缓存。YooAsset 自己负责版本 Manifest、文件哈希、缺失下载和缓存。已经加载的程序集仍留到进程退出。

GameStarter 的业务 UI 使用 TMP，图片、字体和数据通过 YooAsset 管理。未来接入多语言等包时，需要核对 TMP 绑定与字体资源的适配；不能仅因为 SDK 提供 Legacy Text 示例就把业务 UI 改回 Legacy Text。

## 平台 SDK 第一阶段

Google Play 和 App Store 发行 checkout 固定 Unity IAP `5.5.0`。当前已安装穿山甲的工程使用 Android API 24 和 iOS 13.0 作为最低版本。Unity IAP 直接编入 `Game.HotUpdate`。`GameStarter.PlatformServices` 编译 AppLovin、穿山甲、Adjust 和 Firebase 适配器，按 Player Settings 中的宏启用。归因快照及 Analytics、Auth 和 Firebase 的通用接口由 `Game` 编译。厂商产品按各发行 checkout 安装。

`GameStarter.PlatformServices` 是 HybridCLR 热更程序集，由 `HotGame` 显式调用。它在 `Game.HotUpdate` 之前加载，依赖的厂商 SDK 由主包提供。`HotGame` 在 Unity 主线程初始化平台服务，启用 Adjust 时调用 `AdjustManager.Create()` 并持有实例。未选渠道、未提供配置或不支持的平台上保持服务关闭，广告尚无加载、展示或奖励调用。

`Game` 中的 Firebase 接口和数据类型、Analytics 管理器、归因快照及 Auth 管理器都可以在没有厂商 SDK 时编译。实际调用 Firebase、归因或平台登录时，由发行配置启用对应适配器和其厂商 SDK。`Game.Editor` 中的 Firebase 配置工具检查已安装的 DLL 并同步编译符号。

| 发行目标 | 内购 | 广告 |
| --- | --- | --- |
| 国内 Android | 等待发行方确认目标商店。项目固定依赖 Unity IAP，渠道商城接线按目标商店确认。 | 国内穿山甲，Android `com.pangle.cn:mediation-sdk:7.8.1.4` |
| Google Play | Android 运行时自动选择 | AppLovin MAX Unity `8.6.6` |
| App Store | iOS 运行时自动选择 | 根据 iOS 发行区域选择穿山甲 `Ads-CN/BUAdSDK:7.8.1.1` 或 MAX Unity `8.6.6` |

### Adjust 发行配置

GameStarter 安装的是官方 Adjust Unity SDK **5.8.2**，提交为 `add1627c6df6996565cc4374ed3cc813a9002a95`。当前已接通 Android／iOS 适配器和游戏生命周期，`AdjustManager` 的 App Token 和 Event Token 待填写，游戏业务也尚未接入同意、转化和首次记账的上报调用。 [Adjust Unity 接入指南](https://dev.adjust.com/en/sdk/unity/)

#### 使用入口

- 启用 `ENABLE_ADJUST` 时，热更入口 `HotGame` 通过可空的 `HotGame.Attribution` 持有 `AdjustManager`。采集开启后，安装与会话由 Adjust SDK 记录。业务读取 `CurrentAttribution` 获取快照，订阅 `AttributionChanged` 接收变化。Editor 或当前端 App Token 为空时，`HotGame.Attribution` 为空。关闭宏时整个入口随 `AdjustManager` 一起排除。
- 需要用户同意的发行保持 `CollectOnStartup` 关闭。同意后在 Unity 主线程调用 `HotGame.Attribution?.SetCollectionEnabled(true)`，撤回后传 `false`。在选定的业务成功点调用 `LogEvent`；启用账号关联时，登录后调用 `SetUserId`，登出传 `null`。账号随手工事件发送。
- 内购由业务确认首次记账后调用 `LogRevenue`，传入可信金额、币种和带商店区分的交易 ID。补单和恢复购买复用服务端的订单去重结果。开发包通过会话、事件结果日志和 Adjust Sandbox 验证到达，`AcceptedBySdk` 表示本地已交给 SDK。 [Adjust 收入和去重](https://dev.adjust.com/en/sdk/unity/features/events/#event-deduplication)

#### 配置位置与影响

| 位置 | 配置及影响 |
| --- | --- |
| `Assets/Scripts/HotGame/PlatformServices/Adjust/AdjustManager.cs` | 按 Android、iOS 填 App Token 和业务事件到 Event Token 的映射。测试使用 `Sandbox`，正式发行切换到 `Production`。 |
| 同一处的三个采集字段 | `CollectOnStartup` 决定是否立即启动采集，`CollectAdvertisingIdentifiers` 决定 Adjust 是否读取 IDFA／Google 广告 ID，`AllowThirdPartySharing` 决定 Adjust 的第三方共享设置。三项默认为关闭。 [ATT 配置](https://dev.adjust.com/en/sdk/unity/features/att/) · [第三方共享设置](https://dev.adjust.com/en/sdk/unity/features/privacy/#third-party-sharing-for-specific-users) |
| `Adjust → AppView` | 平台、应用标识、App Token 和 Event Token 由这里管理。实际投放时在 Adjust 配置目标渠道和链接。 [平台配置](https://help.adjust.com/en/article/platforms-ios-android-amazon-microsoft) · [事件配置](https://help.adjust.com/en/article/add-events) |
| `ProjectSettings/ProjectSettings.asset` | `ENABLE_ADJUST` 控制 `AdjustManager.cs` 全文件和 `HotGame` 中对应入口的编译。当前记录在 Android、iPhone 和 Standalone，Standalone 这一项用于 Editor 编译。只有 Android／iOS Player 会初始化 Adjust。 |
| `Assets/Scripts/HotGame/HotGame.cs` 和 `Assets/Scripts/HotGame/PlatformServices/Adjust` | 前者提供业务入口并管理生命周期，后者保存配置并调用 Adjust API。`Assets/Scripts/HotGame/PlatformServices/GameStarter.PlatformServices.asmdef` 管理官方 Adjust SDK 的程序集引用。 |
| `Assets/Plugins/Adjust` | 厂商文件、Prefab 和 Android／iOS 构建处理器均在这里。当前通过 Assets 导入，`Packages/manifest.json` 和 `Packages/packages-lock.json` 没有 Adjust 条目。厂商 Prefab 可在 Project 窗口查看原生构建选项，初始化由 `HotGame` 调用。 |
| `Assets/Plugins/Adjust/Editor/AdjustSettings.asset` | 官方 Inspector 首次使用时生成，用于保存原生构建设置。Android 可能改写已有的 `Assets/Plugins/Android/AndroidManifest.xml`，没有自定义 manifest 时处理导出产物。iOS 导出后可能修改 Xcode 工程、`Info.plist` 和链接的框架。启用 IDFA 时，发行权限流程还需提供 ATT 提示和用途说明。Android SDK 的 manifest 设置默认启用 `AD_ID`，应按发行决定核对最终合并 manifest。 [Adjust 构建设置](https://dev.adjust.com/en/sdk/unity/#6-build-your-app) |
| `Assets/Plugins/Adjust/Native/Editor/Dependencies.xml` | 声明 Android `adjust-android:5.8.1`、`installreferrer:2.2` 和 iOS `Adjust` Pod 5.8.1。由 `Assets/ExternalDependencyManager` 中的 EDM4U 1.2.190 解析。这份解析器也供穿山甲、AppLovin MAX 和 Firebase 使用。 [EDM4U 1.2.190](https://github.com/googlesamples/unity-jar-resolver/releases/tag/v1.2.190) |

#### 停用与移除

1. **当前会话暂停采集。** 在 Unity 主线程传入 `SetCollectionEnabled(false)`。下一次启动由发行配置和同意流程决定采集状态。
2. **后续某个平台停用。** 清空 `AdjustManager.cs` 中对应平台的 App Token。新包运行时跳过该平台的 Adjust 初始化，厂商文件和原生构建处理器仍在项目中。已发行包沿用自身的配置。
3. **从后续发行包移除 Adjust。** 先从 Android、iOS 和 Standalone 的脚本定义中移除 `ENABLE_ADJUST`，再从 `GameStarter.PlatformServices.asmdef` 移除 `AdjustSdk.Scripts` 引用。之后通过 Unity Project 窗口移除 `Assets/Plugins/Adjust` 及其目录元数据。项目封装可保留供下次启用，关闭宏后 `AdjustManager` 和 `HotGame` 中的调用点都不会编译。
4. **清理构建残留。** 保留共享 EDM4U 和其他 SDK 的依赖声明。有过 Android Resolve 时，在移除 Adjust 声明后重新 Resolve，检查导出的 Gradle 依赖和合并 manifest。自定义 manifest 若先前被 Adjust 写入，按归属清理专用的 `com.adjust.sdk.AdjustReferrerReceiver`；公共权限和 Install Referrer 由剩余渠道的实际依赖决定。iOS 重新导出到空目录，检查 Podfile 和链接产物。若曾启用 Adjust 的 Google ODM 扩展，检查是否有遗留的 `Assets/Adjust/Editor/AdjustGoogleOdmDependencies.xml`。 [EDM4U Android 解析说明](https://github.com/googlesamples/unity-jar-resolver#android-resolver)
5. **验证移除。** 确认 Unity 脚本导入和编译通过，目标平台导出没有 Adjust 专属原生产物。涉及发行验收时，按该发行目标检查仍在使用的广告、Crashlytics 和支付。

### 内购与广告配置

- 项目包清单和锁文件固定 `com.unity.purchasing@5.5.0`。Google Play 发行配置需将最低版本设为 API 23 或更高，因为 IAP 5.5.0 的构建处理会加入 Billing 9.0.0。
- 内购需要平台应用标识、商店商品 ID 与商品类型、逻辑商品 ID 映射。游戏账号登录后调用 `IapManager.Instance.InitializeAsync`，传入当前渠道的商品表和服务端为该玩家分配的稳定 `Guid`。`Store` 按运行平台选择商店，`IapManager` 通过 `NetworkManager.RequestAsync` 在共享连接上提交验单。退出账号时调用 `IapManager.Release()`。服务端验证商品、交易和玩家归属，并按商店与交易 ID 持久化幂等发货结果。对已确认的订单同步已购权益。
- 登录后异步调用 `InitializeAsync` 连接商店、拉取商品并补单，游戏进场流程独立推进。商城根据 `IsReady`、`IsBusy` 和商品的 `CanPurchase` 启用购买。点击时调用 `Purchase`，返回 `Pending` 表示已提交。商城通过 `PurchaseFailed` 接收取消或失败，通过 `PurchaseDeferred` 接收延迟付款，通过 `OrderProcessed` 获取订单处理结果。iOS 的恢复购买入口调用 `RestoreAsync`。`OutcomeUnknown` 表示商店结果待查询，`Unconfirmed` 表示已发货、仍在等商店确认。两种状态均可通过 `RecoverAsync` 查询。 [Unity IAP 安装与初始化](https://docs.unity.com/en-us/iap/set-up-in-app-purchasing)
- 每个发行 checkout 只安装一种广告原生依赖。编译符号只控制 C# 适配器，切换渠道时也要移除上一渠道的 SDK、解析产物、Gradle 依赖及 iOS 包声明，再检查导出依赖。
- 国内发行使用穿山甲直连。Android `7.8.1.4` 的 AAR、OkHttp、Okio 和 Java 桥接在 `Assets/Plugins/Pangle/Android`。iOS 桥接在 `Assets/Plugins/Pangle/iOS`，EDM4U 从 `Assets/Plugins/Pangle/Editor/PangleDependencies.xml` 解析 `Ads-CN/BUAdSDK` `7.8.1.1`。在目标平台开启 `ENABLE_PANGLE`，在 `Game.PlatformServices.Pangle.AdManager` 填本端 App ID、激励和全屏插屏广告位 ID。取得隐私同意后调用 `Game.PlatformServices.Pangle.AdManager.Instance.Initialize`，传入同意状态和可选的奖励用户标识。iOS 发行还需确认 SKAdNetwork 和隐私清单。 [穿山甲 Android](https://www.csjplatform.com/supportcenter/5397) · [穿山甲 iOS](https://www.csjplatform.com/supportcenter/28721)
- 海外发行使用 `Assets/Plugins/AppLovin` 下的 MAX `8.6.6`，通过 **AppLovin > Integration Manager** 配置真实 SDK Key，在目标平台开启 `ENABLE_APPLOVIN`。在 `Game.PlatformServices.AppLovin.AdManager` 填本端激励和插屏广告位 ID。在 Unity 主线程调用 `Game.PlatformServices.AppLovin.AdManager.Instance.Configure`，传入隐私同意状态和可选的奖励用户标识。使用 MAX 托管同意流程时，`privacyConsent` 传 `null`。 [MAX 安装指南](https://support.applovin.com/en/max/unity/overview/integration)
- 广告管理器在 Unity 主线程使用。未启用的广告位 ID 可以留空。用 `LoadAsync` 初始化 SDK 并预加载，检查 `IsReady` 后调用 `ShowAsync`。业务调用所用渠道的 `AdManager`。穿山甲撤回同意时调用 `SetPrivacyConsent(false)`，退出由单例基类清理。AppLovin 在撤回同意或退出时由调用方调用 `AdManager.Release()`。广告等待超时后可以继续游戏，原生广告仍在展示时暂缓下一次展示。`ShowAsync` 成功代表广告关闭，`RewardEarned` 单独通知奖励，账号奖励由服务端验奖和发放。

### 穿山甲管理

当前工程已安装原生 SDK，Android 和 iOS 启用了 `ENABLE_PANGLE`。穿山甲 `AdManager` 源码已存在，但游戏启动、场景和热更业务尚未接入调用；项目内也没有单独的广告配置资产。安装状态、是否请求广告、是否包含在发行包中要分别检查。

| 文件或目录 | 负责什么 | 移除穿山甲时 |
| --- | --- | --- |
| `Assets/Plugins/Pangle` | Android SDK 及其 OkHttp、Okio 依赖、Android/iOS 桥接、iOS CocoaPods 声明及对应 `.meta` | 整目录及其 `.meta` 一起移除。其他 SDK 如需 OkHttp 或 Okio，由其依赖配置提供。 |
| `Assets/Scripts/HotGame/PlatformServices/Pangle` | GameStarter 的穿山甲 `AdManager` 和原生回调接收 | 随业务调用一起撤下。也可保留为可选源码，移除编译符号后跳过穿山甲源码。 |
| `Assets/Scripts/Editor/PangleAndroidBuild.cs` | 在 Android 导出时保留供 JNI 调用的穿山甲桥接类 | 随穿山甲移除。 |
| `ProjectSettings/ProjectSettings.asset` | Android、iOS 的编译符号，以及所有 SDK 共用的系统最低版本 | 移除 `ENABLE_PANGLE`。Android API 和 iOS 版本按该发行包剩余 SDK 的最高要求决定。 |
| `Assets/ExternalDependencyManager` | 项目共用的原生依赖解析器，Adjust、Firebase 等也使用 | 保留。重新解析余下依赖。 |

基础广告请求不需要 Pangle SDK Key 或 API Token。当前 Android、iOS 的 App ID、激励视频代码位 ID、全屏插屏代码位 ID 写在 `Assets/Scripts/HotGame/PlatformServices/Pangle/AdManager.cs` 的六个空常量中，填好后重新构建；没有 Inspector 或远端配置。Unity 的 Android application ID、iOS Bundle ID 要和后台应用对应，真实隐私同意状态从游戏客户端的启动隐私界面取得。`rewardUserId` 是可选的游戏账号标识，不是登录 token。服务端激励回调属于可选项：启用时在穿山甲激励代码位填写 HTTPS 回调 URL，Security Key 只放 GameServer。当前 GameStarter 尚未实现 GameServer 回调验签，Android 透传字段也待改成官方要求的 JSON，因此暂时不能启用账号资产的服务端验奖。游戏和热更使用项目自己的广告接口，厂商类型留在 `PlatformServices/Pangle`；配置缺失或广告关闭时游戏照常启动。

**临时停用**时暂停业务广告调用。玩家撤回同意时，接入组件对现有实例调用 `SetPrivacyConsent(false)`。当前尚无业务调用，已处于不请求广告的状态。`ENABLE_PANGLE` 控制 C# 编译，原生文件和 CocoaPods 声明仍会参与发行集成。

**完整移除**时先撤掉激励按钮和插屏触发点，再按表移除专属文件和两个平台的 `ENABLE_PANGLE`。用新目录导出 Android 和 iOS，确认最终依赖中没有穿山甲 AAR、Java/iOS 桥接和 `Ads-CN/BUAdSDK`，并检查其他 SDK 的依赖仍在。继续使用 Firebase 14.1.0 的发行需要 Android API 24 和 iOS 15。当前 iOS Player Settings 为 13.0，包含 Firebase 的 iOS 发行需要单独对齐。 [Firebase Unity 平台要求](https://firebase.google.com/docs/unity/setup)

### Crashlytics 发行配置

- 当前工程使用官方 `FirebaseCrashlytics_14.1.0.unitypackage` 中的 Firebase App 与 Crashlytics。SDK 文件放在 `Assets/Plugins/Firebase`，复用 `Assets/ExternalDependencyManager` 的 EDM4U `1.2.190`。官方设置窗口的图标保留在 Unity 固定查找的 `Assets/Editor Default Resources/Firebase`。该 SDK 要求 Android API 24+、iOS 15+。iOS Firebase 依赖通过 Swift Package Manager 使用 Firebase Apple SDK `13.1.1`。 [Google Unity 包存档](https://developers.google.com/unity/archive) · [Firebase Unity 版本说明](https://firebase.google.com/support/release-notes/unity) · [Unity 特殊目录规则](https://docs.unity3d.com/2022.3/Documentation/Manual/SpecialFolders.html)
- 把与目标应用 ID 对应的 `google-services.json` 或 `GoogleService-Info.plist` 放入发行工程的 `Assets/`，可以使用子目录。切到目标平台后，用 **Novorizon > Platform SDKs > Synchronize installed Firebase SDKs** 同步 Assets 或 UPM 安装的产品。构建前检查启用的 SDK、版本一致性、最低系统版本和应用 ID。热更入口启动后，移动端会异步初始化 Crashlytics 并按 `FirebaseManager.CrashlyticsReportUncaughtExceptionsAsFatal` 设置未捕获 C# 异常的分类，游戏启动独立进行。主动记录非致命异常使用 `FirebaseCrashlytics.LogException`。 [Crashlytics 安装指南](https://firebase.google.com/docs/crashlytics/unity/get-started)
- Firebase 发行包的原生配置默认关闭 Analytics 采集，启用 Crashlytics 时也默认关闭其采集。采集由发行同意流程显式开启，SDK 的运行时设置会跨启动保留。发行验收检查最终合并的 Android manifest 或最终应用的 iOS Info.plist，并验证首次安装、同意后的重启和撤回同意。启用 Messaging 的渠道会写入 FID 登记配置并关闭自动注册，由业务调用 `RegisterAsync`。 [Android 原生开关](https://firebase.google.com/docs/crashlytics/android/customize-crash-reports) · [iOS 原生开关](https://firebase.google.com/docs/crashlytics/ios/customize-crash-reports) · [FCM Unity 配置](https://firebase.google.com/docs/cloud-messaging/unity/get-started)
- 当前安装的 `AppDependencies.xml` 和 `CrashlyticsDependencies.xml` 指向 `Assets/Plugins/Firebase/m2repository`，已移除官方包附带的两条 Android `firebase-analytics:24.0.0` 声明。重新导入同版本时，在 Android Resolve 前运行 `python Tools~/prepare-crashlytics-android.py`。清理旧解析产物并重新 Resolve，在导出工程执行 `gradlew.bat :launcher:dependencies --configuration releaseRuntimeClasspath`，确认保留 Crashlytics、Crashlytics NDK 和所需的 `firebase-measurement-connector`、`firebase-config-interop`，同时排除 `firebase-analytics`、`play-services-measurement*`、Auth、Messaging 和 Remote Config 产品库。Android 真机崩溃上报通过前保持停用。

发行验收需检查 Android 合并 manifest 与 Gradle 依赖、iOS Info.plist 与链接产物，再用渠道设备核对沙盒验单、测试广告和 Crashlytics 报告入库。Android IL2CPP 使用 Firebase CLI 上传对应发行产物的符号，iOS 检查 Firebase 配置的 Xcode 符号上传步骤。确认测试报告中的堆栈已符号化。国内 Crashlytics 还需验证目标网络下的实际送达。 [发出并验证测试报告](https://firebase.google.com/docs/crashlytics/unity/get-started)

#### Firebase 文件与开关清单

当前 checkout 已安装 Firebase App 和 Crashlytics 14.1.0，Unity Editor 导入和脚本编译已通过。Android 和 iOS 均未启用 Firebase 编译符号，工程里还没有对应的配置文件，崩溃报告采集开关尚未接入业务。当前游戏登录、支付和广告流程独立于 Firebase。

| 管理项 | 文件或入口 | 影响范围 |
| --- | --- | --- |
| 厂商 SDK 和原生依赖 | `Assets/Plugins/Firebase/`。其中 `Editor/AppDependencies.xml` 和 `Editor/CrashlyticsDependencies.xml` 声明 Android Maven 与 iOS Swift Package 依赖。编辑器图标在 `Assets/Editor Default Resources/Firebase/`。 | 决定 Unity 导入哪些插件、移动端解析哪些依赖。清除 C# 编译符号后，SDK 中兼容目标平台的插件和原生依赖仍可能进入包。 |
| 应用标识和端别开关 | Unity 的 **Project Settings > Player**，对应 `ProjectSettings/ProjectSettings.asset`。目标组使用 `ENABLE_FIREBASE_APP` 和 `ENABLE_FIREBASE_CRASHLYTICS`。 | 两个符号控制对应的 C# 装配、Firebase 构建校验及采集默认值写入。包名、Bundle ID 和最低系统版本属于整个发行包，也影响其他 SDK。 |
| Firebase 项目绑定 | Android 用 `google-services.json`，iOS 用 `GoogleService-Info.plist`，放在 `Assets/` 或其子目录。按发行环境从 Firebase Console 获取，注册的应用 ID 与 Unity 一致。 | 决定报告归属的 Firebase 项目与应用。Android 生成的资源和 iOS 随包配置来自这些文件。 |
| 游戏接入 | `Assets/Scripts/HotGame/PlatformServices/PlatformServiceManagers.cs`、`Assets/Scripts/HotGame/PlatformServices/Firebase/`。通用接口在 `Assets/Scripts/Framework/Firebase/`。 | 当前 Crashlytics 只从 Android 和 iOS Player 异步启动。正式采集需要在 SDK 就绪后应用用户选择，并处理撤回。游戏启动独立进行。 |
| 构建检查与生成内容 | `Assets/Scripts/Editor/Firebase/FirebaseSdkSetup.cs` 按平台检查 SDK 与配置，并把采集默认值写入生成的 Android manifest 或 iOS `Info.plist`。 | 这些生成结果随出包重建。Firebase 官方工具还可能生成 `Assets/Plugins/Android/FirebaseApp.androidlib/` 和 `Assets/StreamingAssets/google-services-desktop.json`。 [Firebase 14.1.0 配置生成代码](https://github.com/firebase/firebase-unity-sdk/blob/v14.1.0/editor/app/src/GenerateXmlFromGoogleServicesJson.cs) |
| 共享依赖解析 | `Assets/ExternalDependencyManager/` 下的 EDM4U 1.2.190。 | Firebase、Adjust 和穿山甲共用。保留该目录及其他 SDK 的依赖声明。 |

启用某个平台时，先确认发行应用 ID、平台最低版本和 Firebase 文件，再用同步菜单开启该平台的符号。同步菜单按当前安装的 DLL 推导符号，临时关闭适配器后再运行菜单会把它重新打开。生产和测试使用不同 Firebase 项目时，在对应发行 checkout 放入匹配的配置，避免向错误的项目发送报告。

#### Firebase 停用与卸载

只暂停报告时，保留 SDK，通过 `FirebaseCrashlytics.SetCollectionEnabled(false)` 关闭采集。当前工程需先完成业务开关接入。临时关闭 GameStarter 的 Firebase 接入时，在目标平台只移除 `ENABLE_FIREBASE_APP` 和 `ENABLE_FIREBASE_CRASHLYTICS`，保留同一栏中的其他平台 SDK 符号。发行包需要完全去除 Firebase 时，执行以下步骤。

1. 在所有曾启用 Firebase 的目标组移除 Firebase 编译符号。保留游戏通用接口、Firebase 适配器和构建工具，便于以后恢复。若后续已有业务跨程序集直接调用 Firebase 类型，先解除这些引用。
2. 通过 Unity Project 窗口移除 `Assets/Plugins/Firebase/` 和 `Assets/Editor Default Resources/Firebase/`。移除属于此 SDK 的 Firebase 配置及已生成的 `FirebaseApp.androidlib/`、`google-services-desktop.json`、`Assets/Editor Default Resources/CrashlyticsSettings.asset`，连同对应的 `.meta`。保留 `Assets/ExternalDependencyManager/`、Adjust、穿山甲，以及其他 SDK 的文件。
3. 在 Android 构建环境重新执行 EDM4U 的 **Force Resolve**。用新目录导出，检查 Firebase App 与 Crashlytics 的依赖已从 Gradle 依赖树消失，同时核对其他 SDK 的依赖仍存在。iOS 重新导出 Xcode 工程并检查 Firebase Swift Package 引用。共用的 Gradle 模板和生成目录保留其他 SDK 的配置。 [EDM4U 原生依赖解析](https://github.com/googlesamples/unity-jar-resolver#android-resolver)
4. 等待 Unity 导入和脚本编译。检查变更只涉及 Firebase 专属文件、目标组的 Firebase 符号和预期的解析结果。包名、Bundle ID 和最低系统版本按发行渠道与其他 SDK 的要求决定。卸载后重新发包，玩家更新到新版本后才会使用移除 Firebase 的构建。

新增或升级 SDK 时，可以沿用同样的清单。把厂商文件、游戏接入和发行配置的改动分别记录，带上固定版本、影响的平台、共享依赖、生成产物和验证结果，方便逐项撤回与复查。

## 启动验收和退出

Player、IL2CPP 和热更验收使用正常发行配置构建的正式客户端，不导入运行时探针，不传测试专用参数。客户端连接测试服务器和测试 CDN，按正式启动流程检查版本、下载资源、加载 HotGame；验收结果来自正常日志和玩家可见的实际业务变化。Editor 检查只能作为开发期辅助，不能替代正式客户端与测试服务器联调。

启动 token 在 Player 和 Editor 都使用。入口退出、被销毁或主动释放时取消本次启动，异步操作恢复后不得继续初始化服务、加载代码或发布 Ready。切后台、关闭普通界面或重开战斗不自动取消整个入口；后台事件仍按业务约定保存设置。取消不会强制中断不支持取消的原生操作，其清理完成仍由资源管理器跟踪。

## 避免环境与版本冲突

同一路径名称不证明两个对话位于同一运行实例；本地笔记也不保证另一个对话可见。交付以 Git 提交、Issue 和 PR 链接为准。

同一环境中并行开发时，各自使用独立 checkout/worktree 和分支。Unity 的 Library、资源导入、构建与许可证进程按实际运行实例处理，不共用同一个正在打开的 Unity 项目目录。一个仓库的分支切换不能作为另一个对话的通知方式。

包版本、聚合目录和新发行标签由 SDK 维护方统一安排，已发布标签不移动。GameStarter 不自行发布补丁包标签；升级时记录 SDK SHA、必要的主包重建要求以及实际验收范围。
