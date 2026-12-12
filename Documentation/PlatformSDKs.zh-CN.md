# GameStarter 第三方 SDK 接入与移植记录

每个模块的接入对话维护自己的章节。安装、代码、编译配置或打包步骤发生变化后，在交付时同步记录。更新前读取当前文档，按章节修改，保留其他模块的内容。

从本项目移植到其他项目时，按对应章节的顺序安装依赖、迁移项目改动、配置凭据和接入业务，再逐项验证。文档记录凭据的配置位置和取得方式。

各章节填写以下内容：

- **安装内容**写明官方来源、已安装版本、安装方式、包名或目录、平台，以及共享依赖。需要导入 `Assets` 的第三方 SDK 文件按 SDK 放在 `Assets/Plugins` 的各自子目录。项目自定义的 SDK 编译开关使用 `ENABLE_<SDK>`。
- **项目改动**逐项写明实际文件路径、改动内容和移植时所需操作。包含实际修改过的配置、程序集、宏、Android 或 iOS 构建设置和控制台配置。
- **代码调用**写明脚本、程序集、调用方、初始化时机、主要 API 和结果处理。给出一个能跑通该模块主要功能的最小调用例子。
- **使用与移植**按执行顺序列出安装、复制或重建文件、配置、业务接入和验证步骤。
- **验证状态**注明验证日期、目标平台、已通过的检查和待验证项。计划中的工作明确标为待做。

## Unity IAP

维护对话为 [GameStarter · Unity IAP 封装](codex://threads/01a23f09-6f39-79f3-9567-3e825e25daae)。

### 安装内容

- **已完成**：GameStarter 通过 Unity Package Manager 安装官方 `com.unity.purchasing@5.5.0`。Unity IAP 是项目的固定依赖。
- **官方建议**（Unity IAP 安装文档）通过 Unity Package Manager 的 Unity Registry 安装 `com.unity.purchasing`。 [官方安装说明](https://docs.unity.com/en-us/iap/set-up-in-app-purchasing#install-the-in-app-purchasing-package)
- **GameStarter 当前实现或项目约定** Google Play（Android）和 App Store（iOS）发行 checkout 固定 `5.5.0`，保留对应 manifest 和 lock。仅在其他附加 SDK 确需导入 `Assets` 时，放到 `Assets/Plugins/UnityIAP`，保留内部目录结构。
- **共享依赖**：UPM 根据包清单解析 `com.unity.ugui@1.0.0`、`com.unity.services.core@1.18.0`、`com.unity.services.deployment@1.7.2` 及 Unity 内置的 Android JNI、JSON 序列化和 UnityWebRequest 模块。5.5.0 的 Google Play 构建处理会加入 Google Play Billing `9.0.0`。

### 项目改动

- **GameStarter 当前实现或项目约定** 内购代码位于 `Assets/Scripts/HotGame/UnityIap/`，直接由热更程序集 `Game.HotUpdate` 编译。`IapManager.cs` 负责初始化、购买和补单，`IapManager.Server.cs` 负责向 GameServer 发送验单请求。项目通过包清单和锁文件固定 Unity IAP 版本，官方 Unity IAP SDK 随主包提供。
- **GameStarter 当前实现或项目约定** `Assets/Scripts/Editor/HotUpdate/GameBuild.cs` 发现并排序热更程序集。目标项目沿用 HybridCLR 时纳入对应构建和加载流程。目标项目可以把适配器编入 Player 业务程序集，沿用其自身的构建流程。
- **GameStarter 当前实现或项目约定** `ProjectSettings/ProjectSettings.asset` 当前为 Android API 24、iOS 13.0。平台和验单方式对最低版本的限制见「使用与移植」。

### 代码调用

- **SDK 或平台强制**（本项目选用的脚本式 Google Play / App Store 接入）先通过 Unity IAP 连接商店、获取对应商品，才能为该商品发起购买。 [Unity 初始化流程](https://docs.unity.com/en-us/iap/set-up-in-app-purchasing)
- **官方建议** Unity 建议在新购买前查询和处理已有订单，首次查单属于建议步骤。 [Unity 查单说明](https://docs.unity.com/en-us/iap/set-up-in-app-purchasing#fetch-purchases)
- **GameStarter 当前实现或项目约定** `IapManager` 使用 `Singleton<IapManager>`，首次读取 `Instance` 时创建。游戏账号登录成功后调用 `IapManager.Instance.InitializeAsync`，传入当前渠道的商品表和服务端分配的稳定 `Guid`。`Store` 在创建时按运行平台取得 Unity IAP 的 `StoreController` 并订阅其回调，iOS 使用 App Store，Android 使用 Google Play。首次初始化连接商店、加载商品并查单。补单时，商店已就绪就直接查单。退出账号时调用 `IapManager.Release()`。生产登录初始化、真实发货和真机验收待接入。
- **GameStarter 当前实现或项目约定** 商城调用 `IapManager.Purchase(productId)`，`Store` 调用 Unity IAP 的 `StoreController.PurchaseProduct(product)`。返回 `Pending` 表示已提交购买请求。商城处理即时返回的其他状态，例如 `Busy` 或 `ProductUnavailable`。
- **GameStarter 当前实现或项目约定** 后续取消或失败由 `PurchaseFailed` 通知，延迟付款由 `PurchaseDeferred` 通知。Unity IAP 送达付款凭证后，`IapManager` 处理订单并通过 `OrderProcessed` 通知商城。正常购买和补单共用这个订单处理入口。
- **GameStarter 当前实现或项目约定** `PurchaseFailed` 的第二个参数直接使用 Unity IAP 的 `PurchaseFailureReason`。商城收到 `UserCancelled` 时关闭购买等待，收到 `ProductUnavailable` 时可提示商品不可购买。Google Play 返回 OK 却没有附带购买记录时，商城收到原始原因 `PurchaseMissing`，客户端主动查单。本地等待付款结果超时或商店断线时，商城通过 `PurchaseOutcomeUnknown` 收到通知。商城所在程序集需引用 `Unity.Purchasing` 才能使用该枚举。
- **Unity IAP 订单术语** `PendingOrder` 表示已付款、商店订单信息已送达客户端，但客户端尚未调用 `ConfirmPurchase` 确认。这里所说 Google Play「已发货」是指购买结果/订单信息已送到客户端，不是 Google Play 向游戏发放了虚拟商品。`ConfirmedOrder` 表示商店确认客户端已处理该订单。`DeferredOrder` 表示交易仍在等待完成或审批，例如等待家长批准。`FailedOrder` 是购买失败回调携带的对象，不是成功订单列表中的一种状态。
- **GameStarter 当前实现或项目约定** 玩家可能已在 Google Play 完成付款，但客户端没收到付款结果或订单信息。此时客户端没有 `PendingOrder` 可处理，无法仅凭本地回调断定付款失败。GameStarter 将这类本地结果记为 `OrderStatus.OutcomeUnknown`，触发查单；如果之后商店返回订单，再按正常凭证验单和发货流程处理。
- **SDK 或平台强制**（Apple App Store，可恢复商品）游戏必须提供恢复购买的方式。**GameStarter 当前实现或项目约定** iOS 恢复按钮接 `RestoreAsync`，入口可以放在商城或设置页。 [Apple App Review 3.1.1](https://developer.apple.com/app-store/review/guidelines/#in-app-purchase) · [Unity 恢复购买](https://docs.unity.com/en-us/iap/restore-purchases)

**可选做法或 GPT 建议** 以下以「永久去广告」为例。渠道客户端在登录成功后执行第一段，`storeSku` 来自渠道商品表。`SetPurchaseEnabled`、`ShowIapStatus` 和 `onOrderProcessed` 由商城实现，项目可使用已有的按钮状态和提示组件。

```csharp
var catalog = new[]
{
    new StoreProduct("remove_ads", storeSku, StoreProductKind.NonConsumable)
};

var iap = IapManager.Instance;
iap.OrderProcessed += onOrderProcessed;
iap.PurchaseFailed += onPurchaseFailed;
iap.PurchaseOutcomeUnknown += onPurchaseOutcomeUnknown;
iap.PurchaseDeferred += onPurchaseDeferred;
OrderStatus initStatus = await iap.InitializeAsync(catalog, accountToken, sessionToken);
var product = iap.Products.FirstOrDefault(item => item.Id == "remove_ads");
SetPurchaseEnabled(iap.IsReady && !iap.IsBusy && product?.CanPurchase == true);
ShowIapStatus(initStatus);
```

商城实现并订阅上面的事件处理函数，在订阅方释放时退订。玩家点击购买按钮时直接调用下列代码。

```csharp
OrderStatus status = iap.Purchase("remove_ads");
if (status != OrderStatus.Pending)
{
    ShowPurchaseStatus(status);
}
```

**GameStarter 当前实现或项目约定** `Store` 监听回前台和商店重连，`IapManager` 会在当前购买结束后查单。商城可调用 `RecoverAsync()` 主动补单，商店连接或查单失败时也通过该入口重试。`HotGame.Shutdown` 负责游戏退出时释放 IAP。切换账号时，游戏统一释放当前状态和各个 Manager，再回到登录界面。新账号登录后创建新的 `IapManager`，每个实例只调用一次 `InitializeAsync()`。

**GameStarter 当前实现或项目约定** 购买返回 `OutcomeUnknown` 后，商城可以提供「查询订单」并调用 `RecoverAsync()`。只有在提示上一笔仍有可能扣款、且玩家明确选择再次购买后，商城才调用 `RetryPurchaseAsync(productId, viewToken)`。入口会先查单和处理同款已有订单，商店有待付款订单时返回 `Deferred`，重新发起支付时返回 `Pending`。商城用 `OrderProcessed` 展示真正处理完成的交易。当前商城按钮待接入。

**可选做法或 GPT 建议** 初始化不可用时禁用购买按钮。`RetryRequired` 可提示历史订单待重试，按钮按 `IsReady`、`IsBusy` 和 `CanPurchase` 更新。购买成功、取消和结果未知分别显示成功、关闭提示和提供订单查询入口。`Unconfirmed` 时可先刷新已落库的权益，等待商店确认。

**GameStarter 当前实现或项目约定** `IapManager.VerifyAsync` 通过 `NetworkManager.RequestAsync<IapVerifyResponse>((int)MessageId.IapVerify, request, deadline.Token)` 提交凭证。`NetworkManager` 管理连接、超时和响应匹配，GameServer 校验请求的游戏账号和订单归属。客户端收到 `Granted` 后才调用 Unity IAP 确认。客户端协议、登录和验单代码均由 `Game.HotUpdate` 编译。**SDK 或平台强制**（Google Play Billing、Apple StoreKit）履约后完成商店确认或结束交易。**可选做法或 GPT 建议** 也可以由服务端调用商店 API 确认，选用时需同步调整 GameStarter 当前的客户端确认流程。 [Google 处理购买](https://developer.android.com/google/play/billing/integrate#process) · [Apple 完成交易](https://developer.apple.com/documentation/storekit/transaction/finish%28%29) · [Apple 服务端完成交易](https://developer.apple.com/documentation/appstoreserverapi/finish-transaction)

每笔订单每轮最多请求 GameServer 三次，包含首次请求。`IapManager` 为每次验单设置 5 秒的取消时限，该时限或网络请求超时后重试同一交易凭证。连续三次超时返回 `VerificationTimedOut`。断线、发送失败、协议层拒绝或无效响应立即返回 `RetryRequired`，留待下次补单。业务回复为 `Granted` 时继续处理订单，为 `Rejected` 时返回 `VerificationRejected` 并结束该笔订单的处理，为 `Retry` 时返回 `RetryRequired`。退出游戏账号会取消当前等待。

### 使用与移植

1. **Unity 开发核对发行工程。** **GameStarter 当前实现或项目约定** 在 **Window → Package Manager → In-App Purchasing** 和包清单中确认 `5.5.0`。确认支付代码进入 `Game.HotUpdate`。
2. **发行负责人配置商品。**
   - **SDK 或平台强制**（Google Play，一次性买断商品）在 **Play Console → Monetize with Play → Products → One-time products** 建 SKU，填写名称、售价和销售地区，启用 **Buy** 购买选项。 [Google 一次性商品](https://support.google.com/googleplay/android-developer/answer/16430488?hl=en)
   - **SDK 或平台强制**（Apple，付费内购）在 **App Store Connect → Business** 确认付费协议生效并填写收款与税务资料。为对应 App 创建商品，设置 Product ID、本地化、价格和地区。 [Apple 内购设置](https://developer.apple.com/help/app-store-connect/configure-in-app-purchase-settings/overview-for-configuring-in-app-purchases/)
   - **可选做法或 GPT 建议** 首轮各配置一个「永久去广告」非消耗品，便于验收恢复购买。若首发只售消耗品，可先用该商品验收发货和确认，待有可恢复商品再验收恢复流程。
3. **Unity 开发配置 Player。**
   - **SDK 或平台强制** Android 的 Package Name 和 iOS 的 Bundle Identifier 要匹配各自商店应用。签名以目标渠道为准，Apple 还需核对 Xcode 的 In-App Purchase capability。Unity IAP 5.5.0 所用的 Google Play Billing 9.0.0 要求 Android API 23 或更高。 [Google Billing 测试与包名](https://developer.android.com/google/play/billing/test) · [Unity Billing 9 最低版本说明](https://docs.unity.com/en-us/iap/troubleshoot-iap-unity-2022) · [Apple 签名和内购配置](https://developer.apple.com/help/app-store-connect/configure-in-app-purchase-settings/overview-for-configuring-in-app-purchases/)
   - **SDK 或平台强制**（iOS，选择 StoreKit 2 / JWS 时）StoreKit 2 从 iOS 15 起可用。**可选做法或 GPT 建议** 若服务端只验 JWS，发行最低版本设为 iOS 15 或更高。若保留 iOS 13/14，则补 StoreKit 1 收据验证并验收。 [Unity StoreKit 版本说明](https://docs.unity.com/en-us/iap/upgrade-to-iap-v5)
   - **GameStarter 当前实现或项目约定** Android 当前用 API 24。采用本项目 HybridCLR 热更布局时，为目标 Player 重新生成 AOT 元数据和桥接，并核对适配器进入发布产物。普通 Player 集成可按目标项目自己的构建流程处理。
   - **可选做法或 GPT 建议** 本地商品表加平台原生商店可以跳过 UGS 链接。启用 Unity 收入报告或 Unity 本地 Google 收据验证时，再按所选功能配置 Google Play 公钥。GameServer 的 Google Developer API 凭据单独配置。 [Unity 本地目录与云项目](https://docs.unity.com/en-us/iap/set-up-in-app-purchasing#link-your-project-and-enable-the-iap-service) · [Google 公钥用途](https://docs.unity.com/en-us/iap/add-a-google-license-key-to-your-project)
4. **服务端开发接通验单和发货。**
   - **官方建议** 对由游戏服务端发放的权益，在服务端验证凭证后发货。Google 路径用购买 token 查询 Google Play Developer API，Apple StoreKit 2 路径验证 Apple 签名的 JWS。 [Unity 服务端验单](https://docs.unity.com/en-us/iap/receipt-validation) · [Google 查验交易](https://developers.google.com/android-publisher/api-ref/rest/v3/purchases.productsv2) · [Apple 验证签名交易](https://developer.apple.com/documentation/AppStoreServerAPI/simplifying-your-implementation-by-using-the-app-store-server-library)
   - **SDK 或平台强制**（选用对应 API 时）调用 Google Play Developer API 需要 OAuth 授权及对应 Play Console 权限。调用 App Store Server API 需要用 Apple 密钥签发请求 JWT。**官方建议** GameServer 调 Google API 可使用服务账号。 [Google API 授权](https://developers.google.com/android-publisher/getting_started) · [Apple 服务端 API 认证](https://developer.apple.com/documentation/appstoreserverapi)
   - **GameStarter 当前实现或项目约定** 在 GameServer 接收已登录玩家的验单请求，校验应用、商品和玩家归属，按交易幂等发货并落库。同一笔交易重试仍返回 `Granted`，权益只发放一次。账号 GUID 的生成、返回和核对见[内购账号标识](Game/ServerIntegration.zh-CN.md#内购账号标识)。
5. **客户端开发接登录和商城。** **GameStarter 当前实现或项目约定** 客户端发送请求的代码已实现，生产登录初始化、商城调用和 GameServer 验单处理器待接入。协议见 `Assets/Scripts/HotGame/Protocol/GameServerRead.proto`。把游戏商品 ID 映射到各渠道 SKU，再接购买和恢复入口。**可选做法或 GPT 建议** 用现有商城组件展示商店价格和购买状态，商店不可用时游戏仍可进场。 [GameServer 消息约定](Game/ServerIntegration.zh-CN.md#gamestarter-当前接入)
6. **发行和 QA 验收。** **官方建议** Android 开发测试用 License Testing，安装方式可选内部测试轨道或授权测试账号侧载同包名版本。Apple 用 Sandbox 账号配开发签名真机包，或用 TestFlight 测试。**GameStarter 当前实现或项目约定** 发行前用目标 IL2CPP Player 验证商品展示、正常购买、取消、超时后查单与手动重试、迟到订单、同账号重连、账号切换、发货后确认失败的重投，以及 iOS 恢复购买。完成以位于正确账号的交易只发货一次、商店完成确认且玩家看到权益为准。 [Google Play 测试方式](https://developer.android.com/google/play/billing/test) · [Apple Sandbox 测试](https://developer.apple.com/help/app-store-connect/test-in-app-purchases/overview-of-testing-in-sandbox) · [Apple TestFlight 测试](https://developer.apple.com/help/app-store-connect/test-a-beta-version/testing-subscriptions-and-in-app-purchases-in-testflight/)
7. **发行负责人提交正式版本。** **SDK 或平台强制**（Apple，首次提交该类型的内购）把内购和新 App 版本一起提交审核。**可选做法或 GPT 建议** 正式发布后，以目标地区的生产渠道打开商城核对商品是否可见、价格是否正确。 [Apple 内购提交规则](https://developer.apple.com/help/app-store-connect/manage-submissions-to-app-review/submit-an-in-app-purchase)

### 验证状态

- **已验证，2026-12-04，Windows / Unity 2022.3.62f1**：当前共用工程完成 Editor 导入和脚本编译，进程退出码为 0。由于共用工程未启用 Unity IAP，另引用本机现有的 Unity IAP 5.5.0 `Unity.Purchasing.dll` 独立编译支付契约、管理器和适配器，结果为 0 个警告、0 个错误。共用工程日志见 `Logs/UnityIapDefine-Compile.log`。
- **单例改动验证，2026-12-04**：已打开的 Unity Editor 重新导入 `IapManager.cs` 并成功编译 `Game.HotUpdate`。改动后的可选适配器独立引用 IAP 5.5.0 程序集编译通过。
- **客户端验单接线验证，2026-12-04**：已生成 `IapVerify` Protobuf 类型，Unity Editor 重新导入客户端并成功编译 `Game.HotUpdate`。GameServer 同编号处理器待接入，尚无端到端验单结果。
- **商店生命周期改动验证，2026-12-05**：共用工程的 Unity Editor 完成导入和脚本编译。引用 Unity IAP 5.5.0 独立编译合并后的内购程序集，结果为 0 个警告、0 个错误。
- **超时补单和会话改动验证，2026-12-05**：共用工程完成 Unity Editor 批处理导入及脚本编译，退出码为 0。Unity IAP 5.5.0 模块和 `Game.HotUpdate` 的支付接线已通过独立编译。购买与换号仍需在实际发行工程验收。
- **直接验单请求验证，2026-12-05**：安装 Unity IAP 5.5.0 的 GameStarter 工程完成 Unity Editor 批处理导入及脚本编译，退出码为 0。GameServer 验单处理器待接入，端到端验单待验证。
- **内购接线简化验证，2026-12-05**：移除 IAP 的登录连接 ID 和业务客户端中的内购调用后，Unity Editor 批处理导入及脚本编译通过，退出码为 0。
- **2026-12-06，Windows / Unity 2022.3.62f1**。商店类改名为 `Store`，每个实例创建一次控制器并订阅一次回调。Editor 已重新编译 `GameStarter.PlatformServices`，退出码为 0。日志见 `Logs/Store-Final-Editor-20261206.log`。
- **待验证，Android / iOS**：发行工程实际安装官方包之后的 Unity 编译、目标平台 IL2CPP/HybridCLR 构建、商店沙盒或测试轨道交易，以及真实游戏服务端验单、持久化发货和订单确认。当前编译结果覆盖 C# 接口和共用工程导入。

## Firebase

维护对话为 [GameStarter · Firebase](codex://threads/01a23f09-dc85-77a0-885d-552f5c412ff7)。各 Firebase 产品分别记录启用条件和依赖。

### 安装内容

- **GameStarter 当前实现或项目约定**。Android 和 iOS 发行安装了官方 `FirebaseCrashlytics_14.1.0.unitypackage` 中的 App 与 Crashlytics，位于 `Assets/Plugins/Firebase/`。**SDK 或平台强制**。官方设置窗口使用 Unity 的 `EditorGUIUtility.Load`，对应图标保留在 `Assets/Editor Default Resources/Firebase/`。 [官方 SDK 存档](https://developers.google.com/unity/archive) · [Firebase 14.1.0 图标加载](https://github.com/firebase/firebase-unity-sdk/blob/v14.1.0/editor/app/src/SettingsWindow.cs#L98) · [Unity 目录规则](https://docs.unity3d.com/2022.3/Documentation/Manual/SpecialFolders.html)
- **GameStarter 当前实现或项目约定**。复用 `Assets/ExternalDependencyManager/` 中的 EDM4U 1.2.190，Android 用它解析 Maven 依赖。**SDK 或平台强制**。Firebase Unity 14.1.0 的 iOS 依赖通过 Swift Package Manager 接入，对应 Firebase Apple SDK 13.1.1。 [Firebase Unity 版本说明](https://firebase.google.com/support/release-notes/unity)

| 产品 | 源码编译条件 | 当前状态 |
| --- | --- | --- |
| App | `ENABLE_FIREBASE_APP` | SDK 已安装；Standalone 已开启，Android/iOS 未开启 |
| Crashlytics | App 条件和 `ENABLE_FIREBASE_CRASHLYTICS` | SDK 已安装；Standalone 已开启，Android/iOS 未开启 |
| Analytics | App 条件和 `ENABLE_FIREBASE_ANALYTICS` | 待安装对应 SDK |
| Auth | App 条件和 `ENABLE_FIREBASE_AUTH` | 待安装对应 SDK |
| Remote Config | App 条件和 `ENABLE_FIREBASE_REMOTE_CONFIG` | 待安装对应 SDK |
| Messaging | App 条件和 `ENABLE_FIREBASE_MESSAGING` | 待安装对应 SDK |

### 项目改动

- 游戏统计通过 `PlatformServiceManagers.CreateAnalyticsAsync` 取得 `AnalyticsManager`，由账号或隐私流程控制采集开关。只有对应 Firebase 宏启用且 SDK 初始化成功时才装配 Firebase 后端。
- 账号流程通过 `PlatformServiceManagers.CreateAuthAsync` 取得 `AuthManager`，推送流程通过 `CreatePushMessagingAsync` 取得 `IPushMessaging`。对应 SDK 不可用时返回空。调用方持有并释放服务，由推送入口决定何时请求通知权限。
- 配置入口用 `PlatformServiceManagers.LoadRemoteConfigurationAsync` 传入项目默认值和缓存时长。开启 Remote Config 时，先设置默认值，再拉取并激活远程值。关闭 SDK 或初始化、拉取、激活失败时，业务通过同一个 `IRemoteConfiguration` 接口读取项目默认值。
- `Assets/Plugins/Firebase/Editor/AppDependencies.xml` 和 `Assets/Plugins/Firebase/Editor/CrashlyticsDependencies.xml` 指向 `Assets/Plugins/Firebase/m2repository`。`Tools~/prepare-crashlytics-android.py` 已移除官方包在这两个文件中的 Android `firebase-analytics:24.0.0` 声明。重新导入同版 Crashlytics 专用包时，在 EDM4U 解析前重做这两项调整。
- `Assets/Scripts/HotGame/PlatformServices/Firebase/` 放由 `GameStarter.PlatformServices` 编译的 Firebase 产品适配器。`Assets/Scripts/Framework/Firebase/FirebaseContracts.cs` 放通用契约。`Assets/Scripts/HotGame/PlatformServices/PlatformServiceManagers.cs` 接入移动端启动。
- `Assets/Scripts/Editor/Firebase/FirebaseSdkSetup.cs` 提供编译符号同步、构建前校验和原生默认值写入。它在启用 Firebase 的 Android 和 iOS 构建中检查 SDK、最低版本和应用 ID，并在导出的 manifest 或 `Info.plist` 中设置采集默认关闭。
- `ProjectSettings/ProjectSettings.asset` 对应 Unity Player Settings。当前 Android 最低 API 为 24，满足 SDK 要求。iOS 当前为 13.0，启用时需提升到 15 或以上。Firebase 配置文件尚未导入，Android/iOS 的 Firebase 符号尚未启用；当前只有 Standalone 开启 App 和 Crashlytics 符号。出包前需核对 Firebase Console 注册的应用与发行 ID 一致。

### 代码调用

- **官方建议**。使用 Firebase 产品前检查 SDK 依赖。**GameStarter 当前实现或项目约定**。启用 Crashlytics 的 Android 或 iOS Player 由 `HotGame.InitializeAsync` 调用 `PlatformServiceManagers.Initialize`，适配器异步调用 `FirebaseManager.InitializeAsync()`。调用方共用一个初始化任务，SDK 不可用时返回 `null`，游戏继续启动。按需初始化也可在第一次使用产品时做，但要先等同一个初始化任务成功。 [Firebase Unity 初始化指南](https://firebase.google.com/docs/unity/setup/#confirm_google_play_services_version_requirements)
- **GameStarter 当前实现或项目约定**。`FirebaseManager.CrashlyticsReportUncaughtExceptionsAsFatal` 默认为 `true`。启动入口按该设置将未捕获 C# 异常归为致命事件。发行包默认关闭采集，接入诊断设置后由游戏应用用户选择。**可选做法**。需要报告已捕获的异常时调用 `LogException(error)`。Firebase 也支持默认自动上报，采集策略由发行项目配置。 [Crashlytics 异常分类](https://firebase.google.com/docs/crashlytics/unity/get-started) · [官方采集开关](https://firebase.google.com/docs/crashlytics/customize-crash-reports?platform=unity#enable_opt-in_reporting)
- **可选做法**。在内部测试场景把按钮的 `On Click()` 绑定到下面组件的 `Send()`，也可以从已有测试菜单调用同一方法。组件所在程序集引用 `GameStarter.PlatformServices` 和 `Game.Framework.Core`，沿用两项 Firebase 编译条件。目标平台完成配置后，测试人员同意上报并触发调用。初始化失败时记录日志，成功时由设备 SDK 接收事件。重启后在 Firebase Console 确认入库。 [Crashlytics 非致命报告行为](https://firebase.google.com/docs/crashlytics/customize-crash-reports?platform=unity#report_exceptions)

```csharp
using System;
using Game.Framework.Firebase.Unity;
using UnityEngine;
using GameLog = Game.Framework.Logger;

public sealed class CrashlyticsTestButton : MonoBehaviour
{
    public async void Send()
    {
        try
        {
            if (await FirebaseManager.InitializeAsync() == null)
            {
                GameLog.Warn("Crashlytics test skipped: Firebase unavailable.");
                return;
            }

            var crashlytics = new FirebaseCrashlytics();
            crashlytics.SetCollectionEnabled(true);
            crashlytics.LogException(new InvalidOperationException("GameStarter Crashlytics test"));
        }
        catch (Exception error)
        {
            GameLog.Warn("Crashlytics test failed: " + error.GetType().Name);
        }
    }
}
```

### 使用与移植

当前 checkout 已安装 Firebase App 和 Crashlytics 14.1.0。Standalone 的编译符号已开启，但 Android/iOS 尚未启用；配置文件还未导入，Crashlytics 的用户采集选择也未接入。因此移动端发行包目前还不能使用 Firebase。下面按实际执行顺序列出配置到验证流程。

#### 先选需要的产品

| Firebase 产品 | 是否必需 | 适用场景和当前状态 | GameStarter 调用入口 |
| --- | --- | --- | --- |
| App | 使用任何 Firebase 产品都需要 | 提供 Firebase App 基础；当前已安装。 | `FirebaseManager.InitializeAsync()` |
| Crashlytics | 常用，按需 | 需要崩溃和异常报告时使用；当前已安装，移动端尚未启用和接入采集同意。 | `FirebaseCrashlytics.SetCollectionEnabled`、`LogException` |
| Analytics | 常用，按需 | 需要统计事件和使用情况时使用；对应 SDK 尚未安装。 | `PlatformServiceManagers.CreateAnalyticsAsync` |
| Auth | 按需 | 只有账号身份由 Firebase Authentication 提供时需要；对应 SDK 尚未安装。 | `PlatformServiceManagers.CreateAuthAsync` |
| Remote Config | 按需 | 需要不发新版就调整参数时使用；对应 SDK 尚未安装。 | `PlatformServiceManagers.LoadRemoteConfigurationAsync` |
| Messaging | 有推送需求时常用，非 Firebase 基础必需 | 需要 FCM 推送时使用；对应 SDK 尚未安装，并需配置目标平台推送能力。 | `PlatformServiceManagers.CreatePushMessagingAsync` |

#### 从配置到运行

1. **发行负责人核对应用 ID 和最低版本。** **SDK 或平台强制**。Firebase Unity 14.1.0 要求 Android 最低 API 24、iOS 15。当前 Android 已满足，iOS 启用前要从 13.0 提到 15 或以上。**GameStarter 当前实现或项目约定**。构建校验读取目标平台的 Unity Player Settings。已有正确的应用 ID 可以直接使用，也可由构建脚本在出包前写入。 [Firebase 平台要求](https://firebase.google.com/docs/unity/setup/#prerequisites) · [Android 最低版本变更](https://firebase.google.com/support/release-notes/unity)
2. **Firebase 项目管理员注册应用并下载配置，Unity 开发者导入。** **SDK 或平台强制**。在 Firebase Console 用最终发行包的应用 ID 注册对应平台。从 **项目设置 > 常规 > 您的应用** 选中对应应用，Android 下载 `google-services.json`，iOS 下载 `GoogleService-Info.plist`。Firebase Unity 14.1.0 的自动配置使用官方文件名，文件可放在 `Assets/` 或其子目录。**GameStarter 当前实现或项目约定**。Android 配置放在 `Assets/Plugins/Firebase/Config/Android/google-services.json`，iOS 配置放在 `Assets/Plugins/Firebase/Config/iOS/GoogleService-Info.plist`。构建校验仍搜索整个 `Assets/`，并核对 `package_name` 或 `BUNDLE_ID`。 [Firebase 应用注册](https://firebase.google.com/docs/unity/setup/#register_your_app_with_firebase) · [配置文件下载](https://firebase.google.com/docs/unity/setup/#add_firebase_configuration_files) · [14.1.0 查找实现](https://github.com/firebase/firebase-unity-sdk/blob/v14.1.0/editor/app/src/GenerateXmlFromGoogleServicesJson.cs)
3. **Unity 开发者安装所选产品并启用目标平台。** 只在选用 Analytics、Auth、Remote Config 或 Messaging 时，再导入对应官方 Unity SDK；当前 App 与 Crashlytics 已安装。切到 Android 或 iOS，运行 **Novorizon > Platform SDKs > Synchronize installed Firebase SDKs**，再确认目标组显示 `ENABLE_FIREBASE_APP` 及已安装产品对应的符号。该菜单按已导入的 DLL 同步宏，不代替后台配置或业务代码。Standalone 里的宏只影响 Standalone 编译，不会启用 Android/iOS。
4. **业务开发者接上诊断设置。** **GameStarter 当前实现或项目约定**。启动入口已有，采集选择待接入。SDK 就绪后，游戏在用户同意时调用 `SetCollectionEnabled(true)`，撤回时传 `false`。业务可通过现有诊断设置或该渠道的统一同意入口调用。 [官方按同意上报接口](https://firebase.google.com/docs/crashlytics/customize-crash-reports?platform=unity#enable_opt-in_reporting)
5. **构建人员出测试包并处理符号。** **GameStarter 当前实现或项目约定**。Android 通过 EDM4U 解析现有依赖，可用自动解析或 **Force Resolve**。核对最终 Android manifest 或 iOS `Info.plist` 的采集默认值为 `false`。**SDK 或平台强制**。Firebase Unity 14.1.0 的 iOS 发行用 Xcode 构建并解析 Firebase Swift Package。**官方建议**。为获得可读堆栈，Android IL2CPP 用当次包的符号运行 `firebase crashlytics:symbols:upload --app=<Firebase App ID> <符号路径>`，iOS 检查 Firebase 配置的 Xcode 符号上传步骤。 [EDM4U 解析方式](https://github.com/googlesamples/unity-jar-resolver#android-resolver) · [Firebase Unity 版本说明](https://firebase.google.com/support/release-notes/unity) · [官方符号上传步骤](https://firebase.google.com/docs/crashlytics/unity/get-started)
6. **测试人员确认真机报告。** **官方建议**。用测试包触发测试崩溃，在 Firebase Console 的 Crashlytics 页面核对报告和符号化堆栈。**可选做法**。也可用上面的按钮补验非致命上报。**GameStarter 当前实现或项目约定**。核对首次安装默认关闭、同意后的重启、撤回采集三个场景。 [Crashlytics 真机验收](https://firebase.google.com/docs/crashlytics/unity/get-started#step_5_force_a_test_crash_to_finish_setup)

**Messaging 的 ID 流程。** GameStarter 的 `InstallationRegistered` 事件传出 Firebase Installation ID（FID），不是用户登录 token；需要定向推送时，业务后端保存该 FID 并用服务端凭证调用 FCM。Firebase 正在用 FID 取代旧 FCM registration token，Unity 文档已将旧 token API 标为弃用。客户端无需手工填写发送凭证或服务器密钥。 [FCM Unity 注册与 FID](https://firebase.google.com/docs/cloud-messaging/unity/get-started) · [FCM 服务端凭证](https://firebase.google.com/docs/cloud-messaging/server-environment)

**GameStarter 当前实现或项目约定**。移植本项目接入时，可以复制 SDK、图标和 `.meta`，复用兼容的共享 EDM4U，迁移所需的适配器并按目标项目改接启动入口。**官方支持的替代方式**。也可用同版官方 UPM 包安装 App 和 Crashlytics。目标项目可以重用自己的构建工具和业务接线。移除时清理 Firebase 专属文件和符号，保留其他 SDK 共用的 EDM4U。 [Google Unity 包安装方式](https://developers.google.com/unity/instructions) · [停用与卸载步骤](SDKCoordination.zh-CN.md#firebase-停用与卸载)

### 验证状态

- **2026-12-04 已验证**。Unity 2022.3.62f1 完成 SDK 导入和整工程脚本编译，退出码为 0。宏改名后，整工程 Editor 编译再次通过，Android 和 iOS 的 Firebase 启动代码用官方 14.1.0 DLL 通过了单独的托管编译。已核对六个适配程序集与同步工具的符号一致。日志为 `Logs/FirebaseSdkInstall-Editor.log` 和 `Logs/FirebaseDefines-Editor.log`。
- **2026-12-04 静态化后已验证**。整工程 Editor 编译通过，六个 Firebase 适配程序集、启动入口和本节测试组件通过 Android 与 iOS 分支的独立托管编译。Editor 日志为 `Logs/FirebaseStatic-Editor.log`。
- **待做与待验证**。补齐发行应用 ID、对应的 Firebase 配置和业务采集开关，再启用各目标组的符号。Android Gradle 和 iOS Xcode 出包、真机上报、符号化和采集撤回行为待验收。

## AppLovin

维护对话为 [GameStarter · AppLovin](codex://threads/01a23f09-bdf6-7390-ab98-4dca53c5b9a3)。

### 安装内容

- **GameStarter 当前实现或项目约定**  Android 和 iOS 海外发行选用 MAX Unity `8.6.6` 的激励视频与插屏。官方 `.unitypackage` 已导入 `Assets/Plugins/AppLovin/MaxSdk`，并保留原始目录和 `.meta`。**可选做法**  AppLovin 同时提供 UPM 安装方式。 [8.6.6 发行包](https://github.com/AppLovin/AppLovin-MAX-Unity-Plugin/releases/tag/release_8_6_6) · [两种安装方式](https://support.applovin.com/en/max/unity/overview/integration)
- **SDK 或平台强制**  已选的 MAX Unity `8.6.6` 发行包依赖 Android 和 iOS 原生 SDK `13.6.4`。项目内 `Assets/Plugins/AppLovin/MaxSdk/AppLovin/Editor/Dependencies.xml` 声明相应的 Maven、CocoaPods 和 Swift Package 依赖。**GameStarter 当前实现或项目约定**  使用 `Assets/ExternalDependencyManager` 中已有的 EDM4U `1.2.190`。 [8.6.6 依赖版本](https://github.com/AppLovin/AppLovin-MAX-Unity-Plugin/releases/tag/release_8_6_6)

### 项目改动

- **GameStarter 当前实现或项目约定**  `Assets/Scripts/HotGame/PlatformServices/AppLovin/AdManager.cs` 中的 `AdManager` 继承 `Game.Framework.Singleton<AdManager>`，直接调用 `MaxSdk` 和 `MaxSdkCallbacks`。广告格式与结果定义在 `Assets/Scripts/Game/AdTypes.cs`。移植时也可沿用目标工程的广告入口，直接接 MAX API。
- **GameStarter 当前实现或项目约定**  `GameStarter.PlatformServices` 引用官方 `MaxSdk.Scripts`。`AdManager.cs` 用 `#if ENABLE_APPLOVIN` 控制编译，Standalone 已开启该宏，移动发行按目标组配置。
- **GameStarter 当前实现或项目约定**  当前 `.unitypackage` 布局下，Integration Manager 将 SDK Key 和 MAX 隐私配置保存到 `Assets/Plugins/AppLovin/MaxSdk/Resources/AppLovinSettings.asset`。该资产、各端选用的广告位和玩法配置均待补齐。

### 代码调用

- **SDK 或平台强制**  MAX Unity 要求在 Unity 主线程调用 SDK。使用项目自有的同意流程时，按 MAX 文档先完成该流程，再初始化 SDK。**官方建议**  满足初始化条件后尽早启动 MAX，给加载广告留出时间。 [MAX 初始化](https://support.applovin.com/en/max/unity/overview/integration) · [同意流程](https://support.applovin.com/en/max/unity/overview/terms-and-privacy-policy-flow)
- **GameStarter 当前实现或项目约定**  海外装配程序集引用 `GameStarter.PlatformServices`，在 `AdManager` 填写各端激励和插屏 Ad Unit ID，通过 `Game.PlatformServices.AppLovin.AdManager.Instance.Configure` 传入玩家隐私同意状态和可选的奖励账号 ID。首次 `LoadAsync` 初始化厂商 SDK。广告流程独立于游戏启动。退出或撤回同意时调用 `AdManager.Release()`。当前启动、场景和热更业务均尚未接入。
- **官方建议**  插屏放在关卡结束等自然停顿点。**可选做法**  下方示例用按钮触发激励、用关卡结束触发插屏，项目可选择其他适合玩法的触发点。 [激励格式](https://support.applovin.com/en/max/unity/ad-formats/rewarded-ads) · [插屏格式](https://support.applovin.com/en/max/unity/ad-formats/interstitial-ads)
- **GameStarter 当前实现或项目约定**  `IsReady` 可用于更新广告入口状态。`ShowAsync` 返回 `Succeeded` 表示广告已关闭，激励结果由 `RewardEarned` 转发 MAX 的奖励回调，`RevenuePaid` 转发展示收入。广告未就绪、无填充、取消或超时时，业务继续游戏。 [MAX 奖励回调](https://support.applovin.com/en/max/unity/ad-formats/rewarded-ads)

以下示例使用 GameStarter 的广告入口。先通过 Integration Manager 填入 SDK Key，再在 `AdManager` 填本端广告位 ID。`privacyConsent: null` 对应已在 Integration Manager 配好的 MAX 托管流程。项目自有流程传实际同意状态，当前实现收到 `false` 时停用广告请求。调用方在广告入口开放前预加载，在业务事件里展示，并由 `OnRewardEarned` 处理可能晚于关闭到达的奖励。

```csharp
using System.Threading;
using System.Threading.Tasks;
using Game.Ads;
using Game.PlatformServices.AppLovin;

var ads = AdManager.Instance;
ads.Configure(privacyConsent: null, rewardUserId: playerId);
ads.RewardEarned += OnRewardEarned;

Task<AdResult[]> PreloadAdsAsync(CancellationToken token) => Task.WhenAll(
    ads.LoadAsync(AdFormat.Rewarded, token),
    ads.LoadAsync(AdFormat.Interstitial, token));

Task<AdResult> OnRewardButtonClickedAsync(CancellationToken token) => ads.ShowAsync(AdFormat.Rewarded, token);

Task<AdResult> OnLevelEndedAsync(CancellationToken token) => ads.ShowAsync(AdFormat.Interstitial, token);

void StopAds() => AdManager.Release();
```

### 使用与移植

当前已就绪的是官方 MAX、共用的 EDM4U 和项目内的 `AdManager`。以下步骤用于启用海外发行，当前项目的 SDK Key、广告位、隐私流程、编译宏和玩法调用均待接入。

1. **发行负责人确认应用和渠道。** **SDK 或平台强制**  MAX 后台选择的 Android 包名或 iOS Bundle ID 须与目标应用一致。**GameStarter 当前实现或项目约定**  在海外 checkout 的 **Player Settings** 核对标识，海外装配 MAX，国内装配穿山甲。 [MAX 应用与广告位创建](https://support.applovin.com/en/max/max-dashboard/ad-units/create-an-ad-unit)
2. **MAX 后台管理员获取 SDK Key 并创建广告位。** **SDK 或平台强制**  在 **Account > General > Keys** 获取 SDK Key，并在 **MAX > Mediation > Manage > Ad Units** 为实际使用的格式创建对应平台的广告位。**官方建议**  MAX 支持多个广告位，建议每个应用的每种格式用一个 Ad Unit ID。**GameStarter 当前实现或项目约定**  管理器为激励和插屏各读取一个 ID。只启用一种格式时，另一项可留空。 [SDK Key](https://support.applovin.com/en/max/unity/overview/integration) · [广告位数量建议](https://support.applovin.com/en/max/max-dashboard/ad-units/create-an-ad-unit)
3. **Unity 接入方设置 Key 和同意流程。** **可选做法**  在 MAX 托管流程和项目自有流程之间选择。**SDK 或平台强制**  本项目采用的 MAX Unity 接入在 **AppLovin > Integration Manager** 填 SDK Key。使用 MAX 的条款与隐私流程时配置隐私政策 URL。项目自有流程须在 MAX 初始化前完成。iOS 如请求 ATT，Apple 要求设置 `NSUserTrackingUsageDescription`。**GameStarter 当前实现或项目约定**  保存后核对 `Assets/Plugins/AppLovin/MaxSdk/Resources/AppLovinSettings.asset`，代码按上方说明传 `privacyConsent`。 [MAX Unity 配置](https://support.applovin.com/en/max/unity/overview/integration) · [MAX 隐私流程](https://support.applovin.com/en/max/unity/overview/terms-and-privacy-policy-flow) · [Apple 的 ATT 用途说明](https://developer.apple.com/documentation/bundleresources/information-property-list/nsusertrackingusagedescription)
4. **Unity 接入方验证编译和原生依赖。** **GameStarter 当前实现或项目约定**  在目标平台的 **Player Settings > Other Settings > Scripting Define Symbols** 添加 `ENABLE_APPLOVIN`，确认 `GameStarter.PlatformServices` 编译通过。**SDK 或平台强制**  Android 的 MAX Unity 接入指南要求使用 Jetifier。走本项目的 EDM4U 路线时，在 **Android Resolver > Settings** 开启 **Use Jetifier**，解析后检查 Gradle 中的 MAX `13.6.4`。iOS 的通用 Unity 接入指南列出 CocoaPods。**可选做法**  8.6.6 官方发行说明包含 Swift Package Manager 兼容性修复，本地依赖声明也提供 Swift Package 路径。**待核实**  GameStarter 的 iOS 导出与该替代路径尚未验收，需以实际 Xcode 链接结果确认选定路线解析出一份 MAX `13.6.4`。 [MAX 平台要求](https://support.applovin.com/en/max/unity/overview/integration) · [8.6.6 发行说明](https://github.com/AppLovin/AppLovin-MAX-Unity-Plugin/releases/tag/release_8_6_6) · [官方 Swift 包定义](https://raw.githubusercontent.com/AppLovin/AppLovin-MAX-Swift-Package/13.6.4/Package.swift)
5. **游戏开发方接入广告位和玩法。** **GameStarter 当前实现或项目约定**  在 `AdManager` 填写目标平台实际启用的 Ad Unit ID。未启用的格式保留空值。按上方例子预加载、展示和接收 `RewardEarned`。确认加载失败或取消时游戏能继续。展示时机按玩法确定。
6. **测试人员在目标平台真机验证。** **官方建议**  用 MAX 测试广告验证 Android 或 iOS 集成。**GameStarter 当前实现或项目约定**  开发包初始化成功后可用 `Game.PlatformServices.AppLovin.AdManager.Instance.ShowMediationDebugger()` 打开调试器，检查加载、展示、关闭、奖励和失败路径。**可选做法**  也可按 MAX 文档在 SDK 初始化前指定测试设备。 [Mediation Debugger](https://support.applovin.com/en/max/unity/testing-networks/mediation-debugger) · [测试模式](https://support.applovin.com/en/max/unity/testing-networks/test-mode)
7. **正式账号奖励由后端和 MAX 后台管理员联调。** **可选做法**  MAX 提供 S2S 奖励回调，客户端测试可单独验证 `RewardEarned`。**GameStarter 当前实现或项目约定**  奖励进入正式账号资产时由 GameServer 验签并按事件 ID 幂等发奖，Event Key 保存在服务端。**SDK 或平台强制**  采用 S2S 时，在激励广告位设置回调 URL，并用真实广告验证回调到达。MAX 只为真实广告发送该回调。 [MAX S2S 配置与验签](https://support.applovin.com/en/max/advanced-features/s2s-rewarded-callback-api) · [S2S 测试限制](https://support.applovin.com/en/max/faq/how-server-to-server-callback-works)

**GameStarter 当前实现或项目约定**  沿用当前目录方案移植时，迁移 `Assets/Plugins/AppLovin/MaxSdk` 及其 `.meta`、`Assets/Scripts/HotGame/PlatformServices/AppLovin` 和 `Assets/Scripts/Game/AdTypes.cs`，复用目标工程的 EDM4U，按需替换 `.asmdef` 的项目引用、主线程检查和日志实现。**可选做法**  若目标工程已有 MAX UPM 安装或自己的广告入口，可复用对应 SDK 安装和业务入口，再按上述厂商配置及验证步骤接入。 [MAX Unity 安装方式](https://support.applovin.com/en/max/unity/overview/integration)

### 验证状态

- 2026-12-04 已通过 Unity `2022.3.62f1` 的 SDK 导入和 GameStarter 默认工程脚本编译。官方 `MaxSdk.Scripts` 与 Integration Manager Editor 程序集生成成功。
- 2026-12-04 已使用项目安装的 MAX `8.6.6` 和 Unity `2022.3.62f1` 引用，独立编译继承 `Singleton<AdManager>` 的 Android、iOS 和 Editor C# 分支。
- 待验证目标发行配置启用 `ENABLE_APPLOVIN` 后的完整 Android/iOS 构建、原生依赖解析、隐私流程、真机广告、收入回调和正式奖励 S2S。当前尚未接入实际玩法入口。

## 穿山甲

维护对话为 [GameStarter · 穿山甲](codex://threads/01a23f09-a5d3-76a3-ab8e-363e763b4b74)。

### 安装内容

- **GameStarter 当前实现或项目约定。** 国内穿山甲直连，接入激励视频和全屏插屏。Android 从官方 Maven 取得 `com.pangle.cn:mediation-sdk:7.8.1.4`，将 AAR、OkHttp `3.12.1`、Okio `1.15.0` 和桥接放在 `Assets/Plugins/Pangle/Android`。iOS 桥接在 `Assets/Plugins/Pangle/iOS/PangleBridge.mm`，`Assets/Plugins/Pangle/Editor/PangleDependencies.xml` 锁定 `Ads-CN/BUAdSDK` `7.8.1.1`，共用 `Assets/ExternalDependencyManager` 下的 EDM4U `1.2.190`。
- **官方建议。** Android 优先用 Gradle/Maven，iOS 优先用 CocoaPods。**可选做法。** Android 可手动放入 AAR，采用 Maven 时移走同一 SDK 的本地 AAR。iOS 可改用手动集成同版本的 framework 和资源 bundle。采用 CocoaPods 时，目标工程也可自行维护 Podfile。 [穿山甲 Android 集成方式](https://www.csjplatform.com/supportcenter/5397) · [穿山甲 iOS 集成方式](https://www.csjplatform.com/supportcenter/28721)

### 项目改动

下表记录 GameStarter 当前实现或项目约定。SDK 支持的最低版本单独标明依据。

| 位置 | 已完成的改动 |
| --- | --- |
| `Assets/Plugins/Pangle` | 集中放置原生文件和 CocoaPods 声明。保留 `.meta`，Android 插件仅启用 Android，Objective-C++ 桥接仅启用 iOS。 |
| `Assets/Scripts/HotGame/PlatformServices/Pangle` | `AdManager.cs` 继承 `MonoSingleton<AdManager>`，直接调用 Android `com.gamestarter.pangle.PangleBridge` 或 iOS `PangleBridge`。同一常驻对象上的 `PangleCallbackHost.cs` 通过 `OnPangleResult` 接收两端消息。由 `GameStarter.PlatformServices` 编译，源码使用 `ENABLE_PANGLE`。 |
| `Assets/Scripts/Game/AdTypes.cs` | `Game` 程序集提供 `Game.Ads.AdFormat`、`AdResult`、`AdReward`。 |
| `Assets/Scripts/Editor/PangleAndroidBuild.cs` | Android 启用 `ENABLE_PANGLE` 时，把 `Assets/Plugins/Pangle/Android/PangleBridge.androidlib/consumer-rules.pro` 接入导出 Gradle 工程，保留 JNI 调用的 Java 桥接类。 |
| `ProjectSettings/ProjectSettings.asset` | Android、iOS 已设置 `ENABLE_PANGLE`。**SDK 或平台强制。** Android `7.8.1.4` 运行最低 API 24，iOS `7.8.1.1` 属于 SDK 7.x，最低 iOS 13.0，官方编译环境下限为 Xcode 15.2。当前 Player Settings 已设置对应系统下限，实际发行还需满足所用 Unity、其他 SDK 及商店的要求。 [Android 系统要求](https://www.csjplatform.com/supportcenter/5397) · [iOS 环境要求](https://www.csjplatform.com/supportcenter/28721) |
| `Packages/manifest.json`、`Packages/packages-lock.json`、`Assets/Settings/OptionalModules.json` | 保留 Unity 的 Android JNI 和 JSON 序列化模块。旧穿山甲封装包已移出项目，包锁定和可选模块目录已清理旧广告包记录。 |

### 代码调用

- **SDK 或平台强制。** 国内穿山甲 Android、iOS 接入先取得用户对应用隐私政策的同意。Android 在同意后调用 `TTAdSdk.start` 和广告请求，原生初始化 API 在 Android 主线程执行。iOS 在同意后初始化 `BUAdSDKManager`。两端初始化都需要应用的 App ID。 [穿山甲合规使用说明](https://www.csjplatform.com/terms/compliance-guide) · [Android 初始化](https://www.csjplatform.com/supportcenter/5397) · [iOS 初始化](https://www.csjplatform.com/supportcenter/28722)
- **GameStarter 当前实现或项目约定。** 当前穿山甲启动调用和隐私界面待接入。计划由游戏客户端读取已保存的选择，需要询问时展示启动隐私界面，并将真实同意结果交给广告组件。组件收到拒绝时跳过 SDK 启动，游戏照常继续。撤回时对现有实例调用 `SetPrivacyConsent(false)`，取消等待、清空缓存并停止新请求，重新同意时传 `true`。已有统一隐私流程的目标工程可复用其界面和结果。

**GameStarter 当前实现或项目约定。** 发行方在穿山甲适配器里填写本端 App ID 和代码位 ID。接入方在 Unity 主线程取得同意后调用 `Game.PlatformServices.Pangle.AdManager.Instance.Initialize`，传入真实同意状态和可选的游戏账号 ID。撤回同意时调用 `SetPrivacyConsent(false)`，退出时由单例基类清理，也可以主动调用 `AdManager.Release()`。

**配置与凭据。** 基础广告请求不需要 Pangle SDK Key 或 API Token。`Assets/Scripts/HotGame/PlatformServices/Pangle/AdManager.cs` 当前把 Android、iOS 的 App ID、激励视频代码位 ID、全屏插屏代码位 ID 写成六个空常量；填入后台取得的值后重新构建，没有 Inspector 或远端配置。`rewardUserId` 是可选的游戏账号标识，不是凭据；`LoadAsync` 和 `ShowAsync` 的 `CancellationToken` 只用于取消本地等待。只有启用可选的服务端激励回调时，才需在穿山甲激励代码位配置 HTTPS 回调地址，并把该代码位的 **Security Key** 保存在 GameServer。当前 GameStarter 尚无该回调端点，Android 还把裸请求 ID 传给 `setMediaExtra`，而官方要求该字段为单层 JSON，因此目前不能直接启用服务端验奖；在补齐 GameServer 验签、交易去重和请求透传前，只把 `RewardEarned` 当作 SDK 客户端奖励回调，不用于可信账号资产发放。 [Android 透传格式与奖励回调](https://www.csjplatform.com/supportcenter/5399) · [服务端奖励回调与 Security Key](https://www.csjplatform.com/en/supportcenter/5416) · [iOS 服务端验奖与 User ID](https://www.csjplatform.com/supportcenter/5381)

```csharp
using System.Threading;
using System.Threading.Tasks;
using Game.Ads;
using Game.PlatformServices.Pangle;

var ads = AdManager.Instance;
ads.Initialize(hasConsent, playerId);
ads.RewardEarned += OnRewardEarned;

async Task PreloadAsync(CancellationToken token)
{
    await ads.LoadAsync(AdFormat.Rewarded, token);
    await ads.LoadAsync(AdFormat.Interstitial, token);
}

Task<AdResult> ShowReadyAsync(AdFormat format, CancellationToken token)
{
    if (!ads.IsReady(format))
    {
        return Task.FromResult(AdResult.NotReady);
    }
    return ads.ShowAsync(format, token);
}
```

- **SDK 或平台强制。** 激励视频由玩家主动选择观看。采用客户端奖励通知时，根据 SDK 的奖励验证回调判定本次是否获得奖励。 [Android 激励视频](https://www.csjplatform.com/supportcenter/5399) · [iOS 激励视频](https://www.csjplatform.com/supportcenter/5381)
- **官方建议。** Android 激励视频等到素材缓存可用再展示，iOS 新插屏在应用的自然停顿点展示。 [Android 激励视频](https://www.csjplatform.com/supportcenter/5399) · [iOS 新插屏](https://www.csjplatform.com/supportcenter/5383)
- **GameStarter 当前实现或项目约定。** 首次 `LoadAsync` 按需初始化 SDK，示例进入广告场景前顺序预加载，也可在相应入口即将开放时加载。激励用 `AdFormat.Rewarded`，插屏用 `AdFormat.Interstitial`。未就绪、忙碌、超时或失败时继续游戏。`ShowAsync` 的 `Succeeded` 表示关闭，`OnRewardEarned` 接收 SDK 确认的奖励。账号资产以 GameServer 的发放记录为准。

### 使用与移植

GameStarter 已安装原生文件，已实现 `AdManager`，也已配置移动端 `ENABLE_PANGLE` 和系统下限。发行标识、广告 ID、隐私流程和游戏触发点还待接入。下表区分各方负责的配置，具体依据见执行步骤。

| 在哪里做 | 负责什么 |
| --- | --- |
| 穿山甲后台 | 第 2 步登记应用、取得 App ID 和代码位 ID。选用服务端奖励时，在第 4 步设置回调 URL。 |
| Unity 配置与文件 | 第 1 步设置发行标识、宏和系统下限。第 5 步核对原生依赖和最终产物。 |
| 游戏客户端代码 | 第 3 步在广告管理器填写广告 ID，并接入同意结果和展示触发点。启用账号奖励时，执行第 4 步的透传与联调。 |
| GameServer 代码与密钥配置 | 第 4 步仅适用于 GameStarter 的账号奖励，由 GameServer 校验和持久化发放。 |

1. **Unity 发行配置。** **GameStarter 当前实现或项目约定**是在 Player Settings 的 **Other Settings > Identification** 填写最终 Android application ID 和 iOS Bundle ID，只在使用穿山甲的目标上启用 `ENABLE_PANGLE`。**SDK 或平台强制**的系统下限见上表。切到目标平台确认包名、宏和最低版本。
2. **穿山甲后台。**
   - **SDK 或平台强制。** 后台新建应用时使用正确的程序包名。Android 按后台表单提供签名 SHA-1，测试和正式表单字段以页面为准。两端 SDK 初始化需要本应用的 App ID，广告请求需要对应的代码位 ID。新建代码位时按平台规则绑定实际展示场景的物理广告位。**待核实**的是 iOS 测试应用表单是否独立要求 Bundle ID 字段。GameStarter 仍按发行 Bundle ID 核对对应的后台应用。 [应用登记](https://www.csjplatform.com/supportcenter/5345) · [代码位和物理广告位](https://www.csjplatform.com/supportcenter/5355) · [Android 激励请求](https://www.csjplatform.com/supportcenter/5399) · [iOS 新插屏请求](https://www.csjplatform.com/supportcenter/5383)
   - **官方建议**用各平台自己的 App ID 联调。**GameStarter 当前实现或项目约定**是每端配置一个激励视频和一个全屏新插屏，方向与游戏一致。后台还支持半屏和优选，本接入选择全屏。**可选做法**是使用测试应用或测试状态的代码位开展联调。完成后核对 App ID、两种代码位 ID、方向和测试状态，交给客户端开发。 [双端 App ID 建议](https://www.csjplatform.com/supportcenter/5397) · [代码位样式及测试状态](https://www.csjplatform.com/supportcenter/5355)
3. **客户端接线。** **SDK 或平台强制**的同意和初始化时序见「代码调用」。**GameStarter 当前实现或项目约定**是同意后用 `AdManager.Instance.Initialize`，激励接按钮，插屏接选定停顿点。在 `AdManager` 按 Android 和 iOS 填写 App ID、激励视频和全屏插屏代码位 ID。只用一种广告格式时，另一项可以留空。确认两个触发点传入正确的 `AdFormat`，且无同意或无 ID 时游戏照常运行。
4. **GameServer 验奖（可选）。** 不做服务端验奖时跳过。选择服务端回调后，穿山甲激励代码位必须配置回调 URL；**官方建议**使用 HTTPS 域名。GameServer 持有该代码位的 **Security Key**，校验签名、账号和 `trans_id`，并按交易 ID 幂等发放。`rewardUserId` 传稳定的游戏账号 ID，不能传登录 token。**当前待做**：GameStarter 尚无回调端点，Android `setMediaExtra` 传的是裸请求 ID，需要改为官方要求的单层 JSON；完成 GameServer 和客户端透传后再开启回调。验证有效、无效及重复回调。 [穿山甲服务端奖励与 Security Key](https://www.csjplatform.com/en/supportcenter/5416) · [Android 透传参数](https://www.csjplatform.com/supportcenter/5399) · [iOS 服务端验奖](https://www.csjplatform.com/supportcenter/5381)
5. **构建原生工程。**
   - **SDK 或平台强制。** Android 按官方接入说明核对最终合并 manifest 中下载广告所需的 Provider。iOS 按穿山甲的 iOS 17 隐私适配说明核对 `PrivacyInfo.xcprivacy`，接入穿山甲的 SKAdNetwork 转化归因时按官方配置 `SKAdNetworkItems`。所锁定版本的最终导出产物均待验证。 [Android Manifest 配置](https://www.csjplatform.com/supportcenter/5397) · [iOS 隐私及归因配置](https://www.csjplatform.com/supportcenter/28721)
   - **GameStarter 当前实现或项目约定。** 国内发行仅打包穿山甲渠道的原生广告依赖。Android 验证 AAR 只进入依赖树一次，启用代码缩减时验证 JNI 桥接保留规则。现有 Gradle 构建钩子也可由目标工程的消费者规则替代。iOS 当前用 EDM4U 生成 Pods 配置，确认解析到 `Ads-CN/BUAdSDK` `7.8.1.1`，在 Xcode 核对 SDK 链接、资源和隐私声明。采用其他官方支持的安装方式时，以对应的最终链接和打包结果为准。构建通过后安装到目标设备。
6. **业务验收。** **GameStarter 当前实现或项目约定。** 真机确认两种广告分别按业务触发展示，关闭、无填充和超时后能继续游戏，奖励回调去重。接入账号奖励的版本额外核对 GameServer 入账记录。

**GameStarter 当前实现或项目约定。** 移植现有实现时，复制 `Assets/Plugins/Pangle`、`Assets/Scripts/HotGame/PlatformServices/Pangle`、`Assets/Scripts/Game/AdTypes.cs`、`Assets/Scripts/Editor/PangleAndroidBuild.cs` 及相应 `.meta`。核对插件平台、程序集引用、主线程与异步等待工具、Unity Android JNI 和 JSON 序列化模块。目标工程可替换对应的基础设施，原生依赖仍按选定的官方接入方式安装，再从第 1 步开始验证。

### 验证状态

- **已验证（2026-12-05）**。项目与两端原生桥接命名统一为 `Pangle` 后，Unity `2022.3.62f1` 项目导入和脚本编译通过。启用 `ENABLE_PANGLE` 并分别按 Editor、Android 和 iOS 的编译条件检查 C# 代码，三个分支均通过。已核对 JNI 类名与保留规则、iOS 导出符号及两端回调名称一致。Android `7.8.1.4` AAR 的 SHA-256 与下载验收值一致，为 `4bf7551684c845b846d4b44e72c5ade6bea33ba7d815239cf835ea2a00c47efa`。
- **待做和待验证**。实际广告配置、游戏调用和服务端验奖尚未接入。当前版本仍需验证 Android 导出与原生依赖、iOS CocoaPods 解析和 Xcode 构建，以及两端真机展示、迟到奖励、重复回调和服务端发奖。

## Adjust

维护对话为 [GameStarter · Adjust](codex://threads/01a23f09-9045-70e0-9b05-95e8ff3aa868)。

### 安装内容

- **GameStarter 当前实现或项目约定。** Android／iOS 使用官方 Adjust Unity SDK 5.8.2，固定提交 `add1627c6df6996565cc4374ed3cc813a9002a95`。SDK 导入 `Assets/Plugins/Adjust`，保留官方目录与元数据。 [官方发行版本](https://github.com/adjust/unity_sdk/releases/tag/v5.8.2)
- **可选做法。** 其他项目可以用官方 Unity 包导入 Assets，也可以用 Unity Package Manager 安装 `com.adjust.sdk`。按目标项目选一种。 [Adjust 安装方式](https://dev.adjust.com/en/sdk/unity/#1-get-the-adjust-sdk)
- **SDK 或平台强制。** Adjust Unity SDK 5.8.2 的 Android／iOS Player 需要相应的原生 Adjust SDK。**官方建议。** Adjust Unity 指南使用 EDM4U 从 Maven 和 CocoaPods 安装原生依赖。**GameStarter 当前实现或项目约定。** `Assets/Plugins/Adjust/Native/Editor/Dependencies.xml` 声明 Android 的 `com.adjust.sdk:adjust-android:5.8.1`、`com.android.installreferrer:installreferrer:2.2`，以及 iOS 的 `Adjust` Pod 5.8.1。两端复用 `Assets/ExternalDependencyManager` 中的 EDM4U 1.2.190。 [Adjust 原生依赖](https://dev.adjust.com/en/sdk/unity/#2-install-the-ios-and-android-sdks) · [EDM4U 1.2.190](https://github.com/googlesamples/unity-jar-resolver/releases/tag/v1.2.190)

### 项目改动

- **GameStarter 当前实现或项目约定。** `Assets/Scripts/HotGame/PlatformServices/Adjust/AdjustManager.cs` 由上一级 `Assets/Scripts/HotGame/PlatformServices/GameStarter.PlatformServices.asmdef` 编译。该程序集引用 `Game` 和官方 `AdjustSdk.Scripts`。`ENABLE_ADJUST` 控制整个 `AdjustManager.cs` 及 `HotGame` 中的归因入口。Editor 可编译，只有 Android／iOS Player 会创建服务。
- **GameStarter 当前实现或项目约定。** `ProjectSettings/ProjectSettings.asset` 已在 Android、iPhone 和 Standalone 保存 `ENABLE_ADJUST`。Standalone 用于 Editor 编译。Adjust 通过 Assets 导入，`Packages/manifest.json`、`Packages/packages-lock.json` 和 `Assets/Settings/OptionalModules.json` 无 Adjust 条目。
- **GameStarter 当前实现或项目约定。** `Assets/Scripts/HotGame/HotGame.cs` 在登录完成后创建 `AdjustManager`，通过 `HotGame.Attribution` 暴露实例，并在退出时释放。该实现通过代码初始化，不要求在场景中放 Adjust Prefab 或新建 `MonoBehaviour`。归因快照类型在 `Assets/Scripts/Framework/Attribution/AttributionSnapshot.cs`，调用结果复用 `Assets/Scripts/Framework/Analytics`。
- **可选做法。** 可通过官方 Adjust Prefab 的 Inspector 修改原生构建选项，设置按需保存到 `Assets/Plugins/Adjust/Editor/AdjustSettings.asset`。原生工程也可通过发行流程配置相应权限、框架和用途说明。 [Adjust 构建配置](https://dev.adjust.com/en/sdk/unity/#6-build-your-app)

| 事项 | 要求来源 |
| --- | --- |
| 初始化时提供 App Token 和环境 | **SDK 或平台强制。** 对 Adjust Unity 5.8.2，初始化要提供 App Token 和 Sandbox／Production 环境。**可选做法。** 官方支持 Prefab 配置或代码手动初始化。 [官方初始化方式](https://dev.adjust.com/en/sdk/unity/#3-integrate-the-sdk) |
| App Token | **SDK 或平台强制。** 初始化 Adjust 必须提供 App Token。Adjust 为 AppView 中的应用分配唯一 Token。GameStarter 的 `AndroidAppToken` 与 `IosAppToken` 是两个平台配置位置。AppView 使用同一个多平台应用时可填同一个 Token，分别创建了 Android 和 iOS 应用时填各自 Token。 [App Token](https://help.adjust.com/en/article/app-token-and-reporting-currency) · [多平台应用](https://help.adjust.com/en/article/platforms-ios-android-amazon-microsoft#connect-additional-platforms) |
| Event Token | **SDK 或平台强制。** 每个要上报的自定义事件都要在 AppView 创建并取得 Event Token。**可选做法。** 不上报自定义事件时不用填。安装和会话不依赖 Event Token。 |
| `AdjustManager.cs` 的 `Environment` | **SDK 或平台强制。** 初始化要指定环境。当前为 `Sandbox`，发布时改为 `Production`。Token 不因 Sandbox／Production 改变。 [官方初始化方式](https://dev.adjust.com/en/sdk/unity/#3-integrate-the-sdk) |
| `CollectOnStartup` 和同意接线 | **GameStarter 当前实现或项目约定。** 当前 `CollectOnStartup` 为 `false`，SDK 等隐私同意流程调用 `SetCollectionEnabled(true)` 后才启动。目前项目还没有把同意结果接到这个调用。 |
| `ENABLE_ADJUST` 和 `ProjectSettings/ProjectSettings.asset` | **GameStarter 当前实现或项目约定。** 宏控制 `AdjustManager` 和 `HotGame.Attribution` 的编译，目前已配置 Android、iPhone 和 Standalone。Unity 将 **Scripting Define Symbols** 保存到该文件。 |

### 代码调用

#### 配置来源与传递

1. **GameStarter 当前实现或项目约定。** `HotGame` 登录成功后调用 `AdjustManager.Create()` 并保存到 `HotGame.Attribution`，退出时释放。当前平台的 App Token 为空、运行在 Editor 或平台不是 Android／iOS 时不会创建服务。
2. **GameStarter 当前实现或项目约定。** `CollectOnStartup` 目前为 `false`。SDK 尚未启动时，`SetCollectionEnabled(true)` 会用 App Token 和环境创建 `AdjustConfig` 并调用 `Adjust.InitSdk(config)`。 [官方初始化方式](https://dev.adjust.com/en/sdk/unity/#3-integrate-the-sdk)
3. **GameStarter 当前实现或项目约定。** `LogEvent` 和 `LogRevenue` 用业务事件名查当前平台的映射，再通过 Event Token 构造 `AdjustEvent` 并调用 `Adjust.TrackEvent`。 [Adjust 事件 API](https://dev.adjust.com/en/sdk/unity/features/events/)

#### 业务调用

**GameStarter 当前实现或项目约定。** 业务代码通过 `HotGame.Attribution` 使用服务，调用位置放在已有的隐私同意、转化完成或订单记账流程中，不需要为 Adjust 新建 `MonoBehaviour`。这些调用受 `ENABLE_ADJUST` 控制。**可选做法。** 只接发行实际需要的事件。 [Adjust 事件接入方式](https://help.adjust.com/en/article/add-events)

| 谁在什么时机调用 | 调用什么 | 结果 |
| --- | --- | --- |
| 处理同意决定的游戏代码，读到已保存的决定或玩家更改决定时 | 调用 `HotGame.Attribution?.SetCollectionEnabled(allowed)` | 同意时启动或恢复采集，撤回时暂停采集。 |
| 处理新手引导进度的业务代码，确认玩家首次完成引导时 | 如果这个转化在发行范围内，调用 `HotGame.Attribution?.LogEvent("tutorial_complete")` | `AdjustManager` 在当前平台的映射中查 `tutorial_complete`，再用相应 Event Token 上报。 |
| 处理订单记账结果的业务代码，收到可信服务确认首次记账时 | 如果统计内购收入，通过 `HotGame.Attribution?.LogRevenue(revenue)` 提交 `RevenueEvent`，包含实付金额、币种和带商店区分的交易 ID | Adjust 记录该笔收入，订单幂等由真实记账流程负责。 |

`tutorial_complete` 是示例事件名，当前 Android 和 iOS 映射中的 Token 仍为空。正式接入时，把业务事件名与 AppView 发放的 Token 填入 `AndroidEventTokens` 和 `IosEventTokens`。需要关联账号时可从登录／登出流程调用 `SetUserId`；需要消费归因结果时读取 `CurrentAttribution` 或订阅 `AttributionChanged`，两项均为可选。

`AcceptedBySdk` 表示事件已交给设备上的 SDK，`Disabled` 表示采集关闭，`Unsupported` 表示缺少 Event Token 映射，`Failed` 表示调用失败。实际收数在 Adjust Testing Console 查看。 [Testing Console](https://help.adjust.com/en/article/testing-console)

### 使用与移植

GameStarter 已安装 SDK 和 EDM4U，且已配置 `ENABLE_ADJUST`。要开始收数，仍需填 App Token、切换到目标环境，并把隐私同意结果接到采集开关。只有要上报自定义事件时才需要创建和填写 Event Token。

#### 在 Adjust 网站做

1. **SDK 或平台强制。** 在 Adjust AppView 创建或选择应用，复制该应用的 App Token。将同一应用的 Android 与 iOS 平台都配置在这个 AppView 条目下时，两端可使用相同 Token；如果建了两个 AppView 应用，分别使用各自 Token。创建应用时还要选择报表币种，该设置会影响收入报表，后续修改需联系 Adjust。 [App Token 和报表币种](https://help.adjust.com/en/article/app-token-and-reporting-currency) · [连接多个平台](https://help.adjust.com/en/article/platforms-ios-android-amazon-microsoft#connect-additional-platforms)
2. **可选做法。** 需要自定义转化或收入统计时，在 AppView 的 **Events** 创建对应事件，并记录每个事件的 Event Token。仅需安装和会话统计时可跳过。**GameStarter 当前实现或项目约定。** `tutorial_complete` 仅作示例，正式事件名由业务决定。 [事件配置](https://help.adjust.com/en/article/add-events)
3. **可选做法。** 需要投放链接和商店跳转归因时，在 AppView 对应平台填写 Google Play App ID 或 App Store ID 和 iOS Bundle ID。开发版尚未上架时按 AppView 页面选择暂缺商店 ID。SDK 用 App Token 初始化不依赖投放链接。 [平台配置](https://help.adjust.com/en/article/platforms-ios-android-amazon-microsoft)
4. **官方建议。** 用 Sandbox 验证，在 Testing Console 按受支持的测试设备标识检查安装、会话和事件。验证指定渠道归因时，可从该渠道的测试链接开始安装。 [SDK 验证](https://dev.adjust.com/en/sdk/unity/#7-test-your-integration) · [Testing Console](https://help.adjust.com/en/article/testing-console)

#### 在 Unity 配置或文件里做

1. **GameStarter 当前实现或项目约定。** 在 `Assets/Scripts/HotGame/PlatformServices/Adjust/AdjustManager.cs` 将 Android 和 iOS App Token 填入对应常量。若使用同一个 Adjust 多平台应用，两处填同一个 Token；若后台分别建了两个应用，各填对应 Token。按发行阶段设置 `Environment`，当前是 Sandbox。
2. **GameStarter 当前实现或项目约定。** 只接实际要统计的自定义事件，在 `AndroidEventTokens` 和 `IosEventTokens` 用相同业务事件名映射到 AppView 的 Event Token。Android／iOS 属于同一个多平台应用时可共用 Event Token；不同应用时填各应用自己的 Event Token。
3. **GameStarter 当前实现或项目约定。** 当前 `CollectOnStartup` 为 `false`。把现有隐私同意流程中已保存的决定或决定变化传给采集开关。代码放在处理同意结果的位置，不必另建脚本：

   ```csharp
   #if ENABLE_ADJUST && (UNITY_EDITOR || UNITY_ANDROID || UNITY_IOS)
   HotGame.Attribution?.SetCollectionEnabled(privacyAccepted);
   #endif
   ```

   `privacyAccepted` 表示现有同意流程给出的布尔结果。首次同意时 SDK 初始化，撤回时 SDK 停止采集。当前 GameStarter 还没有接上这一步。
4. **官方建议。** 按 Adjust Unity 指南用 EDM4U 解析原生依赖。GameStarter 已有依赖声明；Android 在 Unity 的 **Assets → External Dependency Manager → Android Resolver** 解析 Maven，iOS 在 macOS 解析 CocoaPods。 [原生依赖](https://dev.adjust.com/en/sdk/unity/#2-install-the-ios-and-android-sdks)
5. **可选做法。** 如果启用广告标识符采集，需另行完成适用的隐私同意和 iOS ATT 接线。当前 `CollectAdvertisingIdentifiers` 为 `false`。第三方共享设置 `AllowThirdPartySharing` 也为 `false`，只有发行决定需要共享时再调整。 [Apple ATT 要求](https://developer.apple.com/app-store/user-privacy-and-data-use/) · [Adjust ATT](https://dev.adjust.com/en/sdk/unity/features/att/) · [第三方共享](https://dev.adjust.com/en/sdk/unity/features/privacy/#third-party-sharing-for-specific-users)

#### 在项目代码里做

1. **GameStarter 当前实现或项目约定。** 同意流程在保存或读取决定时调用 `SetCollectionEnabled(privacyAccepted)`。之后玩家在现有业务流程完成一项已配置的转化时调用 `LogEvent("tutorial_complete")`。把调用放进现有的业务回调，不需要为示例创建新的组件。
2. **可选做法。** 启用账号关联时，在既有登录／登出流程调用 `SetUserId`。读取归因时通过 `HotGame.Attribution.CurrentAttribution` 或 `AttributionChanged`。这些都不需要额外 Token。
3. **可选做法。** 要统计内购收入，先在 AppView 创建 `purchase` 事件并把 Event Token 加入两端映射。业务收到可信记账确认后提交 `RevenueEvent`，填写事件名、实付金额、ISO 4217 三字母大写币种和稳定交易 ID。SDK 会用交易 ID 做收入事件去重。 [Adjust 收入事件](https://dev.adjust.com/en/sdk/unity/features/events/#record-event-revenue)
4. **验证结果。** `AcceptedBySdk` 表示设备上的 Adjust SDK 已接收调用，不代表后台已入账。在 Adjust Testing Console 查看 Sandbox 安装、会话和事件。正式构建前将 `Environment` 切换到 `Production`。

#### 移植到其他项目

1. **可选做法。** 可复制 `Assets/Plugins/Adjust` 及元数据，或用官方 Unity 包／UPM 安装。已有 EDM4U 时可复用。 [Adjust 安装方式](https://dev.adjust.com/en/sdk/unity/#1-get-the-adjust-sdk)
2. **GameStarter 当前实现或项目约定。** 要沿用此封装时，迁移 `Assets/Scripts/HotGame/PlatformServices/Adjust`、`Assets/Scripts/HotGame/PlatformServices/GameStarter.PlatformServices.asmdef`、共享 Analytics 依赖和 `AttributionSnapshot`。按目标项目调整程序集，接到自己的应用启动和退出入口，并配置选用的编译条件。**可选做法。** 目标项目也可以用自己的启动类和配置来源调用官方 SDK。
3. **GameStarter 当前实现或项目约定。** 先用 Editor 编译确认程序集引用。**官方建议。** 用目标平台 Sandbox 包验证安装、会话和所选事件，正式发行使用 Production。 [Adjust SDK 验证](https://dev.adjust.com/en/sdk/unity/#7-test-your-integration) · [环境配置](https://dev.adjust.com/en/sdk/unity/#3-integrate-the-sdk) · [停用和移除详情](SDKCoordination.zh-CN.md#停用与移除)

修改 `AdjustManager` 或 `HotGame.Attribution` 后，使用同一版本重新构建并发布 `Game.HotUpdate.dll`。这些类型位于 HybridCLR 热更程序集。

### 验证状态

- **2026-12-04 已验证**。Unity 2022.3.62f1 Editor 导入 SDK 并编译 `AdjustSdk.Scripts`、`AdjustSdk.Editor` 和 GameStarter Adjust 适配器。开关改为 `ENABLE_ADJUST` 后再次编译通过，Unity 退出码为 0。日志见本地 `Logs/adjust-sdk-install-verify.log` 和 `Logs/UnityIapDefine-Compile.log`。
- **2026-12-04 已验证**。Android、iOS 和 Editor 分支对官方 5.8.2 源码通过 C# 编译检查。
- **2026-12-04 已验证**。合并程序集后，Unity Editor 将 `AdjustManager.cs` 编译进 `GameStarter.PlatformServices.dll`，专用程序集产物已从 `Library/ScriptAssemblies` 移除。
- **2026-12-05 已验证**。集中 `HotGame` 的 Adjust 调用后，Unity 2022.3.62f1 Editor 导入及编译通过，日志见本地 `Logs/adjust-hotgame-lifecycle-compile.log`。用 Unity 的 C# 编译参数分别开启、关闭 `ENABLE_ADJUST`，共享平台程序集与 `Game.HotUpdate` 均通过。关闭宏的编译同时移除了对 `AdjustSdk.Scripts` 的引用。
- **待验证**。Android Maven、iOS CocoaPods 实际解析与 Player 构建，真机的首次安装、同意和撤回、事件和收入，Adjust Sandbox 后台收数，以及移除 SDK 后的目标平台构建。正式 Token 和业务调用仍待配置。
