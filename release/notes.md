[一键下载 Windows 版 / Download](https://github.com/jie781104-ai/Flux/releases/download/v9.1.2/Flux-Setup.exe) · [官网 / Website](https://jie781104-ai.github.io/Flux/) · [公开反馈 / Issues](https://github.com/jie781104-ai/Flux/issues/new/choose)

### 遇到瞬移、网络卡顿或提升不明显
- 新用户开启极限模式时默认使用「网络对照模式」。升级保留之前的选择。请在右下角闪电面板确认此项已打开。对局中不进行主动 Ping 探测、无线调整、应用流量监测或上传限速。已暂停探测时，公网读数留空。
- 退游后，本机报告会显示网卡或网关变化，并核对 Windows 的无线断开记录。记录覆盖所有无线网卡，不能当成游戏丢包率。修正将开局前的网络探测误列为本局异常的问题。
- 进入「回放 → 实战低帧」可跳转至平均帧率最低的连续 5 秒。窗口排除缺秒及不完整区间，仍可能包括加载。减少帧采样的重复分组和排序，实际游戏收益因设备和场景而异。
- 修复直接启动到托盘时的窗口冲突。退出游戏和旧版 Flux 后再安装。
- 赛后自动反馈在首次开启时默认勾选，确认后生效，可关闭并保持关闭。新增无线事件时间和 5 秒定位数据仅在本机使用。[反馈范围与撤回](https://github.com/jie781104-ai/Flux#数据与联网)

### English
New users start Extreme with Network comparison enabled. Existing settings are preserved. Check the lightning panel if movement snaps back. Active probes, app traffic monitoring, Wi-Fi changes and upload limits pause during comparison. Local reports check Wi-Fi disconnects and the replay highlights the slowest continuous five seconds. Fixed direct tray startup. The new local details are not included in feedback.

Windows x64 · .NET Framework 4.8 · WebView2. Quit Flux and the game before installing. Unsigned installer / 安装包未签名，请核对来源和校验码。

**SHA-256 · Flux-Setup.exe**

`77FE073C3FDE4B18E763923927F95DC9F017C12AA2D475BD8284C388B63F0E22`
