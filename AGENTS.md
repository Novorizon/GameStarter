# 通用 Unity 开发规范

同一工作区有 [unity-development Skill](../unity-development/SKILL.md) 时，用它补充架构、命名、生命周期和资源管理规范。GameStarter 的具体约定如下。

# 任务理解

- 需求中的「等」「等等」表示前面的条目是举例。结合任务目标和实际调用，补齐同类且确有必要的功能。
- 清理实现时，以正常调用需要的行为为准。保留保证正确性所需的检查，去掉重复判断和多余的异常。已有明确结果可表示的常见失败，直接返回该结果。

# 账号会话生命周期

- 切换游戏账号时，游戏先结束当前会话，释放所有游戏状态和 Manager，再回到登录界面。新账号登录成功后重新初始化游戏状态和 Manager。
- 各 Manager 按实际调用契约初始化和重试。账号切换统一由游戏流程负责，模块无需在旧 Manager 实例上处理动态换号。

# 回答技术问题

- 第一句直接回答。只补支撑结论、消除歧义或影响用户下一步的细节。问到哪一步，就解释哪一步。
- 涉及多个参与方时，写清谁对什么对象做了什么。按需说明什么时候发生、请求发给谁、结果由谁记录。用具体名称区分游戏客户端、游戏服务器、设备上的 SDK 和第三方后端。
- 比较多个方案时用同一个例子。沿用用户和项目中的术语，每个关键动作单独成句，避免为了补齐背景而重复结论。
- 例如，用户问「哪个商店收到发货确认？」直接答「Google Play 的远程订单系统。手机上的 Play Billing 负责把发货确认请求提交给它。」

# 源码目录

- 游戏项目源码统一放在 `Assets/Scripts`。`Game` 放主包游戏代码，`Framework` 放项目内复用的框架模块，两者由 `Game` 编译。
- `HotGame` 放热更源码并定义 `Game.HotUpdate`，其中 `HotGame/PlatformServices` 定义热更程序集 `GameStarter.PlatformServices`。`Editor` 放游戏编辑器代码并定义 `Game.Editor`。游戏资源路径独立于源码目录。

# C# 代码规范

- `if`、`else`、`for`、`foreach`、`while`、`try`、`catch`、`finally` 的执行语句必须另起一行。
- `if`、`else`、`for`、`foreach`、`while`、`do` 等控制语句必须使用大括号，即使只有一条语句。
- 尽量少用三目运算符 `?:`，简单的值选择可以保留。分支涉及 `await`、不同的业务操作或状态修改时，使用带大括号的 `if` 和 `else`。
- `??`、`??=`、`?.` 等可以用于直观的空值处理。表达式涉及异步操作、重要副作用或多层判断时，展开为显式判断。
- 禁止 `if (condition) return;`、`try { Work(); }` 等压缩写法，也不要在同一行放多条语句。
- 大括号使用 Allman 风格，开始和结束大括号各自独占一行。
- 格式调整遵循根目录 `.editorconfig`，保持现有行为。
- 函数声明和调用优先保持一行。整行长度包含缩进、函数名、括号和参数，在 160 列以内时不得为突出参数、命名参数或视觉分组而提前换行。
- 超过 160 列确需换行时，每个参数独占一行，不混用一行多个参数和单参数换行；参数自身的多行 lambda 保留正常块结构。
- 这项参数规则不要求批量压缩或重排对象/集合初始化器；只调整实际需要修改的声明和调用，保持行为与初始化顺序。

防御性编程和错误处理遵循 [Agent 编程规范：合理的防御性编程](Documentation/DefensiveProgramming.zh-CN.md)。

# YooAsset 资源路径

- 代码、配置和清单统一使用 Unity 项目内的完整资源路径。保留 `Assets/` 前缀、完整目录和文件扩展名，大小写与 Unity 中的资源路径一致。例如 `Assets/Datas/Luban/tbexample.bytes`。
- 美术资源放在 `Assets/Arts`。普通表和翻译表统一使用 `Data/Luban/luban.conf`，源 Excel 放在 `Data/Luban/Data`，生成的二进制和清单放在 `Assets/Datas/Luban`。

# 跨对话与 SDK 协作

- 第三方 SDK 的安装、代码接入、项目改动和移植步骤记录在 [第三方 SDK 接入与移植记录](Documentation/PlatformSDKs.zh-CN.md)。每个模块的维护对话更新自己的章节。
- UnityPackages 由 [GameStarter · UnityPackages](codex://threads/01a1baa5-b83d-7812-8ff6-0e0498fdc2bd) 维护；本项目负责 GameStarter、业务接入和真实 Unity 验收。
- 本项目及其子代理不直接修改 UnityPackages 源码、版本、聚合包目录、发行标签，也不切换对方 checkout 的分支。需要 SDK 修复时先按 [交接约定](Documentation/SDKCoordination.zh-CN.md) 描述问题、接口语义与验收条件，交 SDK 维护方处理。
- 不假定两个对话共享文件或运行实例。若确实共用环境，每个任务使用独立 checkout/worktree，不共用一个正在导入或构建的 Unity 项目目录。
- SDK 交付 PR 和固定提交 SHA 后，再更新本项目的 manifest、可选模块目录及 lock，按下方日常验证约定检查。不得自动追踪 SDK main，也不得依赖相邻仓库的 file: 路径。
- 没有跨对话发送工具时明确说明；不得把读取对话、写本地文件或建立需求单说成已发送或已获对方确认。没有实际需求时不建立空 Issue。

# 日常验证

- 日常 Unity 代码和资源修改默认只等待 Editor 完成本次导入与脚本编译，检查项目相关的 Error。工程已打开时使用现有 Editor；否则按 `ProjectSettings/ProjectVersion.txt` 使用本机 Editor，仅传入 `-batchmode -nographics -quit -projectPath <工程路径> -logFile <日志路径>`。本机已验证的 Editor 路径为 `C:/Program Files/Unity 2022.3.62f1/Editor/Unity.exe`。
- 本机 Unity Hub 的 Professional 许可证已激活。自动化沙箱可能无法访问当前 Windows 用户的授权上下文。需要批处理时，优先使用经权限流程允许的本机启动方式，复用已登录 Windows 用户的现有授权。日志中出现许可证刷新失败时，继续看后续的 `Successfully resolved entitlement details`、项目编译结果和退出码。授权已解析且编辑器正常退出时按项目编译结果汇报。只有编辑器实际因授权失败中止时才把授权列为阻塞。
- 进入 Play Mode、冒烟、回归、完整测试、构建和设备验收仅在用户明确指定时执行，按指定范围运行。
- 仅修改文档等不影响 Unity 导入或编译的文件时，只检查对应的文本差异。

# 交付约定

- 用户已授权：本仓库的改动完成相关验证并通过 GitHub 检查后，直接将对应 PR 合并到 `main`，无需再次逐项确认。
- 检查失败或存在冲突时，先修复并重新验证，再合并；不绕过分支保护。
- 已发布的版本标签保持不变。
