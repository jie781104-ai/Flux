## Flux 10.2.0 · 赛后核对

- 极限模式不会因为帧率下降、网络波动或测帧中断提前结束。手动结束、退出游戏或退出 Flux 仍会还原临时设置。
- 本机识别 VALORANT 地图就绪状态，过滤大厅、选人、加载和已识别的过渡片段。闪电 → 优化明细可查看赛后核对。调整前后数据不足时明确提示，不能据此断定因果。
- 复查密集慢帧与游戏线程、硬缺页和后台负载。区分网关和双公网尖峰，结合可用的游戏入站统计。只有在网络对照关闭且智能上传保护开启时才按需自动限速。保留原有反馈选择。
- 设置 → 滚轮复测可检查反向信号。只在测试区生效，不改键。训练场 3+3 轮校准显示实测差值，未验证排位增益。

已安装的官方 10.1.x 桌面版可在游戏和专注结束后选择「设置 → 检查更新 → 立即更新」。10.0 及更早版本或便携版请退出旧版，下载下方 **Flux-Setup.exe** 安装一次。

## English

Extreme Mode stays on through performance drops and probe interruptions. Temporary changes are restored on manual stop or game exit. Review confirmed changes and comparable samples after a match. Missing evidence stays inconclusive. Local map filtering, frame and network diagnostics, a wheel direction test and three runs per calibration group are included. No ranked FPS gain is claimed.

Installed 10.1.x users can update in Settings while idle. For older or portable builds, exit Flux and run **Flux-Setup.exe** once.
