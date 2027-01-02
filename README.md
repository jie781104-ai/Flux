# Flux 15.0.0 · Windows x64

把帧率、电脑负载和网络延迟放在同一条时间线上。对局卡顿时，可以逐秒对照电脑和网络发生了什么。

[下载 Windows 版 / Download](https://github.com/jie781104-ai/Flux/releases/latest/download/Flux-Setup.exe) · [官网 / Website](https://jie781104-ai.github.io/Flux/) · [反馈 / Issues](https://github.com/jie781104-ai/Flux/issues/new/choose) · [SHA-256](https://github.com/jie781104-ai/Flux/releases/latest/download/SHA256SUMS.txt)

![Flux in light mode](docs/media/zh-sun.jpg)

## 15.0 · 更新与使用 / Updating Flux

已安装 11.1 的玩家请先结束游戏，正常打开桌面 Flux，点「立即更新」。客户端验证安装包后自动重启，保留原设置。如未提示，在设置中点「检查更新」。若网络阻止更新，请从官网下载安装包，退出托盘中的旧版再安装。

Open the installed app outside a game and click **Update now**. Flux verifies the package, keeps your preferences and restarts. If the prompt is missing, use Settings → Check for updates. You can also quit Flux from the tray and run the installer from the website.

- 自适应 Wi-Fi 保护在重复收包停顿或本地抖动时按条件请求媒体流模式。收包间隔不代表丢包。
- 持续争用时，符合条件的后台进程临时降低优先级。退游释放临时设置，帧数波动不会关闭极限模式。
- 修复已结束的团队竞技 Round 0 漏录。单次线程或 GPU 短测需要管理员权限，默认关闭。设备不支持时可能没有有效读数。
- Adaptive Wi-Fi protection, targeted background CPU and memory relief, and completed Team Deathmatch Round 0 recovery. Performance depends on the system and network.

## Flux 11 · 对局记录、后台争用和网络保护

**先用起来**　打开闪电，在「游戏启动时自动开启」中选择反馈偏好。需要录帧时请允许本次 Windows 授权。关闭主窗口会保留托盘监测。需要开机驻留，可在安装版设置中开启「登录 Windows 时启动」。想完全退出，在托盘或设置中选择退出。

**看记录**　在专注页确认「录制中」及帧数，授权失败可重新授权。前台地图内长时间收不到呈现事件会尝试重新启动采集器。游戏运行时每 20 秒写入一次本机摘要，异常中断后从「回放 → 对局报告」读取最近一份。崩溃前的最后一段可能缺失。摘要保存在 %LocalAppData%\FluxDesktop\Reports\Checkpoints。不同实战场景分开列出平均 FPS、最慢 1% 帧的耗时均值所对应的 FPS、超过 16.67 ms 的帧数。未自动判定排位、团战或技能施放。

**减少后台争用**　交流供电且游戏在前台时，按游戏线程负载、低帧、内存压力和回合统计，核对已知启动器、显卡控制程序的隐藏辅助进程。连续样本确认同一进程在争用时才临时让出 CPU，切出或退游后恢复。同步客户端暂停需单独选择，不改变开机项。没有基于掉帧的自动回滚。

**瞬移和上传保护**　打开「网络」查看上传保护状态。旧版如果保留了对照模式，可以点「一键启用」恢复探测和上传保护。前台对局期间，在原采样之间增加短间隔网关和双公网对照。只有持续上传伴随双公网异常且网关稳定时，才将风险信号交给下载器流量检查。短探测不纳入游戏丢包率。无线扫描实验默认关闭。路由器干扰、运营商线路和服务器纠正仍可能造成瞬移。

**11.1 · VPN 改地区**　点右上角 VPN，首次使用需允许安装 [Windscribe 官方客户端](https://windscribe.com/download) 并在该客户端登录一次[免费账号](https://windscribe.com/features/use-for-free)。之后直接在 Flux 中点选地区、开启、切换或断开。官方客户端提供后台隧道，Flux 不接收密码。可用地区、推荐及用量来自本机官方接口，可能延迟更新。连接、切换及刷新本次连接时通过 Cloudflare 核对出口，展示 HTTPS 请求耗时，不代表游戏延迟。仅出口符合所选地区才显示验证成功。VPN 会影响系统流量，不会更改账号地区。关闭 Flux 不会自动断开 VPN，游戏前请先断开。游戏或专注期间禁用操作。

## 10.2.0 · 赛后核对

**对局中保持开启**　掉帧、网络波动、测帧中断都不会再让 Flux 提前结束极限模式。点「闪电 → 优化明细」查看当前状态和赛后记录。手动结束、退游和退出应用仍会恢复临时设置。自动上传保护仍按负载放宽临时限速。发现温度异常请停止游戏并检查散热。

**实战和训练分开**　Flux 在本机读取当前 VALORANT 进程对应的 ShooterGame.log，提取地图就绪标记和可用的入站计数。排除大厅、选人、加载、跨场景帧批次和检测到回合结束后的短暂过渡。缺少有效地图标记时暂停按帧调优。按游戏线程、已识别后台、硬缺页和慢帧重合情况排查掉帧。游戏日志原文、地图名称、入站计数和赛后归因不上传。

**校准**　同一设备、驱动、可读画面设置和供电条件下，训练场按相同路线分别完成 3 次基准和 3 次极限模式的 45 秒前台采样。只显示这些轮次的平均 FPS 和 1% Low 中位数差值。无法自动验证操作路线，差值不能外推排位。

**滚轮复测**　进入设置，指向测试区，朝同一方向逐格滚动，每格停顿至少 420 毫秒。反向信号可以用另一只鼠标复核。只在该区域监听滚动，不安装全局钩子，不改键。建议用数字键直切武器交叉验证。

## 10.1 更新、无线修复和低帧复查

**从 10.0 或更早版本升级**　请退出游戏和托盘中的 Flux，点击顶部链接安装一次。10.1 起，已安装的普通权限桌面版启动时会核对签名清单。出现「立即更新」后点击一次即可下载、核验并重启。游戏和专注期间暂缓。旧版、便携包和未配置官方渠道的构建无法原地接入。

**无线检测**　查看网卡型号、版本、本地链路与最近 24 小时的无线事件。支持 ASUS FA608UH 指定 RTL8852CE 子型号与内置官方版本对照，其他型号提供 Windows 可选更新入口。不会自行安装驱动。若同一 Wi-Fi 上其他设备正常，检查地址、网关、双公网连接和系统 DNS。允许后，非游戏时段两次确认 DNS 失效或缺少地址、网关才尝试清缓存或续租，20 分钟最多一次。原配置重连单独手动触发，取决于 Windows 无线权限。保留现有 DNS。

**持续低帧**　连续低于 200 FPS 的片段在本地报告列出。结合慢帧密度、温度和 GPU 余量复查后台负载。只有开启同步暂停选项、确实测到处理器占用且没有可见窗口，才会在该路径尝试暂停对应的同步客户端。无法据此判定团战或承诺 FPS 增益。

## 安装和使用

1. 从发布页下载 Flux-Setup.exe，双击安装。升级前请先结束游戏，从托盘退出 Flux。安装仅对当前用户生效，桌面会出现 Flux 图标。需要 64 位 Windows、.NET Framework 4.8 和 WebView2。本体验版未签名，请核对发布来源与 SHA-256。
2. 拖动底部导航切页。点右上角的圆点切换七种底色，F11 切换全屏。移动鼠标同时读取两张图，单击定格，方向键逐秒查看，Esc 返回。缺失的数据留空。动画有约一秒缓冲。
3. Wi-Fi 已连接却无法访问网页时，选择「概览 → 无线检测」。检测到适用的问题后点「一键修复」。Flux 会先复查，按情况刷新 DNS 缓存或尝试为当前无线网卡续租动态地址，再自动复测。续租可能短暂影响连接。不会改写 DNS 服务器或静态地址。校园网登录需自行在浏览器完成。路由器和运营商故障需要网络管理方处理。
4. 右下角闪电打开专注面板。「一键开启极限模式」立即生效，「游戏启动时自动开启」控制以后的对局。使用前保存工作，查看优化预览。结束后检查恢复结果。帧率采集主要针对《无畏契约》，部分功能需要管理员权限。
5. 在「回放 → 实战低帧」点击异常片段查看前后各 10 秒。旧回放没有逐帧分布时，0.1% Low 留空。可在设置或回放的「反馈体验与数据授权」选择场景，导出报告，或在已连接的版本中自愿提交。已接入发布渠道的版本可检查新版并打开发布页。Windows「已安装的应用」可卸载当前版本，个人数据和旧版备份保留。

最小化会将 Flux 收到托盘，继续采样。双击托盘图标或重新打开桌面快捷方式即可还原。需要直接以托盘模式运行时，可用 Flux.exe --tray。管理本机更新时，Flux-Setup.exe --stage-current-user 可将更高版本并排安装到独立目录。当前会话继续使用旧版，下次完全退出并打开 Flux 后切换。

## 自适应调优与优化明细

点击闪电 → 优化明细，可查看当前或最近一次会话的执行记录。在 Flux 前台自动展示，游戏期间不抢焦点。退出后可从本机游戏报告查看。已生效、未应用、尝试调整和实际修改分别记录。临时策略在会话结束时清理。

- 初始阶段阻止休眠，保留已有电源方案、CPU 上限、游戏优先级、系统计时器、PCIe、录像和无线策略。两个连续约 8 秒的前台窗口负载相近时，优先按游戏最忙线程的 CPU 时间（不可用时参考全机最忙逻辑处理器）、游戏 3D 占用、可用内存、温度限频和帧时间选择措施。传感器不足或电池供电时不主动调整 CPU。
- 检测到持续 CPU 竞争风险时核对插电性能偏好。反复慢帧或 CPU 竞争时，可选降低持续忙碌的隐藏启动器助手优先级。确认 GPU 或内存压力时，只处理符合条件的后台负载。不会强改游戏画质、BIOS 或网卡驱动。
- 只在赛后复查已确认生效的实战调整。处理器和后台按同一地图、相近负载调整前一个窗口与后两个窗口比较。连续两窗 1% Low 下降超过 20% 且每秒严重慢帧增加至少 0.3 次才标为可能相关。负载不同、调整重叠或缺少对照时不作归因。
- 启用上传保护时，仅在已识别的后台上传与双公网异常同时出现、网关无明显同步波动时自动处理。按实测上传量设初始限速，自动排除浏览器。赛后比较同一路径调整前后约 10 秒的双公网较低延迟中位数。开启网络对照时不主动探测。游戏入站统计没有逐包时间或上行数据，无法确定某次瞬移的原因。

## 10.1.1 · 反复掉帧与后台开销

- 窗口失焦后降低界面刷新频率，停用后台数值过渡。隐藏到托盘时请求暂停 WebView2，恢复时继续。前台测帧独立运行。
- 极限模式下，用 Windows 提供的处理器时间对比游戏最忙线程、进程硬缺页和已识别的后台应用类别。在优化明细或本机报告中分别查看低于 100、100 至不足 200、至少 200 FPS 的有效前台样本。每组至少需要 8 个配对样本。100% 代表一个逻辑处理器。最忙线程可能在变化，不能凭此确认引擎主线程。硬缺页包含文件读取，不能据此判定内存带宽不足。
- 即使帧率偶尔回到 200 以上，连续两个 8 秒区间反复出现慢帧也能触发后台复查。只有满足原有权限和负载条件才执行临时调整。200 FPS 是复查分界，不是帧率目标。系统计数不可用时跳过相关统计。新增线程、缺页和后台分类统计仅供本机诊断，不进入反馈。
- 本版已用历史回放和受控进程测试。尚未通过相同游戏场景的前后对照验证帧率提升。

**English.** In Extreme mode, compare the busiest game thread, hard faults and selected background groups by FPS range in your local report. These metrics stay on your PC. Repeated dips now trigger a load check even when FPS occasionally recovers. An unfocused dashboard uses fewer redraws. Replays test detection logic, not FPS gains.

## 移动瞬移或开启后 Ping 升高

11.0 新安装默认关闭网络对照并启用上传保护。升级保留已有选择。网络对照只在本机记录出口变化、网卡错误和丢弃增量，退游后尝试读取系统无线断开事件的时间和次数。事件覆盖所有无线网卡，不能据此判断游戏丢包。回放可跳转至最低连续 5 秒，排除缺秒与不完整区间，仍可能含过场。无线事件和上述 5 秒定位信息均不加入反馈请求。

1. 用同一区服和相近时段的自定义游戏对照。记录游戏里的 RTT 抖动、收发丢包和帧时间，留意发生瞬移的时间。普通 Ping 看起来正常也可能存在短时抖动。
2. 在「闪电 → 网络对照模式」打开对照，再启动极限模式。保留帧率优化，暂停 Flux 主动探测、应用流量监测、无线策略调整和应用上传限速。对照结束后可手动关掉。关掉后仅在上传与网络异常重合且存在持续抢上传的已知下载器时自动限速，手动限速另计。
3. 若出现问题，退游后选「回放 → 反馈体验与数据授权 → 移动瞬移 / 开启后 Ping 升高」。可以只发文字。在游戏区服、场景和硬件不同的对局之间，无法用公网 Ping 差值证明游戏提速或变慢。

## 数据与联网

网络页可暂停探测。延迟为网关及公网探测值，不能替代游戏服务器延迟。无线检测会测试 1.1.1.1、8.8.8.8 的 443 端口，以及微软联网探测页、微软网站和 example.com。自动检测默认关闭，修复需用户点击。公开版本会向 GitHub 查询最新 Release。请勿在公开反馈中提供个人地址、Wi-Fi 名称、账户或未经检查的报告。

## 反馈和隐私

首次手动开启极限模式或设置游戏自动启动时，会显示默认打开的「赛后自动反馈」开关。确认后才会生效，关掉再继续仍能使用全部优化。取消不会授权。关闭或撤回后，重启、升级和自动启动都保持关闭，只有用户主动重新授权才会开启。旧版已开自动启动但未选择反馈时，首次后台对局仅在本地记录。设置在当前 Windows 账户下保存。

已授权且满足条件的对局在退出游戏后分享。明显卡顿时额外留出 30 秒，可选择场景后点击时机立即发送带标记的摘要，或点「本局不发」。超时仅发未标记摘要，退出应用或切换回放可能取消待发送记录。上报包含应用版本、CPU、GPU、内存、显示和驱动信息、帧率、卡顿片段和网络探测摘要。

导出 JSON 只在本机生成文件，由你决定是否分享。未接入接收服务的版本不会显示在线发送开关。已连接版本的手动发送需要单次同意，可选附上当前电脑硬件和回放摘要。开启自动分享后，今后极限模式退游时会发送符合条件的汇总，不包含评论或历史回放。关闭后停止新上报。报告不包括游戏账号、路径、原始日志、网络名称和进程列表。请勿在留言中填写私人信息。Cloudflare 为建立连接会处理来源 IP，应用数据库不保存 IP。维护者可在私有看板中查看最近 30 天的报告，超期隐藏并每日清理。可在原 Windows 账户的反馈面板撤回这台电脑发出的报告，请保留本机撤回凭据。公开 GitHub Issues 与私有报告分开，请勿在 Issues 贴个人数据。

## English

Open the lightning menu → Optimization details to review this session. Flux compares two similar foreground windows before trying workload-specific changes. Extreme Mode stays on through frame drops and network changes. Review confirmed changes after play. Temporary settings are restored on manual stop or game exit. The map phase and inbound counters are derived locally from the game log. Compare three baseline and three Extreme trials in the Practice Range. Settings includes a local wheel test with no global hooks. The controller never edits game graphics or firmware. No guaranteed FPS gain, server ping change or automatic fight classification.

Compare frame times, CPU load and public ping on a shared timeline. Download Flux-Setup.exe for Windows x64 with WebView2 and .NET Framework 4.8. Exit the game and quit Flux from the tray before upgrading. This preview is unsigned. Verify the source and checksum. The installer adds a desktop shortcut for the current user.

Use F11 for fullscreen. Hover over either chart, click to freeze, use arrow keys to move and Esc to resume. Missing data stays blank. Public ping is separate from game latency. Frame capture currently targets VALORANT. Save work before applying optimizations and check the restoration status when a session ends.

Flux 11 closes to the tray. Login startup is optional. Enable Auto-Start in Focus and allow the capture helper for per-map summaries and local checkpoints. Only confirmed background competition can trigger temporary helper priority changes. Short probes measure two public targets and the gateway, not the game server. Flux 11.1 controls Windscribe through its official CLI. Install and sign in once, then use the VPN button to connect, switch or disconnect before gaming. Cloudflare verifies the exit after connection and on refresh. Closing Flux leaves the VPN active.

Fresh installs default to upload protection with Network comparison off. Existing preferences are kept. The local session report checks wireless disconnect timestamps after play. The replay highlights the slowest contiguous five-second window. Neither extra field is submitted. If movement snaps back or game ping rises, compare the same server with Network comparison enabled under the lightning button. This keeps frame optimizations while pausing probes, app traffic measurement, wireless adjustments and upload limits during Extreme. Compare in-game RTT jitter, incoming and outgoing loss and frame time.

Wi-Fi Check tests the gateway, external IPs, DNS and web access. Repair rechecks the diagnosis first. It may flush the DNS cache or renew the current Wi-Fi DHCP lease, briefly interrupting connectivity. It keeps configured DNS servers and static IP addresses intact. Public builds check GitHub Releases for updates. On first use of Extreme or its game-launch switch, automatic reporting is preselected. Nothing is sent until you confirm. Switch it off before continuing to keep reports local. Disabling or withdrawing persists across future launches for that Windows account. Older unattended starts without a decision stay local. Eligible sessions with a severe stutter allow 30 seconds to skip or send an event tag before an untagged summary is sent. Reports include version, hardware, driver, display, FPS, frame events and network probe statistics. Export a JSON file or opt in to sharing with the maintainer on connected builds. Automatic summaries require confirmation and only cover future eligible Extreme sessions. Turn this off or withdraw reports on the originating PC. Cloudflare processes connections. Application records exclude IPs and expire after 30 days. Keep personal details out of notes and public GitHub Issues.

## 构建 / Build

Run tests/recovery.ps1 for frame transport, checkpoint, link and helper checks. The optional -Providers flag requires the exact official installers listed in src/Region.cs under tools/VpnQA. These binaries are excluded from releases.

Use Windows PowerShell, the x64 .NET Framework 4.8 compiler, Node.js 22+ and pnpm. First build downloads the pinned WebView2 SDK and frontend dependencies. PresentMon and its license are in vendor.

- .\build.ps1 builds dist\Flux.exe with the embedded UI. The release channel is in assets/channel.txt. Set it to local for disconnected builds.
- .\tests\conn.ps1 checks diagnostic decisions and makes a live connectivity probe without applying network repairs.
- .\package.ps1 creates a portable ZIP and verifies each entry.
- .\prepare.ps1 -Repository OWNER/REPO configures the release channel and docs, rebuilds and verifies the installer. No uploads. Use this command in a release checkout only. Publish Flux-Setup.exe and SHA256SUMS.txt from delivery\site under a matching stable tag such as v10.2.0 before enabling the docs site. Enable Issues for feedback.

## Release operators

Use distribution/sign-feed.ps1 -LocalOnly and tests/updates.ps1 -LocalOnly to verify candidates without changing the public feed. Run distribution/sign-feed.ps1 after prepare.ps1 on the original publisher account. The non-exportable Windows signing key stays in the local user key store. Never publish key material. Publish the matching release assets before advancing main with docs/stable.json. Re-sign with -Rollout 10 for a 10 percent cohort or -Paused to suspend distribution, then publish the feed change. Refresh within 180 days. Losing the signing key requires a manually installed replacement trust anchor. Forks must change the repository constant, key and feed. The detached manifest signature is separate from Authenticode. Run tests/updates.ps1 against the signed package.

## License

Copyright 2026 jie781104-ai. Flux source is licensed under [Apache-2.0](LICENSE). See [THIRD_PARTY.md](THIRD_PARTY.md) for bundled components and their own licenses.
