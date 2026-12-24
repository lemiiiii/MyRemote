# 遥映 · Sunshine 实验性 NVENC 动态调节

适用于 Windows x64 和 NVIDIA 独立 NVENC 路径。基于 [LizardByte/Sunshine 63d35f7](https://github.com/LizardByte/Sunshine/tree/63d35f702ee9e362e43263742981836ec0710384)，修改脚本和控制算法按 GPL-3.0-only 提供。保留上游许可、依赖和版权。本目录不随普通客户端安装。

## 构建与启用

1. 手动运行本仓库的 Adaptive Windows host 工作流。它检出固定版本及递归子模块，用 prepare.py 应用修改，并用上游 Windows 工具链构建。目标是供本机测试的 sunshine.exe，仅适配上面的精确版本。单测可用 C++20 编译 test.cpp 运行。
2. 在确认没有需要保留的会话后停止 SunshineService。保留原版程序与 config/sunshine.conf 的备份。在相同版本的安装中替换 sunshine.exe，保留原配置、证书、配对记录、服务、工具和资源。
3. 在 sunshine.conf 加入独立一行 yaoying_floor_kbps = 1000 并启动服务。0 或不配置时关闭功能。该选项影响此主机上的所有受支持会话，包括官方 Moonlight 客户端。关闭服务后还原两个备份并启动服务即可回退。

## 工作方式与验证

- 每个会话独立维护编码目标。视频上限来自协商后的视频码率，可能低于控制端填写的总码率。最低目标取配置下限与协商值的较小者，非零配置最低按 500 kbps 处理。
- 控制线程每秒采样 ENet 往返延迟。连续两次显著升高或收到多次关键帧、参考帧恢复请求时降速，稳定六次后逐步恢复。恢复请求仅为画面受损的间接信号。不会自动重连、改变分辨率或帧率。
- 编码线程在帧边界调用 nvEncReconfigureEncoder，无需重建编码器。不支持动态码率的驱动保持原行为。调用失败则停止动态调节，保留上次成功的码率。
- 查看 Sunshine 日志中的 Yaoying adaptive NVENC ready、Yaoying NVENC applied Kbps 和 Yaoying NVENC fixed rate fallback。用 Moonlight 统计核对实际接收和掉帧。目标码率与静止画面时的实际流量会不同。
- 主机调节沿用现有连接，不增加公网端口。Windows 遥映可选的 Tailscale 连接前测速与此功能独立。

## v2 接口

启用主机调节后，配置的最低值和协商视频上限共同约束起点。仅当本机遥映为选定 Tailscale 控制设备开启回传，才使用同一 Windows 会话内、按对端地址区分的 32 字节共享内存。仅读取 60 秒内的单次起始建议，未收到时默认最多 8000 kbps。控制线程约每秒更新最近已应用的目标和协商视频上限。没有传输画面、按键、剪贴板或日志。未授权设备无法通过此接口取得反馈。变更设备时须重新授权。

在测试设备上可用 25 Mbps 上限进行验收。启动日志的 Yaoying start / ceiling Kbps 应显示起始目标和视频上限。网络稳定时观察后续 Yaoying NVENC applied Kbps 以及控制端悬浮窗。启动自检阶段的 1000 → 800 kbps 仅用于测试驱动。
