# 更新站点部署

既有 Nginx/HTTPS：15000.top:443。游戏 TCP 15000.top:22370 不经过本下载配置。

在现有 HTTPS server 中包含 nginx-game-updates.conf，文件映射为：

- /game-updates/assets/ → /srv/gameserver/updates/assets/

由服务器管理员创建目录、赋予发布账户写入权限和 Nginx 读取权限，nginx -t 通过后 reload。不要用新 server 块覆盖已有网站或证书配置。

将客户端 `Artifacts/Publish/assets/` 按原结构上传。每个平台的 `DefaultPackage` 目录同时包含普通资源、HotGame DLL、AOT 元数据和 YooAsset Manifest。先上传 Bundle 与 Manifest，最后原子替换 Package 版本指针。模板只提供静态文件，不需要 TCP 游戏进程读取这些目录。

客户端 `resourceCdnUrl` 直接指向对应的 `DefaultPackage` 目录。AOT 契约不兼容的更新使用新的 Player 和独立 CDN 路径，避免旧主包加载不兼容代码。

旧 WR 流程保留的 patches/ 可继续服务旧主包，不要删除既有发布文件。新流程不再上传独立 DLL 或 `release.json`；详见 [统一下载](../Documentation/UnifiedDownloads.zh-CN.md) 与 [WR 备份](../Documentation/UnityWebRequestBackup.zh-CN.md)。
