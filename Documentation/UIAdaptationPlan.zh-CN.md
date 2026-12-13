# UI 适配实施上下文

本文只保存已经确认的决定和实施顺序。后续每一步只处理本步骤范围，不提前改动后续内容。

## 已确认的边界

- 当前任务只实现与具体页面无关的 UI 多分辨率通用能力。
- UI Package 提供 `UISettings` 类型、配置校验、根 Canvas 与 `CanvasScaler` 应用、`UISafeArea` 和通用验证样例。
- GameStarter 只提供项目级 `UISettings.asset` 具体值，并负责固定 Package 版本后的真实 Unity 验收。
- 页面结构、锚点、背景、按钮、九宫格、横竖屏版式和 Safe Area 挂载位置不在当前任务范围内。
- 不新增 `UIResolutionManager`、`UIScreenAdapter` 等重复模块；Unity 内置能力满足需求时不再实现一份。

## 当前项目基线

- UI 设计参考分辨率：`1920 × 1080`。
- Canvas 缩放：`Scale With Screen Size`。
- Screen Match Mode：`Expand`。
- Reference Pixels Per Unit：`100`。
- `Expand` 下 `matchWidthOrHeight` 不参与缩放计算。

## 实施步骤

1. **配置契约**：Package 完整定义、校验并应用 CanvasScaler 配置；GameStarter 提供具体资产，并在运行时验证根 Canvas。
2. **根 Canvas 响应**：验证相同比例缩放、不同宽高比扩展和窗口尺寸变化；Unity 内置行为正确时不增加运行时代码。
3. **Safe Area 通用能力**：验证现有 `UISafeArea` 在 Overlay、Camera Canvas、方向和安全区变化下的行为。
4. **变化契约**：确认 Canvas、RectTransform 和 Safe Area 已提供需要的变化响应；没有实际调用方时不增加屏幕 Manager 或事件。
5. **非业务样例**：在 Package `Samples~` 使用简单色块展示整体缩放、Expand、锚点、Stretch 和 Safe Area，不进入正式 Player。
6. **验收矩阵**：验证相同比例、不同宽高比、窗口缩放、横竖屏、安全区、Overlay 和 Camera Viewport。

## 当前进度

- 第 1 步：已完成。Canvas 配置提交 `898f5ad0132fe037c249db915717b18496363aaa` 已接入；GameStarter 已在 Unity 2022.3.62f1 的真实 Play Mode 验证根 Canvas 使用 `Scale With Screen Size`、`1920 × 1080`、`Expand` 和 `Reference Pixels Per Unit = 100`。
- 第 2 步：已完成。在同一次真实 Play Mode 中连续调整 Free Aspect Game View，验证相同比例缩放、不同宽高比扩展、横屏与竖屏切换及恢复参考尺寸。所有通用 UI 层均持续 Stretch 到根 Canvas；Unity 内置响应已满足需求，未增加运行时代码。
- 第 3 步：已完成。Package 提交 `d7608888df68c3c64f321063eb57327372e7ef04` 修复 Device Simulator 中设备像素与渲染像素混用的问题；GameStarter 使用 Unity 2022.3.62f1 官方 Device Simulator 验证 Overlay、横屏方向变化、Camera Viewport、单轴控制、禁用恢复及全屏背景隔离。
- 第 4 步：已完成。确认 Unity 与现有 `UISafeArea` 已覆盖需要的变化响应，没有通用调用方需要新的屏幕 Manager 或全局变化事件，因此未增加运行时代码。
- 第 5 步：已完成。Package 提交 `526345540f23ea5934f271108447166dcccf6473` 增加纯场景样例 `UI Adaptation`；样例不含业务页面、脚本或新的运行时类型。
- 第 6 步：已完成。最终验收矩阵已在固定 Package 提交 `526345540f23ea5934f271108447166dcccf6473` 上闭合；没有新增运行时代码或常驻测试代码。

## 第 2 步验收结果

| 运行时视口 | Canvas 缩放 | 根 Canvas 逻辑尺寸 |
| --- | ---: | ---: |
| `1280 × 720` | `0.6667` | `1920 × 1080` |
| `2048 × 1152` | `1.0667` | `1920 × 1080` |
| `1024 × 768` | `0.5333` | `1920 × 1440` |
| `1680 × 1050` | `0.8750` | `1920 × 1200` |
| `2100 × 900` | `0.8333` | `2520 × 1080` |
| `720 × 1280` | `0.3750` | `1920 × 3413.33` |
| `1920 × 1080` | `1.0000` | `1920 × 1080` |

## 第 3 步验收结果

- 模拟设备画面为 `2340 × 1080`，实际渲染面为 `640 × 480`，用于确认实现不会混用设备像素和渲染像素。
- LandscapeRight 安全区投影为约 `(0.0513, 0.0333)..(0.9744, 0.9556)`。
- LandscapeLeft 安全区投影为约 `(0.0256, 0.0444)..(0.9487, 0.9667)`，方向变化后自动刷新。
- Camera Viewport 从 `(0.02, 0.02, 0.96, 0.96)` 改为 `(0.1, 0.1, 0.8, 0.8)` 后自动重新投影。
- `FitHorizontal = false` 只恢复横轴；禁用组件恢复原始 anchors 和 offsets；同级全屏背景保持不变。

## 第 4 步变化契约

- 根 Canvas 的分辨率和窗口尺寸响应归 `CanvasScaler` 所有，业务不订阅屏幕尺寸来重复计算缩放。
- RectTransform 尺寸、父节点和 Canvas 层级变化由 Unity 回调驱动。
- `UISafeArea` 的快照检查补足 Unity 没有独立通知的 `Screen.safeArea`、同尺寸方向变化、Camera Viewport 和相机矩阵变化。
- 快照没有变化时不写 anchors 或 offsets；现有回归已验证连续 120 帧不会重复写布局。
- 不新增 `UIResolutionManager`、`UIScreenAdapter` 或全局屏幕变化事件。只有出现与 UI 布局无关、确实需要消费屏幕状态的模块时，才重新评估公开事件。
- 启动画面、玩家主页和塔防原型仍有各自的旧安全区轮询。它们属于具体页面实现，不在本轮通用能力中修改；后续改造对应页面时，交互内容改挂 `UISafeArea`，随后删除页面自己的重复安全区计算。

## 第 5 步非业务样例

- 样例位于 UI Package 的 `Samples~/Adaptation`，通过 Package Manager 的 **UI Adaptation** 入口按需导入，不进入 GameStarter 正式 Player。
- 样例只包含 `UIAdaptation.unity` 和说明文档，场景仅使用 uGUI 与现有 `UISafeArea`；没有新增 C# 文件、类、函数或异常处理。
- 场景使用全屏背景、固定 `1920 × 1080` 参考区域、安全内容区、四角锚点和横向 Stretch 色块，分别展示整体缩放、`Expand`、锚点、Stretch 与 Safe Area 的职责边界。
- GameStarter 已通过真实 Package Manager 导入该样例，并在同一次 Play Mode 中验证 `1280 × 720`、`960 × 720`、`1680 × 720` 和 `720 × 1280` 四种实际 Game View。
- Package 侧已使用 Unity 2022.3 官方 Device Simulator 验证 `2340 × 1080` 非满屏安全区。第 3 步的 GameStarter 验收已经独立覆盖方向变化与 Camera Viewport。
- 验收结束后已删除 GameStarter 中的导入副本和临时验收脚本；正式工程只保留 Package 内的可选样例。

## 第 6 步最终验收矩阵

| 验收项 | 实测环境与输入 | 结果 |
| --- | --- | --- |
| 根 Canvas 配置 | Unity 2022.3.62f1 Play Mode；`1920 × 1080`、`Expand`、RPPU `100` | 通过 |
| 相同比例缩放 | `1280 × 720`、`2048 × 1152`、`1920 × 1080` | 通过；逻辑尺寸保持 `1920 × 1080` |
| 常见非 16:9 比例 | `1024 × 768`、`1680 × 1050` | 通过；Canvas 按 `Expand` 扩展，不裁掉参考区域 |
| 超宽屏 | `2100 × 900`；样例另验 `1680 × 720` | 通过；左右扩展，全屏背景持续铺满 |
| 竖屏 | `720 × 1280` | 通过；参考区域保持比例，Canvas 上下扩展 |
| 连续窗口变化 | 同一次 Play Mode 连续切换上述视口后恢复 `1920 × 1080` | 通过；无需业务轮询或额外屏幕 Manager |
| Package 样例契约 | 通过 Package Manager 导入 `UI Adaptation`，检查层级、CanvasScaler、四角锚点和横向 Stretch | 通过；样例不含 C# 文件 |
| Overlay Safe Area | 官方 Device Simulator，设备画面 `2340 × 1080`，渲染面 `640 × 480` | 通过；安全区正确投影到实际 Canvas |
| 方向变化 | LandscapeRight 切换 LandscapeLeft，屏幕尺寸不变但安全区变化 | 通过；anchors 自动刷新 |
| Camera Viewport | Viewport 从 `(0.02, 0.02, 0.96, 0.96)` 改为 `(0.1, 0.1, 0.8, 0.8)` | 通过；安全区重新投影并限制在相机视口内 |
| 单轴控制 | `FitHorizontal = false` | 通过；只恢复横轴，纵轴继续适配安全区 |
| 组件禁用恢复 | 运行时禁用 `UISafeArea` | 通过；恢复原始 anchors 和 offsets |
| 背景隔离 | 全屏背景与 `SafeContent` 为同级节点 | 通过；Safe Area 只约束交互内容，不缩小背景 |
| 稳定帧 | 输入快照不变时连续运行 120 帧 | 通过；不重复写 anchors 或 offsets |
| 清理后编译 | 删除所有临时验收脚本和导入副本后执行 Unity Batch Mode | 通过；返回码 `0` |

验收日志位于本机 `Artifacts/EditorCompile`：`ui-adaptation-step2-runtime.log`、`ui-adaptation-step3-runtime.log`、`ui-adaptation-step5-runtime.log` 和 `ui-adaptation-step5-final.log`。本矩阵验证的是通用 UI 适配能力；具体业务页面、实体手机和目标平台 Player 的视觉验收仍由对应页面或发包任务负责。
