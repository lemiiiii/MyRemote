# 遥映 Android 0.12.0

基于 [Moonlight Android v12.2](https://github.com/moonlight-stream/moonlight-android/tree/b48494cb96bff23d8886c4775cc4f39a1075495d)，保留原作者版权及 GPLv3 许可，非官方版本。2026-12-23 修改应用 ID、名称、版本、启动图标和初始画质。仅构建 nonRoot 版本。原有配对数据不会从官方客户端迁移。

使用时先让手机和主机接入获准的网络，手动添加主机的 Tailscale 地址或使用局域网发现，在 Sunshine 上核对 PIN。默认 1080p、60 FPS、8 Mbps。手机使用上游串流与触控功能，Windows 专用的剪贴板协议、工具栏和 Taildrop 面板不包含在 Android 版中。

构建时检出上述提交及递归子模块，在本项目根目录安装 Python Pillow 后执行 python android/prepare.py 上游源码目录。然后在已修改的源码目录执行 ./gradlew :app:assembleNonRootRelease。对应源码压缩包内已经应用上述修改，无需重复运行 prepare.py。使用自己的 Android 签名密钥签署 APK。
