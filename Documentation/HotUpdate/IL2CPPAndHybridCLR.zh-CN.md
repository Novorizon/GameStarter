# IL2CPP、代码裁剪与 HybridCLR 发布检查

本文记录 IL2CPP Player 与 HybridCLR 热更共同涉及的构建风险。Editor、Mono 和脚本编译通过不能代替 IL2CPP Player 验收。

## 已发生的问题

2026-11-22 的 Windows IL2CPP Player 首次启动出现：

```text
MissingMethodException: Default constructor not found for type YooAsset.DefaultBuildinFileSystem
```

YooAsset 的 `FileSystemParameters.CreateFileSystem` 使用 `Activator.CreateInstance(type, true)` 创建文件系统。构造函数只通过反射使用，UnityLinker 无法从静态调用图证明它会被调用，因此在 IL2CPP 构建中裁掉了构造函数。源码中“存在这个构造函数”不代表 Player 中仍然存在。

当时启动流程随后退回其他资源路径并输出 Ready，掩盖了内置文件系统初始化失败。因此验收不能只看最终 Ready，还必须拒绝初始化阶段的异常和错误日志。

修复位于 `Assets/Game/Runtime/Startup/link.xml`，显式保留 YooAsset 的四个默认文件系统：

```xml
<assembly fullname="YooAsset">
  <type fullname="YooAsset.DefaultBuildinFileSystem" preserve="all" />
  <type fullname="YooAsset.DefaultCacheFileSystem" preserve="all" />
  <type fullname="YooAsset.DefaultWebServerFileSystem" preserve="all" />
  <type fullname="YooAsset.DefaultWebRemoteFileSystem" preserve="all" />
</assembly>
```

这些类型属于第三方 YooAsset 程序集，项目不能直接给内部类型添加 `[Preserve]`。Unity 2022.3 的 `link.xml` 应放在项目 `Assets` 目录；不要只把它放进 UPM package。`GameDataPlayerBuildCheck` 会在正式 Player 构建前检查以上规则，缺少任一项就停止构建。

## 三类不同问题

### 1. UnityLinker 托管代码裁剪

典型对象：

- `Activator.CreateInstance`、`Type.GetType`、`Assembly.GetType` 和字符串类型名。
- 反射调用的方法、构造函数、属性和序列化成员。
- 只由 AssetBundle、Prefab、配置或依赖注入容器引用的 AOT 类型。
- 只靠 `RuntimeInitializeOnLoadMethod`、原生回调或外部 SDK 进入的程序集。

处理方式：优先让调用关系可静态分析；确实需要反射时，对自己拥有的类型使用 `[Preserve]`，对第三方或需要精确控制的成员使用项目内 `link.xml`。只把 Managed Stripping Level 调低不能证明安全，也不能代替保留规则。

### 2. AOT 泛型与补充元数据

热更 DLL 可以在发布后新增对 AOT 泛型的使用，但 IL2CPP 主包可能没有对应的泛型实现或完整元数据。HybridCLR 的 AOT 补充元数据解决的是这一层，不会恢复已经被 UnityLinker 删除的任意业务入口。

当前工程在构建新 Player 时执行 HybridCLR `GenerateAll`，从该 Player 对应的裁剪后 AOT DLL 生成并暂存补充元数据。运行时必须先检查 `LoadMetadataForAOTAssembly` 的返回值，再按依赖顺序加载 HotGame DLL。更新包构建通过 `CrossCheckAot` 检查它是否仍能使用主包基线提供的 AOT 元数据。

补充元数据必须与目标 Player 的 AOT 程序集匹配。不能从另一次 Player 构建随意拿 DLL 混用，也不能把“加载返回 OK”当成所有反射类型都已保留。

### 3. 方法桥接、反向 P/Invoke 与原生边界

热更代码调用 AOT、AOT 调用热更、委托回调原生代码，以及新增 P/Invoke/反向 P/Invoke 签名时，可能需要新的 MethodBridge 或包装代码。这些内容属于主包生成的原生代码，不能靠下载一个新 C# DLL 补齐。

构建新 Player 前必须重新执行 HybridCLR 全量生成。已发布主包无法支持的新桥接签名、AOT 契约变更、原生插件变更或程序集拓扑变更，应发布新 Player，而不是强行作为 HotGame 更新。

## 何时必须重新发布 Player

出现以下任一项时按新主包处理：

- 修改 `Game.Framework.HotUpdate` 等 AOT/HotGame 共享契约或 AOT 类型布局。
- 修改 `link.xml`、`[Preserve]`、裁剪级别或 IL2CPP/HybridCLR 生成配置。
- 新增当前主包没有的方法桥接、P/Invoke、反向 P/Invoke 或原生插件能力。
- AOT 程序集、Unity 版本、HybridCLR 版本、目标平台或 Development/Release 构建选项发生变化。
- 更新构建发现新的 AOT 元数据需求无法由当前主包基线满足。

普通美术、配置和与现有主包契约兼容的 HotGame 逻辑可以继续通过同一个 YooAsset 版本发布。

## 发布检查清单

新 Player：

1. 固定 Unity、HybridCLR、YooAsset 版本和目标平台。
2. 以当前 HotGame 程序集执行 HybridCLR 全量生成；检查生成的 `link.xml`、AOT 泛型引用、MethodBridge 和裁剪后 AOT DLL。
3. 运行项目构建前校验，确认手写反射入口的保留规则仍在。
4. 构建正式 IL2CPP Player，不以 Editor/Mono 结果替代。
5. 从空缓存启动，检查完整日志中不存在 `MissingMethodException`、`TypeLoadException`、`ExecutionEngineException`、AOT 元数据错误或桥接错误。
6. 再执行资源热更、代码热更和资源+代码热更三条路径。

HotGame 更新：

1. 使用当前线上 Player 基线的 AOT 输出和契约构建。
2. 先下载匹配版本的 Manifest、资源、AOT 元数据和所有 HotGame DLL。
3. AOT 元数据全部返回 OK 后，再按依赖顺序加载 DLL，最后创建 `IGame` 入口。
4. 将任何新的保留规则或原生桥接需求视为新 Player 需求。

## 本次验证证据

Windows IL2CPP 基线与三轮正式路径 CDN 验收已经通过：

- V0：`HOT_GAME_READY 1.0.0`、`GAME_STARTER_READY`。
- V1 仅美术：只下载布局 Bundle，代码仍为 `1.0.0`。
- V2 仅代码：只下载 HotGame Bundle，运行版本为 `1.0.1`。
- V3 美术与代码：只下载对应两个 Bundle，运行版本为 `1.0.2`。

修复后日志不存在 `DefaultBuildinFileSystem` 构造异常和 `BuildinCatalog` 错误。服务器版本指针已恢复 V0。

参考：[Unity 2022.3 托管代码裁剪](https://docs.unity3d.com/2022.3/Documentation/Manual/ManagedCodeStripping.html)、[HybridCLR Unity package](https://github.com/focus-creative-games/hybridclr_unity)。
