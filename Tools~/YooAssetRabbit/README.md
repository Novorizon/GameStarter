# GameStarter PC 资源热更验证

`Build.ps1` 从 GameStarter 的包和 URP 设置创建独立 Unity 测试工程。它从 Rabbits 复制战士兔和法师兔的模型及材质，以同一个 `Rabbit` 地址收集到 `DefaultPackage`，并分别生成资源版本 `0.0.1` 和 `0.0.2`。Windows x64 客户端的程序版本固定为 `0.0.1`。进游戏的按钮直接进入 `RabbitShowcase` 并通过 `ResourceManager` 加载模型。

```powershell
& 'Tools~/YooAssetRabbit/Build.ps1'
node 'Tools~/YooAssetRabbit/Smoke.mjs'
```

构建产物位于 `Artifacts/YooAssetRabbit/`，包含 `PC-0.0.1/`、`CDN-Baseline/` 和 `CDN-Patch/`。运行 `GameStarter.exe` 打开测试客户端。`-rabbit-cdn <URL>` 可覆盖内置下载地址，`Build.ps1 -BundlesOnly` 可只重建资源包。首次构建使用 GameStarter 本机已解析的 Unity 包缓存。

启动时先从 CDN 地址创建 Host 参数，调用 `ResourceManager.InitializeAsync(parameters, token)` 挂载文件系统，再由 `DownloadAsync` 检查 `DefaultPackage.version`、更新 Manifest 并下载缺失 bundle，完成后才显示试玩登录。后续启动复用 YooAsset 下载缓存；不配置有效 CDN 时使用 Offline 内置资源。

本机冒烟测试用回环 HTTP 服务先提供基线，接着切换到补丁，再重启一次验证缓存。它核验三个阶段使用同一个 EXE，保存启动、下载及场景的截图和日志。程序使用 Mono 运行，适用于 YooAsset 资源更新试验。正式 GameStarter 同样由 YooAsset Package Manifest 选择版本；HotGame DLL 作为同一 Package 的普通资源下载。

预设阿里云地址为 `https://15000.top/game-updates/assets/com.novorizon.gamestarter.rabbittest/windows-x64/DefaultPackage/`。云端使用独立测试目录，先发布 `CDN-Baseline/` 并验证基线。晋升时把 `CDN-Patch/` 的 `.bundle`、`.bytes`、`.hash` 文件上传至同一目录并验证可读取，最后原子替换 `DefaultPackage.version`。原始 `GameStarter.exe` 再启动即可进行云端热更验收。

2026-11-19 已经主机 6 向阿里云发布并完成公网验收。PC 0.0.1 先以资源 0.0.1 显示战士兔，再下载 4 个 bundle（6,183,312 字节），以资源 0.0.2 显示法师兔。补丁下载阶段显示进度，完成后才进入试玩登录。再次启动时下载数为 0。三次运行的截图和日志保存在 `Artifacts/YooAssetRabbit/AliyunSmoke/`，公开版本指针为 `0.0.2`。
