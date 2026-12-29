# Flux 9.0.0 · Windows x64

把帧率、电脑负载和网络延迟放在同一条时间线上。对局卡顿时，可以逐秒对照电脑和网络发生了什么。

[下载 Windows 版 / Download](https://github.com/jie781104-ai/Flux/releases/latest/download/Flux-Setup.exe) · [官网 / Website](https://jie781104-ai.github.io/Flux/) · [反馈 / Issues](https://github.com/jie781104-ai/Flux/issues/new/choose) · [SHA-256](https://github.com/jie781104-ai/Flux/releases/latest/download/SHA256SUMS.txt)

![Flux in light mode](docs/media/zh-sun.jpg)

## 安装和使用

1. 从发布页下载 Flux-Setup.exe，双击安装。升级前请先结束游戏，从托盘退出 Flux。安装仅对当前用户生效，桌面会出现 Flux 图标。需要 64 位 Windows、.NET Framework 4.8 和 WebView2。本体验版未签名，请核对发布来源与 SHA-256。
2. 拖动底部导航切页。点右上角的圆点切换七种底色，F11 切换全屏。移动鼠标同时读取两张图，单击定格，方向键逐秒查看，Esc 返回。缺失的数据留空。动画有约一秒缓冲。
3. Wi-Fi 已连接却无法访问网页时，选择「概览 → 无线检测」。检测到适用的问题后点「一键修复」。Flux 会先复查，按情况刷新 DNS 缓存或尝试为当前无线网卡续租动态地址，再自动复测。续租可能短暂影响连接。不会改写 DNS 服务器或静态地址。校园网登录需自行在浏览器完成。路由器和运营商故障需要网络管理方处理。
4. 右下角闪电打开专注面板。「一键开启极限模式」立即生效，「游戏启动时自动开启」控制以后的对局。使用前保存工作，查看优化预览。结束后检查恢复结果。帧率采集主要针对《无畏契约》，部分功能需要管理员权限。
5. 在「回放 → 实战低帧」点击异常片段查看前后各 10 秒。旧回放没有逐帧分布时，0.1% Low 留空。可在设置或回放的「反馈体验与数据授权」选择场景，导出报告，或在已连接的版本中自愿提交。已接入发布渠道的版本可检查新版并打开发布页。Windows「已安装的应用」可卸载当前版本，个人数据和旧版备份保留。

## 数据与联网

网络页可暂停探测。延迟为网关及公网探测值，不能替代游戏服务器延迟。无线检测会测试 1.1.1.1、8.8.8.8 的 443 端口，以及微软联网探测页、微软网站和 example.com。自动检测默认关闭，修复需用户点击。公开版本会向 GitHub 查询最新 Release。请勿在公开反馈中提供个人地址、Wi-Fi 名称、账户或未经检查的报告。

## 反馈和隐私

默认不上传对局。导出 JSON 只在本机生成文件，由你决定是否分享。未接入接收服务的版本不会显示在线发送开关。已连接版本的手动发送需要单次同意，可选附上当前电脑硬件和回放摘要。单独开启自动分享后，今后极限模式退游时会发送符合条件的汇总，不包含评论或历史回放。关闭后停止新上报。报告不包括游戏账号、路径、原始日志、网络名称和进程列表。请勿在留言中填写私人信息。Cloudflare 为建立连接会处理来源 IP，应用数据库不保存 IP。维护者可在私有看板中查看最近 30 天的报告，超期隐藏并每日清理。可在原 Windows 账户的反馈面板撤回这台电脑发出的报告，请保留本机撤回凭据。公开 GitHub Issues 与私有报告分开，请勿在 Issues 贴个人数据。

## English

Compare frame times, CPU load and public ping on a shared timeline. Download Flux-Setup.exe for Windows x64 with WebView2 and .NET Framework 4.8. Exit the game and quit Flux from the tray before upgrading. This preview is unsigned. Verify the source and checksum. The installer adds a desktop shortcut for the current user.

Use F11 for fullscreen. Hover over either chart, click to freeze, use arrow keys to move and Esc to resume. Missing data stays blank. Public ping is separate from game latency. Frame capture currently targets VALORANT. Save work before applying optimizations and check the restoration status when a session ends.

Wi-Fi Check tests the gateway, external IPs, DNS and web access. Repair rechecks the diagnosis first. It may flush the DNS cache or renew the current Wi-Fi DHCP lease, briefly interrupting connectivity. It keeps configured DNS servers and static IP addresses intact. Public builds check GitHub Releases for updates. Reports stay local by default. Export a JSON file or opt in to sharing with the maintainer on connected builds. Automatic summaries require separate consent and only cover future eligible Extreme sessions. Turn this off or withdraw reports on the originating PC. Cloudflare processes connections. Application records exclude IPs and expire after 30 days. Keep personal details out of notes and public GitHub Issues.

## 构建 / Build

Use Windows PowerShell, the x64 .NET Framework 4.8 compiler, Node.js 22+ and pnpm. First build downloads the pinned WebView2 SDK and frontend dependencies. PresentMon and its license are in vendor.

- .\build.ps1 builds dist\Flux.exe with the embedded UI. The release channel is in assets/channel.txt. Set it to local for disconnected builds.
- .\tests\conn.ps1 checks diagnostic decisions and makes a live connectivity probe without applying network repairs.
- .\package.ps1 creates a portable ZIP and verifies each entry.
- .\prepare.ps1 -Repository OWNER/REPO configures the release channel and docs, rebuilds and verifies the installer. No uploads. Use this command in a release checkout only. Publish Flux-Setup.exe and SHA256SUMS.txt from delivery\site under a matching stable tag such as v9.0.0 before enabling the docs site. Enable Issues for feedback.

## License

Copyright 2026 jie781104-ai. Flux source is licensed under [Apache-2.0](LICENSE). See [THIRD_PARTY.md](THIRD_PARTY.md) for bundled components and their own licenses.
