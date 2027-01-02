import {Button,Switch} from 'glisse'
import {Wrench,Wifi,RefreshCw,ArrowUpRight,CheckCircle2,MinusCircle,AlertCircle,Network,Radio} from 'lucide-react'
const send=s=>window.chrome?.webview?.postMessage(s)
const reasons={
 offline:['没有连接 Wi-Fi','请打开无线网络并选择可用的 Wi-Fi，然后重新检测。','Wi-Fi disconnected','Turn on Wi-Fi and join a network, then retry.'],
 address:['未取得可用的 IPv4 地址','检查路由器的 DHCP 是否开启，再断开并重连 Wi-Fi。仅有 IPv6 时，本检测无法判断外网状态。','No usable IPv4 address','Check DHCP and reconnect. An IPv6-only connection cannot be assessed here.'],
 gateway:['缺少 IPv4 网关','检查自动获取 IP 与路由器 DHCP 设置，再重新连接。','Missing IPv4 gateway','Check automatic IP configuration and DHCP, then reconnect.'],
 other:['流量可能经过其他网卡','检测发现其他路由，可能是网线或 VPN。为避免误判，本次未通过其他网卡测试 Wi-Fi。','Another route is in use','Check Ethernet or VPN routing. External tests were skipped to avoid a misleading result.'],
 dns:['可能是 DNS 解析异常','公网 IP 可以连接，两个域名均未正常解析。检查 DNS 地址和 VPN 的 DNS 设置，可在网络工具中继续测速。','Possible DNS failure','An IP connection worked but both names failed. Review DNS and VPN settings, then run the DNS benchmark.'],
 portal:['可能需要网页登录','联网探测返回了跳转或非预期内容。请检查 Windows 网络登录提示。代理和网络过滤也可能造成这种结果。','Sign-in may be required','Check Windows for a network sign-in prompt. A proxy or web filter may also have intercepted the test.'],
 upstream:['网关可达，公网探测未通过','检查路由器的外网状态，再用另一台设备连接同一 Wi-Fi 对比。也可能是网络策略阻止了探测。','Gateway responds, public tests failed','Check the router WAN status and compare with a second device. Filtering may also block probes.'],
 unclear:['未能确认外网连通','网关与公网探测均未通过。先确认同一 Wi-Fi 的其他设备是否能联网。网关可能禁用 Ping。','Internet access unconfirmed','Check another device on this Wi-Fi. The router may block ping.'],
 partial:['部分域名未解析','网页可达，但部分域名解析异常。请检查 DNS、代理或域名过滤策略。','Some lookups failed','Web access worked. Review DNS, proxy or domain filtering.'],
 web:['公网 IP 可达，网页检测未通过','检查浏览器能否打开网页，再检查系统代理、VPN 或网络登录提示。','IP works, web probes failed','Try a browser and check proxy, VPN or network sign-in.'],
 secure:['HTTPS 检测未通过','普通网页探测正常。检查系统时间和代理，或稍后再试。单个站点失败不代表断网。','HTTPS test failed','Check clock and proxy, then retry. A single site failure does not prove an outage.'],
 probe:['网页可达，联网探测受限','HTTPS 可达，Windows 联网测试未通过。可能是探测站点或网络策略受限。','Web works, connectivity probe blocked','HTTPS succeeded. The Windows test endpoint may be blocked.'],
 ok:['外网连接正常','本次系统解析和网页检测均通过。如果只有游戏无法联网，请检查游戏服务或专用线路。','Internet reachable','Name resolution and web tests passed. Check game-specific connectivity if needed.'],
 changed:['检测期间网络已切换','连接稳定后请重新检测。','Connection changed','Retry when the connection is stable.'],
 timeout:['检测超时','部分请求长时间没有回复，暂时无法判定原因。请稍后重试。','Test timed out','Some requests took too long. Please retry.'],
 restricted:['检测站点拒绝访问','收到了网页服务器的错误响应。先确认目标网站的状态，无需重置网卡或 DNS。','Probe site refused access','A web server returned an error. Check the site before changing your adapter or DNS.'],
 unknown:['暂时无法检测','无法读取网络状态，请稍后重试。','Test unavailable','Please retry later.']
}
function explain(r,en){const t=reasons[r?.code]||reasons.unknown;return t.slice(en?2:0)}
export function AirCard({d,en,open}){
 const r=d.wirelessReport,busy=d.testingWifi
 const status=busy?(en?'Checking…':'正在检测…'):d.wifiSuspect&&(!r||r.code==='ok')?(en?'Check connection':'连接可能异常'):r?explain(r,en)[0]:d.wifi?(en?'Wi-Fi connected':'Wi-Fi 已连接'):d.ping?(en?'Network active':'网络已连接'):(en?'Check Wi-Fi':'检查无线连接')
 return <aside className="airCard"><div className="between"><h3><Wifi/>{en?'Wi-Fi Check':'无线检测'}</h3><span className="healthDot" data-warn={d.wifiSuspect||r&&r.code!=='ok'?'yes':'no'}>{busy?'…':r?.stamp||d.adapter||'Wi-Fi'}</span></div>
 <strong>{status}</strong>
 <div className="checkSteps">{['IP',en?'Gateway':'网关','DNS','HTTPS'].map((name,i)=><span key={name}>{name}</span>)}</div>
 <button className="diagnose" onClick={e=>{open('wireless',e);if(!r&&!busy&&!d.game&&!d.extreme)send('wireless')}}>{r?(en?'View results':'查看检测结果'):(en?'Run diagnosis':'开始检测')}<ArrowUpRight size={17}/></button></aside>
}
export function Diagnostics({d,en}){
 const r=d.wirelessReport,busy=d.testingWifi,T=(a,b)=>en?b:a
 const [title,hint]=explain(r,en),valid=r&&!['changed','unknown','timeout'].includes(r.code)
 const kind=r?.action||''
 const locked=d.readOnly||d.game||d.active||d.finishing||d.extreme
 const action=d.readOnly?T('只读预览无法执行修复。','Repairs are disabled in preview.'):locked?T('请先结束游戏和专注模式，以免中断连接。','Exit the game and Focus before repairing.'):
  kind==='lease'?T('复核后只尝试续租当前 Wi-Fi 的动态地址，再自动复测。连接可能短暂波动。','Rechecks, renews this Wi-Fi DHCP lease and tests again. Brief interruption possible.'):
  kind==='flush'?T('复核后刷新系统 DNS 缓存并复测，保留现有 DNS 地址。','Rechecks, clears the system DNS cache and retests. DNS addresses stay unchanged.'):
  T('在浏览器中打开网络登录页，登录后请重新检测。','Sign in using your browser, then run the test again.')
 const feedback={
  flushed:T('已刷新 DNS 缓存','DNS cache cleared'),renewed:T('已续租 Wi-Fi 地址','Wi-Fi lease renewed'),denied:T('系统未允许修复，可检查管理员权限','Action denied. Check permissions'),
  changed:T('网络已切换，已停止修复','Network changed. Repair stopped'),different:T('复测结果已改变，未修改设置','Diagnosis changed. No changes made'),
  busy:T('请先结束游戏和专注模式','Exit your game and Focus first'),manual:T('未找到可续租的动态地址，已保留原配置','No DHCP lease found. Configuration preserved'),
  rejoin:T('已请求使用原配置重连，请核对复测结果','Reconnection requested. Check the new results.'),
  already:T('连接已自行恢复，无需修复','Connection recovered on its own'),login:T('请完成网页登录并复测','Sign in and run the test again'),failed:T('修复未完成，请检查网络设置','Repair incomplete. Review network settings')
 }[d.repairResult]
 const yes=T('通过','Passed'),no=T('未通过','Failed'),skip=T('未检测','Skipped')
 const rows=valid?[
   ['Wi-Fi',r.link,r.adapter||T('未连接','Disconnected')],
   ['IPv4',r.link?!!r.ip:null,r.ip||T('未获取','Unavailable')],
   [T('网关','Gateway'),r.tested?r.gatewayReply:r.ip&&!r.gateway?false:null,(r.gateway||'')+(r.tested?(r.gatewayReply?' · '+T('有响应','Responded'):' · '+T('Ping 未响应','No ping reply')):'')],
   [T('公网 IP','Public IP'),r.tested?r.tcp>0:null,r.tcp+' / 2 · TCP 443'],
   [T('系统 DNS','System DNS'),r.tested?r.resolved===2:null,r.resolved+' / 2'+(r.dns?' · '+r.dns:'')],
   [T('网页登录','Web probe'),r.tested?r.web===1:null,r.web===2?T('跳转或内容异常','Unexpected response'):r.web===1?yes:no],
   ['HTTPS',r.tested?r.https:null,r.httpsCount+' / 2']
 ]:[]
 return <div className="wifiReport">
 <h3 role="status">{d.repairingWifi?T('正在复核、修复并复测…','Checking, repairing and retesting…'):busy?T('正在逐项检测…','Testing connection…'):r?title:T('检查 Wi-Fi 连通性','Check Wi-Fi connectivity')}</h3>
 <p>{busy?T('检查本机、网关、系统解析和网页连接。','Checking local, gateway, DNS and web connectivity.'):r?hint:T('适用于已连接 Wi-Fi 却无法上网的情况。','Check a Wi-Fi connection with no internet access.')}</p>
 {(d.game||d.extreme)&&<p>{T('对局和极限模式期间仅显示已有结果，完整检测与修复已暂停。','Full diagnostics and repair pause during gameplay and Extreme mode. Showing existing results only.')}</p>}
 {!busy&&r&&<small>{T('上次检测','Last test')} · {r.stamp}</small>}
 {!busy&&feedback&&<div className="repairStatus" role="status">{feedback}{['flushed','renewed'].includes(d.repairResult)?(r?.code==='ok'?T(' · 复测通过',' · Verified'):T(' · 仍有异常，请检查路由器或联系网络管理员',' · Still limited. Check the router or network administrator')):''}</div>}
 {!busy&&kind&&<div className="fixBox"><Button className="fixWifi" variant="filled" icon={<Wrench/>} onClick={()=>send('fixWifi')} disabled={locked}>{kind==='login'?T('打开登录页','Open sign-in'):T('一键修复','Repair now')}</Button><span>{action}</span></div>}
 {!busy&&d.wifiComparison&&<p>{T('修复前后','Before → after')} · {d.wifiComparison}</p>}
 {!busy&&d.canRejoin&&<div className="fixBox"><Button disabled={locked} onClick={()=>send('rejoin')}>{T('用原配置重连','Rejoin Wi-Fi')}</Button><span>{T('可能短暂断网，仅请求重新连接当前已保存的 Wi-Fi。','May briefly disconnect. Uses this saved profile only.')}</span></div>}
 {!busy&&r?.neighborChecked&&<p>{r.neighbor?T('路由器在本地链路可达。网关 Ping 超时本身不能证明断网。','Router responded on the local link. Missing ping alone is inconclusive.'):T('未确认路由器的本地地址响应。其他设备正常时，优先检查本机连接和 DHCP。','Local router address not confirmed. Check this adapter and DHCP.')}</p>}
 {!busy&&r?.device&&<div className="line"><div><b>{r.device}</b><p>{r.driver} {r.suggest&&T(' · ASUS 可用新版 6001.16.174.103',' · ASUS update 6001.16.174.103 available')}</p>
 {r.band&&<p>{T('首选频段','Preferred band')} · {r.band}</p>}
 {r.roaming&&<p>{T('漫游灵敏度','Roaming')} · {r.roaming}</p>}
 <p>{T('插电无线策略','AC wireless policy')} · {r.acSaving===0?T('最高性能','Maximum performance'):r.acSaving>0?T('节能','Power saving'):T('未确认','Unknown')}　U-APSD · {r.apsd||T('驱动未提供读数','Unavailable')}</p>
 <p>{T('后台扫描','Background scan')} · {r.scan==='1'?T('开启','On'):r.scan==='0'?T('暂停','Paused'):'—'}　{T('媒体流','Media mode')} · {r.stream==='1'?T('开启','On'):r.stream==='0'?T('关闭','Off'):'—'}</p>
 {r.disconnects>=0&&<p>{T('近 24 小时断开事件','Disconnections in 24h')} {r.disconnects} · {T('含请求切换','Connection switches')} {r.switches}</p>}</div>
 <Button disabled={locked} onClick={()=>send('driverPage')}>{r.suggest?'ASUS':T('可选更新','Optional updates')}</Button></div>}
 {!busy&&rows.map(([label,ok,info])=>{const Icon=ok==null?MinusCircle:ok?CheckCircle2:AlertCircle
 return <div className="wifiRow" key={label} data-pass={String(ok)}><Icon size={17}/><b>{label}</b><span>{ok==null?(label===T('网关','Gateway')&&r.gateway?r.gateway:skip):info||no}</span></div>})}
 <div className="actions"><Button variant={kind?'glass':'filled'} icon={<RefreshCw/>} disabled={busy||d.game||d.extreme} loading={busy} onClick={()=>send('wireless')}>{r?T('重新检测','Run again'):T('开始检测','Run test')}</Button>
 <Button icon={<Network/>} onClick={()=>send('internet')}>{T('网络设置','Network settings')}</Button></div>
 <div className="line"><div><b>{T('异常时自动检测','Automatic diagnosis')}</b><p>{T('Windows 提示无网络或两个公网节点连续无响应时，最多每 3 分钟检测一次。暂停探测后不自动运行。','Runs at most once every 3 minutes after repeated failures. Pausing probes disables automatic checks.')}</p></div>
 <Switch checked={!!d.wifiAuto} aria-label={T('异常时自动检测','Automatic diagnosis')} onCheckedChange={v=>{localStorage.setItem('flux.wifiAuto',v?'1':'0');send('wifiAuto:'+Number(v))}}/></div>
 {d.wifiAuto&&<div className="line"><div><b>{T('空闲时自动修复','Recover while idle')}</b><p>{T('连续两次确认 DNS 故障或缺少地址、网关后，刷新缓存或续租。每 20 分钟最多一次，游戏中停用。','Recheck before flushing DNS or renewing missing DHCP settings. Once per 20 minutes, outside games.')}</p></div>
 <Switch checked={!!d.autoRecover} aria-label={T('空闲时自动修复','Recover while idle')} onCheckedChange={v=>{localStorage.setItem('flux.recovery',v?'1':'0');send('recover:'+Number(v))}}/></div>}
 <p>{T('仅检测 IPv4 连通性与系统解析，不更改 DNS。会访问微软联网探测页、微软网站、example.com，并测试 1.1.1.1 和 8.8.8.8 的 443 端口。','Checks IPv4 and system DNS without changing settings. Uses Microsoft connectivity and web endpoints, example.com, and TCP 443 on 1.1.1.1 and 8.8.8.8.')}</p>
 </div>
}
