# V0～V3 热更新历史记录

> 该轮专用界面、动画、版本常量、Rabbit 验收资源、构建探针和本地产物已经删除，不再用于后续构建。后续验收使用正式客户端连接测试服务器/CDN，通过正常游戏内容变化确认更新。

## 验收目标

正式 `GameStarter` 使用同一个 Windows IL2CPP Player 验证 YooAsset 资源更新和 HybridCLR 代码更新。测试界面不绑定塔防业务：启动时显示中性的 GameStarter 更新页，资源与代码准备完成后显示登录页，点击按钮才从 YooAsset 加载 Rabbit 模型。

## 四个版本

- V0：Warrior Rabbit，HotGame 1.0.0。
- V1：Mage Rabbit，HotGame 仍为 1.0.0，只验证美术资源热更。
- V2：Mage Rabbit 不变，HotGame 升为 1.0.1；HotGame DLL 生成移动、呼吸变色的提示条，让玩家直接看到代码行为变化，只验证代码热更。
- V3：独立的 Warrior V3 prefab，HotGame 升为 1.0.2；Rabbit prefab Bundle 与 DLL Bundle 都是新文件，代码动画改为反向移动的 V3 标记，同时验证资源和代码热更。

运行时界面同时显示 `代码版本 / YooAsset 资源版本 / 模型名称`，避免只凭日志判断。

## 当时的构建约束

- Player 仅由 V0 构建一次；V1～V3只生成 CDN 更新包。
- 每个版本都使用正式应用标识 `com.Novorizon.GameStarter`、正式包名 `DefaultPackage` 和正式 CDN 目录。
- 验收工具当时只采集一个 Rabbit prefab，并把 Warrior/Mage 映射到同一地址；该工具和地址现已删除。
- V1 构建后必须确认 HotGame Bundle 哈希与 V0 相同。
- V2 构建后必须确认 Rabbit Bundle 哈希与 V1 相同。
- IL2CPP 构建必须执行 `GameResourceBuild.ValidateLinkerPreservation()`，防止 YooAsset 反射文件系统被 UnityLinker 裁剪。

本地 `Artifacts/HotUpdateAcceptance` 已删除，防止旧 EXE 或旧资源包被误当作正式发布内容。
