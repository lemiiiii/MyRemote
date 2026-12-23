# 遥映

遥映（原 MyRemote）是 Windows 10/11 x64 远程桌面启动器，使用 Moonlight Qt 连接已授权的 Sunshine 设备。可从本机 Tailscale 读取设备，也支持手动填写私有 IPv4。

[下载最新安装包](https://github.com/lemiiiii/MyRemote/releases/latest) · [使用指南](installer/guide.txt)

![模拟设备界面](installer/preview.png)

## 0.11.0 会话工具

![串流工具栏示例](installer/toolbar.png)

窗口顶部中央可打开工具栏。支持会话管理、授权剪贴板确认后粘贴、Taildrop 文件收发、Sunshine 应用列表和切屏。两端测速需要双方选择对方并确认角色，测量的是 TCP 吞吐量。码率变化须确认重连。虚拟显示器需事先安装配置。手机连接助手调用官方 Moonlight Android。

## 使用

1. 在被控电脑配置 [Sunshine](https://github.com/LizardByte/Sunshine)，在控制电脑安装遥映。跨网需另行配置获准的专网，例如 [Tailscale](https://tailscale.com/download/windows)。
2. 选择设备并点击「首次配对」，在被控端的 Sunshine 管理页面批准 PIN。仅接受自己发起的请求。
3. 点击「连接桌面」。默认使用 2560×1440、60 FPS、HEVC、8 Mbps 和窗口模式。在线仅表示组网状态。

安装包不安装网络服务，也不修改防火墙。地址保存在当前用户的 %LOCALAPPDATA%\MyRemote。Moonlight 自行管理配对信息。卸载后要撤销访问，请在被控端解除配对。

## 更新

点击「检查更新」读取本仓库最新正式版的 update.json。确认后客户端从对应版本的 GitHub Release 下载安装程序，核对文件大小和 SHA-256，再打开安装向导。安装包未签名，依赖 GitHub 发布权限与 HTTPS 提供来源保障。更新文件保存在 %LOCALAPPDATA%\MyRemote\Updates。没有后台定时检查。

## 构建和验证

在 Windows x64 上使用 PowerShell 7 和系统 .NET Framework 4.8 编译器运行：

    pwsh -File ./build.ps1

脚本校验依赖、编译客户端、运行自测并生成 Inno Setup 安装包和 installer/build/update.json。发布新版时修改 Updates.cs 的 CurrentVersion，重新构建，将安装包及 update.json 一起上传到 v版本号 的 GitHub 正式 Release。

发布后运行以下命令，退出码 0 表示版本匹配且线上安装包通过校验，不会执行下载的文件。

    (Start-Process ./installer/build/payload/遥映.exe -ArgumentList '--verify-release' -Wait -PassThru).ExitCode

## 第三方组件

安装包随附独立的 [Moonlight Qt 6.2.0](https://github.com/moonlight-stream/moonlight-qt/releases/tag/v6.2.0)，使用标准用户配置模式。[对应源码及子模块](https://github.com/moonlight-stream/moonlight-qt/tree/v6.2.0) · [GPL v3](https://github.com/moonlight-stream/moonlight-qt/blob/v6.2.0/LICENSE)。Sunshine 和 Tailscale 需单独安装。
