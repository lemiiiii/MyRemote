# 遥映

遥映（原 MyRemote）是 Windows 10/11 x64 远程桌面启动器，使用 Moonlight Qt 连接已授权的 Sunshine 设备。可从本机 Tailscale 读取设备，也支持手动填写私有 IPv4。

[下载最新安装包](https://github.com/lemiiiii/MyRemote/releases/latest) · [使用指南](installer/guide.txt)

![模拟设备界面](installer/preview.png)

## 0.13.1 智能码率

在「串流设置」右上角选择智能码率、流畅优先、画质优先或手动码率。前三种模式在新建桌面或应用会话前自动选取请求值，保留所选分辨率和帧率。默认 8 Mbps 上限，可手动提高。Tailscale 路径尚未直连时，会先用最多 5.2 秒预热，再开始采样。切换模式会保存，手动重连沿用上一次请求。

若要自动实测，在被控端选择控制设备，点击「智能码率 → 被控端 · 允许选中设备自动测速」。仅允许一个指定的 Tailscale 节点，双方节点身份和地址都必须匹配。每次最多 1 MiB，退出或切换设备暂停，再次选中恢复，可在同一菜单撤销。不会自动更改防火墙。无法实测时，优先复用该设备 5 分钟内的双向测速结果，否则根据往返延迟保守估算，最多 8 Mbps。未收到 Ping 不等于丢帧。

实时调节需要另行部署[适配版 Sunshine](adaptive-host/README.md) 并开启 NVENC 调节。普通 Windows 安装包只更新遥映，原版 Sunshine 仍可使用连接前选码率。手动模式只关闭控制端的自动选择。

## 会话工具与 Android

![串流工具栏示例](installer/toolbar.png)

窗口顶部中央可打开工具栏。支持会话管理、授权剪贴板确认后粘贴、Taildrop 文件收发、Sunshine 应用列表和切屏。两端测速需要双方选择对方并确认角色，测量的是 TCP 吞吐量。手动修改请求值须确认重连。

两端授权共享剪贴板后，在串流顶部工具栏点击「Ctrl+V」，或从「更多 → 管理当前会话」开启。默认关闭，仅本次共享且串流窗口在前台时生效。对端确认写入后再发送粘贴快捷键。超时、内容变化或切换窗口时会取消。若快捷键冲突，请用工具栏「粘贴」。

「更多 → 屏幕与虚拟屏管理」列出本机活动屏幕和显示适配器。试用分辨率或刷新率后，15 秒内未确认会尝试恢复。请在要调整的电脑上操作，切换可能短暂中断画面。不会安装或启用虚拟显示驱动。

[遥映 Android](android/README.md) 基于 Moonlight Android，独立安装，免 Root。手机和主机接入获准的网络后，在手机添加主机并在 Sunshine 核对首次配对 PIN。默认 1080p、60 FPS、8 Mbps。手机支持串流和触控，暂不含 Windows 的剪贴板协议及文件面板。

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
