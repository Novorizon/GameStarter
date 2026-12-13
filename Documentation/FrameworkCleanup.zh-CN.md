# Framework 模块清理记录

## 1. 日志 Logger

- `Logger.Info`、`Warn`、`Error`、`Exception` 直接调用对应的 `UnityEngine.Debug` 方法。Core 程序集已启用 UnityEngine 引用。
- 删除了 `ConsoleLogger`、备用输出、`Sink` 以及启动时注册的 `UnityLogger`。
- 编辑器和开发包输出日志。正式包在编译时省略直接日志调用和参数求值。
- `UnityFrameworkBootstrap` 移除了 Domain Reload 检查和启动时的 `Reset`。场景加载前初始化主线程和更新驱动，退出时清理对象池。
- Unity 2022.3 编译器已验证编辑器、开发包和正式包三种配置。

## 2. 主线程派发 UnityThread

### 当前入口

Unity 在首场景的 `Awake` 之前记录主线程及其 `SynchronizationContext`。业务在初始化完成后调用。

| 入口 | 行为 |
| --- | --- |
| `UnityThread.Post(action)` | 提交到 Unity 主线程队列后立即返回，返回类型为 `void`。回调异常交给 Logger。 |
| `await UnityThread.Do(action)` | 复用 `Post` 排队，返回的 Task 在回调执行完成后结束。回调抛出的异常会记录，并通过 `await` 传给调用方。 |
| `await UnityThread.SwitchToMainThread()` | 让当前异步方法在 Unity 主线程继续。已在主线程时立即继续，从后台调用时通过 `Post` 排队。 |

`Post` 和 `Do` 从主线程调用也会排队。执行帧由 Unity 处理队列的时机决定。Unity 2023.1 起，`SwitchToMainThread` 会给出废弃警告，引导调用方改用 `UnityEngine.Awaitable.MainThreadAsync()`。

### 清理内容

- 删除了手动验证用的 `InitializeManual`、`Update`、`Reset`，以及框架自己的队列、`Drain`、批次上限和待处理计数。
- 删除了旧的 `RunAsync`、`TryPost` 和旧切换实现。当前 `SwitchToMainThread` 使用无状态的 awaiter。
- 对象池预热、下载取消通过 `Post` 投递。本地化提交语言和 Firebase 读取默认应用沿用业务方法捕获的 Unity 上下文。

### 验证

Unity 2022.3 下 11 个相关程序集的编辑器和正式包配置均通过脚本编译。独立检查覆盖 `Post` 排队、`Do` 的等待顺序和异常传递，以及从后台切回主线程。

## 后续模块清理原则

1. **先定职责，再看调用。** 用一句话说清模块要做什么。核对游戏代码、运行时驱动、演示、诊断和验证工具里各有哪些调用，再决定哪些能力值得放进运行时代码。
2. **Unity 已经负责的工作就直接用 Unity。** Logger 直接调用 `UnityEngine.Debug`。UnityThread 直接用 Unity 的主线程队列。模块只保留业务确实需要的入口。
3. **一个行为保留一条实现路径。** 启动和清理由明确的生命周期入口负责。优先去掉手动模式、重复转发、重复检查和只有旧验证程序在用的运行时入口。
4. **保留有实际意义的差别。** UnityThread 的 `Post` 只投递，`Do` 让调用方等待完成。只有这种会改变调用方式或结果的差别，才值得增加接口。
5. **让失败走清楚的路径。** 常见情况用返回值处理。保留能防止重复执行、丢任务或破坏状态的检查。单个业务回调失败时记录异常，让其他回调继续。
6. **按行为验收。** 先核对正常入口和现有调用，再验证取消、销毁和回调中修改状态的情况。行数用来发现复杂度，验收看实际行为。

## 3. 定时器 TimerManager

`TimerManager` 按 Unity 游戏时间安排单次和重复回调，支持声明主线程要求和取消定时器。

### 必须保留的功能

1. **单次定时**。`TimerManager.Schedule` 注册一次性回调。延迟为 0 时，最早在下一次帧驱动执行。
2. **重复定时**。`TimerManager.Repeat` 注册重复回调。`NextRepeatTime` 计算下次到期时间，跳过错过的周期。
3. **取消和释放**。`TimerHandle.Cancel` 取消指定定时器，重复取消安全。`TimerManager.Release` 调用 `Dispose` 清理剩余定时器。
4. **自动检查到期**。`FrameworkUpdateDriver.Update` 每帧在主线程调用 `TimerManager.Do`，执行已到期的回调。
5. **失败处理**。`Add` 遇到无效参数时记录日志并返回无效句柄。`Do` 执行回调时捕获并记录业务异常，然后继续执行其他回调。

### 清理内容

- 使用 `Time.time` 作为唯一时钟。延迟、周期和到期时间使用 `float`。`FrameworkUpdateDriver.Update` 直接推进定时器，`Time.timeScale` 为零时暂停。
- `Schedule` 和 `Repeat` 支持从后台线程直接调用。立即返回句柄，主线程登记并开始计时。后台线程可以在登记前取消。
- `Schedule` 和 `Repeat` 的 `needMainThread` 参数默认为 `true`。传 `false` 时沿用检查到期的线程。当前只有一个 Unity 主线程帧驱动。
- 移除非缩放计时、自定义时钟、手动 `Update`、`ResetForPlay`、`FixedDelay`、全局 `Clear`、可配置回调预算和条目缓存。用一个按到期时间排序的集合替代两个定时堆。
- 定时器在首次登记时按需创建。游戏退出继续通过 `Release` 清理。诊断包可读取 `PendingCount`。
- Framework 演示改为一个游戏时间定时器，可观察暂停与恢复。

### 验证

Unity 2022.3 的编辑器和正式包脚本编译通过，覆盖核心框架、游戏入口和演示。独立检查覆盖后台登记、登记前后取消、释放后跳过旧请求、单次与重复执行、零延迟顺序、暂停恢复、无效参数和回调异常。

## 4. 编辑器静态重置

删除 `EditorStaticReset`、各模块的注册代码，以及资源和热更模块仅供它使用的重置路径。GameStarter 进入 Play 时由 Unity 的 Domain Reload 初始化静态状态，退出时由游戏入口和各模块的释放方法清理资源。

## 5. 事件 EventManager

- 主题统一传具体枚举。删除接收通用 `Enum` 的入口和第二套索引，每种枚举类型用一张字典查找订阅。
- 用字典直接关联枚举值、消息类型和订阅数组，移除 `ITopicIndex`、`TopicIndex`、`Topic` 和 `Binding`。
- `Entry` 改名为 `Subscription`。每次订阅返回一个句柄，释放句柄时先让回调失活，再从订阅表里移除。
- 带数据的订阅统一使用 `Subscribe<TTopic, TMessage>`，例如 `Subscribe<WalletEvent, CoinsChanged>`。
- 无参和带数据的通知共用 `Publish` 和 `Dispatch`。主线程直接执行回调，后台线程通过 `UnityThread.Post` 投递。
- 通知直接读取已有的订阅数组。订阅或退订时更新数组，已退订的回调从排队的通知中跳过。单个回调报错后继续执行其余回调。
- 游戏入口和热更入口删除了空的 `EventManager.Instance.Initialize()` 调用。实例按需创建，退出时通过 `Release()` 释放。
- 独立检查中，无参、结构体消息和引用类型消息各发布 10,000 次，主线程通知分配均为 0 字节。后台投递、退订、回调重入与退出清理均通过验证。

### 相关类型

- 移除 `MessageBus`、`UIMessageBus` 和 `UIManager.Bus`，同步清理对应测试、性能测项及使用文档。业务和 UI 事件统一用 `EventManager`。
- 删除 `UIView.Track`。UI 演示的首页和背包页用 `Subscriber` 保存 `EventManager` 的订阅。在 `OnOpen` 清理上一次打开的订阅后重新登记，在 `OnClose` 退订，在 `OnDestroyed` 释放 `Subscriber`。

## 6. UI 基础功能

- 面板分组沿用已打开的面板列表。组内进入详情时隐藏列表，关闭详情时恢复列表原实例。
- 单例面板由 UIFactory 统一登记。ToggleAsync 关闭当前可见的匹配实例，避免误关组内隐藏的同路径面板。
- 页面每次 `PushAsync` 都入栈。单例面板和弹窗共用工厂中的重复打开策略 `Refresh`、`Focus` 和 `Reject`，默认刷新原实例。
- 删除 `UIView.TrackUntilDestroyed` 和 `UILifetimeScope` 中的订阅列表。页面用 `Subscriber` 手动管理订阅，`OpenToken` 和 `DestroyToken` 管异步任务。
- 阻塞遮罩在最后一个请求结束、视图关闭或销毁、工厂释放时共用清理逻辑。关闭后进入缓存的遮罩也会立即解除阻塞。
- 简化 UIView 的关闭确认。同一界面等待用户确认时，新的关闭请求直接返回 false。关闭或重新打开后，旧确认结果失效。
- 简化 ToastManager 的队列状态。清空后可以重新入队，旧加载结果不会显示。删除此前未参与显示逻辑的 ToastOptions。
- 简化 PopupManager 的弹窗登记和关闭流程。保留重复打开策略、遮罩点击关闭，以及等待确认后核对顶层弹窗的检查。
- 简化 PageNavigator 的历史记录和返回流程。页面被销毁时直接从历史移除。导航保持调用顺序，加载失败保留原页面。
- UIManager 的同步和异步返回共用目标选择。遮罩先拦截返回，其次选择顶层弹窗、可返回的面板或当前页面。
- 修复单例弹窗刷新取消后返回键可能关错窗口的问题。弹窗已经置顶时，返回键使用的顺序也随之更新。
- 短提示按现实时间结束，游戏暂停时提示队列仍可推进。
- `UIFactory` 等界面根对象销毁后才归还 prefab 引用。单独销毁 `UIView` 组件时，工厂会一并销毁根对象。
- 整理 `UIVirtualList` 的分支、语句和异常处理格式，保留现有列表行为。
- `UIVirtualList` 重置滚动位置时停止惯性。保留滚动位置时继续滚动。
- `UIVirtualDynamicList` 在视口顶端位于条目间距时记录到下一条的距离，更新行高后维持这一距离。
- `UISafeArea` 在接管横向或纵向布局前分别保存该方向的值，关闭适配时恢复最近一次接管前的布局。
- `UIVirtualGrid` 换数据时复用已有行和格子。旧行解绑后切换数据，再按新数量增减行。

## 7. 网络

- `NetworkManager` 改回继承 `Singleton<NetworkManager>`。移除 `Configure`，通过 `Initialize(NetworkConfig, ...)` 传入连接配置，失败时记录原因并返回 false。
- 移除 `NetworkSettings` 资源和创建菜单。GameStarter 由代码传入地址、端口和连接选项。
- `NetworkSession` 改名为 `Session`。一次连接负责自己的收尾，`DisconnectAsync()` 请求停止并等待结束。关闭心跳时直接等待连接结束。
- 修复 `Session` 收到错误的业务消息或派发失败时主动断线的问题。回复枚举不匹配时只结束对应请求，非法请求号和无法派发的通知记录后丢弃。
- 心跳失败和关闭失败直接交给会话流程处理，等待连接和关闭的调用方仍能读到失败原因。
- 从网络层移除登录回调、鉴权状态和超时配置。GameStarter 在 TCP 连上后登录，登录成功后再发心跳和读取进度。
- `ConnectAsync` 直接尝试一次连接并返回 bool，`DisconnectAsync` 等待底层断开。删掉后台重连循环和连接、关闭的完成信号。业务决定重连时机，框架心跳仍可通过间隔配置启用。
- 删掉单独的连接成功事件和 `NotifyConnected`。业务通过 `ConnectAsync` 的返回值判断是否连上，需要时自行发布消息。
- 删掉 `CheckResult` 向业务抛异常的路径。`RequestAsync` 失败或取消时返回 `null`。GameStarter 的登录、读进度和心跳根据响应是否为空推进流程。
- `NetworkManager` 的消息入口收为 `RequestAsync`、`Subscribe` 和 `SendAsync`。业务传枚举，`Session` 按类型选择解析器。
- 手动网络回调入口改名为 `Dispatch`。三个消息入口直接把枚举转换为包头整数。
- 业务协议的消息编号枚举统一命名为 `MessageId`。GameStarter 的登录、心跳和读进度使用从 `.proto` 生成的枚举成员。
- `NetworkManager<MessageId>` 的三个消息入口直接传具体枚举，避免把消息编号装箱成 `System.Enum`。
- `AutomaticDispatchOnMainThread` 默认启用，网络层将完整包一批一次提交给 Unity 主线程。关闭后在收包线程处理，业务可按需切换。手动派发入口已移除。
- TCP 传输分开连接、握手、单包读取计时和业务回调。调用方取消只停止该次发送等待，开始写入的包由传输层处理到完成或写入超时。
- 移除自定义派发接口和初始化参数，网络派发由 `AutomaticDispatchOnMainThread` 统一配置。
- 精简 `NotificationRouter`。每个消息编号共用一个解析器和一份订阅数组，注册和会话释放使用同一把锁。
- 将通知订阅类改名为 `Subscription`，类内用 `Listener` 表示单条订阅。

## 8. 音频 AudioManager

- 保留 `MonoSingleton` 和静态播放入口，合并重复的播放、音量和暂停转发逻辑。
- 音频由组件自动更新。无效参数记录错误，音源用满时返回失败，旧句柄可以安全停止。
- 新音乐在后台加载时继续播放当前曲目，加载好后才开始切换。
- 普通播放合为 `Play()`，通过句柄的 `IsValid` 判断播放结果。`AudioVoice` 和 `FadeState` 作为程序集内部类型放在 `AudioVoice.cs`。

## 9. 本地化 Localization

- 将 Unity 翻译表、设置和启动组件并入 `Game.Framework.Localization`。
- 本地化包依赖 Data 提供的 Luban 工具。Luban 项目创建菜单并入 `Game.Framework.Localization.Editor`。
- TMP 文本绑定并入运行时，Key 搜索、翻译预览和缺字检查并入编辑器程序集。本地化包声明 TextMeshPro 和 uGUI 依赖。

## 10. 剧情 Story

- Story 合为运行时和编辑器两个程序集。Unity 配置资产、对白 UI 和视频并入运行时，剧情资产 Inspector 和校验工具在编辑器程序集。
- Story 包声明本地化、TextMeshPro、uGUI 以及音频和视频模块依赖。Basic Story 示例引用合并后的程序集。

## 11. 数据表 DataManager

- 默认通过 `ResourceManager` 和 YooAsset 加载 `Assets/Datas/Luban/manifest.json` 及其配置表，读完字节后归还资源引用。
- 把清单数据类型放在 `LubanManifest.cs`。清单的每条记录把 Luban 表名对应到资源地址。
- 读取失败或取消时返回 `null`，保留最近一次加载成功的完整配置表。未加载时 `Get` 返回 `null`。

## 12. 本地化和剧情迁入 GameStarter

- 本地化和 Story 运行时代码并入 `GameStarter.Runtime`，编辑菜单和检查器并入 `GameStarter.Editor`。迁移保留原脚本 GUID 和命名空间。
- 热更程序集通过 `GameStarter.Runtime` 使用 Story，同时更新 HybridCLR 的 Story 类型保留配置。

## 13. 移除 Unity 内的 Luban 导出工具

- 移除生成菜单、生成设置、`GameDataPaths` 和源文件指纹检查。普通表和翻译表继续使用已有的 Excel、Luban 配置、C# 和二进制数据。
- `DataManager` 和清单类型并入 `GameStarter.Runtime`。两个清单中的文件地址及主清单的加载地址使用带扩展名的完整 `Assets/...` 路径。
- YooAsset 在采集配置中采集 `Assets/Datas`，表资源直接使用原始路径。保留 GameStarter 的资源构建、Player 构建和热更导出。

## 14. AudioManager 迁入 GameStarter

- `AudioManager`、`AudioHandle`、分组、淡化和音源记录移入 `Assets/Scripts/Framework/Audio`，由 `GameStarter.Runtime` 编译。保留原脚本 GUID 和命名空间，移除项目的 Audio 包依赖和可选安装项。热更经主程序集引用音频类型，HybridCLR 的类型保留条目改到主程序集。
- `MasterVolume` 改为 `Volume`。游戏设置、玩家大厅和塔防设置界面改用新属性。`PlayingCount` 改为 `VoiceCount`，统计已占用的槽位，包括暂停和等待加载的播放。
- 增加只读结构体 `AudioOptions` 和 `Play(AudioOptions options)`。原重载保留原有参数名和默认值，两个重载共用验证、音源申请和句柄返回逻辑。传入默认结构体会返回无效句柄。显式使用 `Play(default)` 的调用可改为 `Play(clip: default)`。

## 15. 统一项目源码目录

- 项目源码集中在 `Assets/Scripts`。主包游戏代码在 `Game`。音频、数据、本地化和 Story 放在 `Framework`，使用 asmref 并入 `GameStarter.Runtime`。热更、编辑器和平台接入分别放入 `HotGame`、`Editor` 和 `PlatformServices`。
- 本地化的 Luban 生成代码移到 `HotGame/Generated/Localization`，由 `Game.HotUpdate` 编译。移除原单独的 `Game.Localization.Generated` 程序集定义。普通 Luban 表继续使用 `Game.Data.Generated`。
- `LubanManifest` 和 `LubanFile` 随 `DataManager` 放在 `Framework/Data`。加载时先解析清单，从每个 `LubanFile` 取得表名和资源路径，再预读字节并用调用方传入的构造函数创建表对象。
- 更新构建、验证、字体工具和文档的源码路径。YooAsset 资源与热更产物继续使用 `Assets/GameAssets` 下的原路径。

## 16. 统一普通表和翻译表的 Luban 配置

- 统一使用 `Data/Luban/luban.conf`。翻译表的 Excel 和 XML 分别迁入 `Data/Luban/Data` 和 `Data/Luban/Defines`。
- `cfg.Tables` 包含 `TbTranslation`。表代码随其他生成表由热更程序集 `Game.Data.Generated` 编译，二进制及预读入口统一在 `Assets/Datas/Luban`。迁移保留翻译表字节资源和两个类型脚本的 GUID。
- Luban 表工具直接显示当前配置路径，默认使用项目现有表数据和生成代码目录。

## 17. InputManager 迁入 GameStarter

- `InputManager.cs` 移入 `Assets/Scripts/Framework/Input`，由 `GameStarter.Runtime` 编译。保留命名空间、脚本 GUID 和现有调用方式，移除项目的独立 Input 包，继续使用 Unity Input System。
- 保留单例对运行时 Action Asset、订阅和改键操作的所有权。热更代码从主程序集访问，HybridCLR 类型保留配置同步指向主程序集。
- 普通启动和热更启动各自在自己的启动分支初始化输入，退出时先保存游戏设置，再释放输入实例。现有业务部分直接从 Unity Input System 读设备，评估输入接入时要区分这些调用与受 Action Map 管理的输入。

## 18. Payments 并入热更程序集

- 项目移除原独立 Payments 包，保留命名空间、脚本 GUID 和支付流程。当时 `IapManager` 和支付契约迁到 `Assets/Scripts/HotGame/Payments/UnityIap`，与 `IapStore` 由 `GameStarter.PlatformServices.UnityIap` 一起编译。
- 本节记录的是 IAP 合并到平台服务程序集之前的历史布局。

## 19. 统计、归因、身份和诊断并入 GameStarter

- Analytics、Analytics.Unity、Attribution、Auth 和 Firebase 的通用运行时代码迁入 `Assets/Scripts/Framework`，由 `GameStarter.Runtime` 编译。保留原命名空间和脚本 GUID。
- Analytics、Diagnostics 和 Firebase 的编辑器工具迁入 `Assets/Scripts/Editor`，由 `GameStarter.Editor` 编译。原菜单入口继续使用。
- Firebase 的产品适配器位于 `Assets/Scripts/PlatformServices/Firebase`，保留原编译符号和官方 SDK 依赖。项目移除上述五个独立包的依赖与可选安装项。

## 20. 主程序集改名

- 主包程序集从 `GameStarter.Runtime` 改名为 `GameStarter.Game`。`Game` 和 `Framework` 目录继续由同一程序集编译，保留程序集定义和引用资产的 GUID。
- 更新热更、编辑器、可选 SDK 适配器、验证代码和类型保留配置的引用。发布时使用包含新程序集名的主包和对应的热更产物。

## 21. 热更加载和构建并入 GameStarter

- `HotGameLoader`、`IGame` 和代码清单位于 `Assets/Scripts/Framework/HotUpdate`，由 `GameStarter.Game` 编译。热更构建工具和入口模板移入 `Assets/Scripts/Editor/HotUpdate`，由 `GameStarter.Editor` 编译。移除项目对 Novorizon 热更封装包的依赖，保留官方 HybridCLR 和 `Game.HotUpdate` 的热更边界。
- 构建工具从项目内读取入口模板，并从 `IGame` 获取契约程序集名，用于生成引用和验证 Player 脚本产物。同步移动 HybridCLR 的类型保留项。发布此变更需要新主包和对应的热更产物。
- 运行时的正常失败返回状态或 `null`，在反射加载、游戏初始化和回收边界捕获异常。编辑器在 DLL 缺失、依赖有环或 AOT 基线不匹配时中止构建。`GameBuild` 的配置注入、发布编排和产物校验集中在一起，是下一次精简的重点。
- `CreateGridBitmapFont` 移入 `Assets/Scripts/Editor`，由 `GameStarter.Editor` 编译。

## 22. 简化热更构建

- `GameBuild` 直接使用工程的热更入口和资源目录，然后调用 YooAsset 构建。移除两处重复的构建配置注册，原菜单共用同一套流程。
- 先在 `Library` 写齐代码清单和 DLL，再替换 YooAsset 的代码资源目录。写入失败时保留上一版，目录替换中断后恢复备份。仅构建热更 DLL 时沿用原有 AOT 元数据和资源 GUID。

## 23. 主程序集改名与热更失败处理

- 主包程序集改名为 `Game`，编辑器程序集改名为 `Game.Editor`。保留程序集定义和引用资产的 GUID，同步热更、编辑器、平台适配器及 HybridCLR 类型保留配置。发布时重建主包并配套发布热更产物。
- 代码暂存、资源构建、Player 构建和导出在失败时记录日志，按返回值停止后续步骤。运行时继续向启动页返回失败状态，并记录热更模块的暂停和焦点回调异常。

## 24. 接入 Framework 程序集合并及 Ability 编辑器改名

- SDK 交付提交 `3dc66ac9771a9b856e0285fc0227321781cb9233`。`Game.Framework.Unity` 的源文件由 `Game.Framework.Core` 编译，`Game.Ability.Editor` 继续使用原 Odin 启用条件。
- 当前 GameStarter 使用 `Artifacts/LocalSDK` 中的本地 SDK 接入副本，以保留原 SDK checkout 中已有的修改。同步 GameStarter 的 asmdef 和 HybridCLR 类型保留项。该提交由 Git bundle 交付，项目的远程依赖锁定值保留现有可获取的提交。

## 25. Framework Core 按职责整理目录

- 接入 SDK 提交 `af4cec7139f5c3feff93f7192f3dd7b57c2d763e`。单例和框架生命周期移到 `Core/Lifecycle`，对象池移到 `Core/Pooling`，场景和存储分别位于 `Core/Scenes` 和 `Core/Storage`。删除原 `Runtime/Unity` 目录和过渡 asmref。
- 保留脚本和迁移的资源 `.meta`。GameStarter 本地接入保留现有源码内容，验证工程支持新的 `MonoSingleton` 路径和现有远程发行版本的旧路径。

## 26. 内置场景管理器移入 Game

- `SceneManager` 迁入 `Assets/Scripts/Framework/Scenes`，保留原脚本 GUID。业务需要在运行中切换随 Player 构建的关卡或界面场景时，可通过它串行加载和卸载。目标场景需要在 Build Settings 启用。它提供场景激活、进度、加载记录及通知。
- 当前 Build Settings 只有 `Bootstrap.unity`，由 Unity 在启动时加载。GameStarter 业务目前还没有通过 `SceneManager` 切换内置场景的入口。
- 移除 `ISceneLoader`、`BuildSceneLoader` 和 YooAsset 的加载器工厂。YooAsset 场景继续由 `ResourceManager.LoadSceneAsync` 和 `UnloadSceneAsync` 管理，原生句柄的释放检查保留在 `ResourceManager`。SDK 提交 `6beaae0656569dc381518393245cc7fcb2aab059` 通过面向当前 GameStarter 的补丁接入，保留其他本地修改。

## 27. 热更程序集的场景入口

- 热更业务直接调用 `ResourceManager.LoadSceneAsync` 和 `UnloadSceneAsync` 管理 YooAsset 场景。场景记录和句柄由 `ResourceManager` 持有。

## 28. GPU 动画编辑器程序集

- `UrpProjectSetup` 和 `UrpCompatibility` 随 `GpuAnimator.Editor` 编译。移除 `Game.Framework.GpuAnimation.URP.Editor` 的程序集定义，保留原脚本 GUID、URP 配置菜单和动画烘焙，更新 SDK 测试的程序集引用。
- 已同步当前 GameStarter 加载的包和本地 SDK checkout。Unity 2022.3.62f1 已重新编译 `GpuAnimator.Editor`，并从生成的 VS 解决方案中去除旧程序集。

## 29. 游戏模块统一从热更入口初始化

- `GameEntry` 准备 YooAsset 资源，由 `HotUpdateManager` 启动 `HotGame`。Unity Editor 直接使用当前编译的 `Game.HotUpdate`。Player 从当前可用的资源包读取 HotGame DLL。用于本地源码验收的 Player 直接使用随包编译的 HotGame。
- `HotGame.InitializeAsync` 初始化定时器、本地存储、输入、数据、游戏设置、UI 和 ECS，并通过 `PlatformServiceManagers` 启动启用的 Adjust 和 Firebase Crashlytics。Adjust 归因服务随 HotGame 关闭。广告、支付和登录后的网络连接继续由各自的业务时机触发。

## 30. 客户端业务直接使用 NetworkManager

- `ClientFlow` 配置 `NetworkManager<MessageId>`，直接连接、登录并读取玩家进度。框架负责心跳和断线通知。移除原连接类及其内购验单调用。

## 31. 平台 SDK 接入程序集

- AppLovin、穿山甲、Adjust、Firebase 和 Unity IAP 的项目接入代码统一由 `GameStarter.PlatformServices` 编译。Unity IAP 移到 `Assets/Scripts/PlatformServices/UnityIap`，保留脚本 GUID。`Game.HotUpdate` 通过统一程序集使用这些模块。
- Player Settings 提供各平台的脚本宏，C# 源码用 `#if` 控制功能。Standalone 启用 Adjust、AppLovin、穿山甲、Firebase App 和 Crashlytics。Unity IAP 固定依赖官方 5.5.0，支付代码和调用位置直接编译。

## 32. 平台 SDK 接入纳入热更

- `GameStarter.PlatformServices` 移到 `Assets/Scripts/HotGame/PlatformServices`，保留脚本和程序集定义的 GUID。HybridCLR 先加载这个程序集，再加载依赖它的 `Game.HotUpdate`。厂商 SDK 和共享协议由主包提供。

## 33. SDK 宏的放置

- AppLovin 和穿山甲各自使用原有 `AdManager`。`ENABLE_APPLOVIN` 和 `ENABLE_PANGLE` 各在自己的 `AdManager` 类内判断一次。关闭宏时保留业务入口，广告请求返回 `Unavailable`。
- Firebase Analytics 的宏集中在后端和 `PlatformServiceManagers.CreateAnalyticsAsync`。业务使用 `AnalyticsManager`，采集仍由隐私流程开启。Adjust 和低频 Firebase 产品保留各自接入点的条件编译。
- Firebase Auth 和 Messaging 在 `PlatformServiceManagers` 提供开关入口，由账号和推送流程按需创建。Remote Config 统一返回 `IRemoteConfiguration`，关闭 SDK 或远端值未生效时使用调用方提供的项目默认值。
- `PlatformServiceManagers` 每个 Firebase 产品的宏只在对应入口判断一次。直接引用厂商类型的适配文件继续按产品宏编译，以支持项目按需安装 SDK。

## 34. 网络消息枚举改为方法泛型

- 本地 Framework 的 `NetworkManager` 和 `Session` 不再按消息枚举分型，连接、查状态和释放直接使用 `NetworkManager`。
- `SendAsync`、`RequestAsync` 和 `Subscribe` 通过方法泛型接收枚举。框架按枚举类型缓存 `int` 底层检查，写入包头的消息编号转换不装箱。客户端登录、读进度和 Unity IAP 验单通过 `RequestAsync<TResponse, MessageId>` 调用。
- 初始化、连接、断开、发送、请求、订阅、网络事件和状态统一从 `NetworkManager` 的静态入口使用，共享实例持有原有会话。`ClientFlow` 在主线程续接登录步骤，关闭时先取消等待、退订断线事件，再释放共享实例。
- `Session` 发布状态变化、断线和错误事件。`NetworkManager` 创建会话后订阅并转发给业务，释放前退订。会话根据原有派发配置执行回调，管理器隔离每个业务监听者抛出的异常。
- 运行中更换服务器地址沿用 `DisconnectAsync`、`Initialize` 和 `ConnectAsync`。断开后用新配置初始化，`NetworkManager` 更换会话。通知订阅由 `NetworkManager` 持有，切服后仍使用原登记与退订句柄，退出时统一清理。`ConnectionId` 在更换会话后仍能区分旧连接与新连接。
- 当前加载的 `NetworkManager` 改成静态类并直接持有一个当前会话。它只转发当前会话的事件，编辑器诊断直接读取静态网络状态。

## 35. TCP 会话和请求结果

- 当前版本使用扁平的 `NetworkConfig`。网络层只管理 TCP、协议和请求生命周期。业务负责登录与重试，调用时将消息枚举转为 `int`。
- `RequestAsync<T>` 返回 `Response<T>`，按请求报告超时、断线、发送失败、服务器拒绝或无效响应。主动取消通过任务传播。移除全局错误状态、公开连接编号、自定义传输和原始字节发送入口。
- 请求和心跳在收包时匹配。通知和断线事件才投递 Unity 主线程。连接实例用于隔离旧消息。切服保留订阅，释放时清空。编辑器诊断继续读取连接状态、待处理请求数和发送队列占用。
- 本地接入指南见 [Network](../Packages/com.novorizon.framework/Documentation~/Network/README.md)。本机 TCP 回环验证命令为 `dotnet run --project Verification~/Network/Network.csproj`。框架和热更调用方的签名已同步变更，发布时需要配套的主包与热更产物。
