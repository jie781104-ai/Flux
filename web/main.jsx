import {WheelTest} from './wheel'
import {Fight,FeedbackBox,FirstShare,MatchTag} from './field'
import {useDeferredValue,useRef,useState,useEffect,useLayoutEffect,useMemo} from 'react'
import {createRoot} from 'react-dom/client'
import {useInsertionEffect,memo} from 'react'
import {Glass,Button,SegmentedControl,ScrollArea,Switch,Select,Modal,Dialog,Checkbox,Spinner} from 'glisse'
import {FastPanel,QuickMenu} from './quickSurfaces'
import {Zap,ArrowUpRight,House,Activity,Radio,ScanLine,ChartNoAxesCombined,SlidersHorizontal,Settings2,Sun,Moon,Gamepad2,Square,Cpu,Gpu,MemoryStick,Monitor,Wifi,ChevronRight,ShieldCheck,Maximize2,CircleCheck,TriangleAlert,X,History,RefreshCw,AudioLines,Network,ChartSpline,FileText,Layers3,Power,Timer,ChevronLeft} from 'lucide-react'
import {Graphs,Playback} from './scope'; import {Loss,fmt} from './charts'
import {nextWindow} from './timeline.mjs'
import {Dock} from './dock'
import {AirCard,Diagnostics} from './wireless'
import {Optics,Palette,palettes} from './optics'
import {ColorWell} from './colorWell'
import {getLang,localizeData} from './i18n.mjs'
const bridge=window.chrome?.webview
const send=value=>bridge?.postMessage(value)
const reduce=()=>matchMedia('(prefers-reduced-motion: reduce)').matches
const mode=matchMedia('(prefers-color-scheme: dark)')
function getTheme(){return localStorage.getItem('flux.mode')||'system'}
function toTheme(pref){return pref==='system'?(mode.matches?'dark':'light'):pref}
const navIcons=[House,Radio,ScanLine,ChartNoAxesCombined]
const navZh=['概览','网络','体检','回放']
const navEn=['Overview','Network','Checkup','Replay']
const nameMapZh={region:'切换地区 · VPN',wheel:'滚轮复测',wireless:'无线检测',focus:'游戏专注',device:'本机状态',settings:'设置',probe:'网络工具',ranking:'应用流量',about:'关于 Flux',trial:'校准与对比',background:'后台应用',plan:'优化预览',system:'系统与显示',capture:'帧率采样'}
const nameMapEn={region:'VPN · Region',wheel:'Scroll Wheel Test',wireless:'Wi-Fi Check',focus:'Game Focus',device:'Hardware Status',settings:'Settings',probe:'Network Tools',ranking:'App Traffic',about:'About Flux',trial:'Calibration & A/B',background:'Background Apps',plan:'Optimization Plan',system:'System & Display',capture:'FPS Capture'}
const choiceItems=names=>names.map((label,i)=>({value:String(i),label}))
function Segment({labels,index,onChange,name}){
 return <SegmentedControl items={choiceItems(labels)} value={String(index)} onValueChange={s=>onChange(Number(s))} aria-label={name}/>
}
function Brand({preview,en}){
 return <div className="brand">
  <svg className="fluxF" viewBox="0 0 40 40" fill="currentColor"><path d="M3 31 15.5 9C17 6.3 19.6 5 23 5h15l-3.6 6.3c-1.1 1.9-3.2 3.1-5.7 3.1h-8.3l-9.2 16.1a7 7 0 0 1-6.1 3.6H1.3Z"/><path opacity=".72" d="M14.5 34.1 22 21c1.2-2 3.2-3.1 5.8-3.1h4L24.6 30a8.4 8.4 0 0 1-7.2 4.1Z"/></svg>
  <span className="brandWord">Flux</span>
  {preview&&<small>{en?'Preview':'只读预览'}</small>}
 </div>
}
function LightSwitch({theme,change,en}){
 const night=theme==='dark',start=useRef(null),knob=useRef(null)
 const set=v=>change(v?'dark':'light')
 function finish(e,cancel=false){
  if(start.current===null)return
  const delta=e.clientX-start.current
  start.current=null
  knob.current.style.removeProperty('transform')
  knob.current.classList.remove('drag')
  if(!cancel)set(Math.abs(delta)<7?!night:delta>0)
 }
 return <button className="theme" aria-label={en?'Dark mode':'深色模式'} role="switch" aria-checked={night}
  title={night?(en?'Switch to Light':'切换至浅色'):(en?'Switch to Dark':'切换至深色')} onClick={e=>{if(!e.detail)set(!night)}}
  onPointerDown={e=>{if(e.button!==0)return;start.current=e.clientX;e.currentTarget.setPointerCapture(e.pointerId)}}
  onPointerMove={e=>{if(start.current==null)return;let dx=e.clientX-start.current
    if(Math.abs(dx)>2){knob.current.classList.add('drag');knob.current.style.transform='translateX('+Math.max(-4,Math.min(62,(night?58:0)+dx))+'px) scale(1.2,1.07)'}}}
  onPointerCancel={e=>finish(e,true)} onPointerUp={e=>finish(e)}>
  <Glass className="rail" style={{borderRadius:99}}><span>Dark</span><span>Light</span></Glass>
  <div className="lens" ref={knob}><Glass variant="clear" className="orb" style={{borderRadius:'50%'}}>
    {night?<Moon fill="currentColor"/>:<Sun/>}
  </Glass></div>
 </button>
}
function Line({title,detail,children,icon:Icon}){
 return <div className="line">{Icon&&<Icon/>}<div><b>{title}</b>{detail&&<p>{detail}</p>}</div>{children}</div>
}
function Toggle({d,id,title,detail}){
 const item=d.options[id]
 return <Line title={title} detail={detail}><Switch checked={item.value} aria-label={title} disabled={item.disabled} onCheckedChange={value=>send('option:'+item.index+':'+Number(value))}/></Line>
}
function Cmd({d,id,children,disabled=false,primary,loading,...props}){
 return <Button disabled={disabled||d.finishing||d.disabled.includes(id)} variant={primary?'filled':'glass'} loading={loading} onClick={()=>send(id)} {...props}>{children??d.labels[id]}</Button>
}
function Period({d,en}){
 return <div className="actions">{d.canReplay&&<Cmd d={d} id="replay" icon={<History/>}>{d.reviewing?(en?'Live':'返回实时'):(en?'Replay':'回看采样')}</Cmd>}
 {!d.reviewing&&<Segment labels={en?['60s','5m']:['60 秒','5 分钟']} name={en?'Time Window':'监测时段'} index={d.period===60?0:1} onChange={i=>send('period:'+(i?300:60))}/>}</div>
}
function Record({d,primary=false,en}){
 return <Cmd d={d} primary={primary} id="record" size="lg" icon={d.recording?<Square/>:<Activity/>}>{d.recording||d.recordPending||d.extreme?d.labels.record:(en?'FPS Sample':'帧率采样')}</Cmd>
}
function Device({d,open,en}){
 const s=d.stats
 const stats=[
  [Cpu,en?'CPU':'处理器',fmt(s.Cpu),'%'],
  [Gpu,en?'GPU':'显卡',fmt(s.Gpu),'%'],
  [MemoryStick,en?'Free RAM':'可用内存',fmt(s.Free,1),'GB'],
  [Timer,en?'Timer':'系统时钟',d.timer||'—','ms']
 ]
 return <div className="quickStats">{stats.map(([Icon,title,n,unit],i)=>
 <button key={title} onClick={e=>open('device',e)}><Icon size={20}/><span>{title}</span><b>{n}<em>{unit}</em></b><ChevronRight size={13}/></button>)}</div>
}
function Gauge({d,en,open}){
 const m=d.stats.Mem,ok=Number.isFinite(m)&&m>=0&&m<=100
 return <button className="gauge" title={en?'Device details':'设备详情'} onClick={e=>open('device',e)}>
  <svg viewBox="0 0 146 146" aria-hidden="true">
   <circle cx="73" cy="73" r="68" pathLength="120" strokeDasharray="0.5 1.5" strokeWidth="4" opacity=".48"/>
   <circle cx="73" cy="73" r="57" strokeWidth="9" opacity=".21"/>
   <circle cx="73" cy="73" r="57" strokeWidth="9" strokeLinecap="round" pathLength="100" transform="rotate(-90 73 73)" style={{strokeDasharray:(ok?m:0)+' 100',opacity:ok?1:0}}/>
  </svg><strong>{ok?Math.round(m)+'%':'—'}</strong><span>{en?'RAM used':'内存占用'}</span>
 </button>
}
function Droplet({icon:Icon,label,act}){
 return <button className="heroDrop" aria-label={label} title={label} onClick={act}><Icon/></button>
}
function rawSessionState(d){
 if(d.finishing)return '正在恢复'
 if(d.pending)return '待恢复设置'
 if(d.extreme&&d.active){
   if(d.guardFailed)return '基础模式运行中'
   if(!d.guardGranted)return '等待授权'
   if(d.incomplete)return '部分生效'
   return '已开启'
 }
 return d.active?(d.netOnly?'仅网络优化':'轻量专注中'):'未开启'
}
const stateEnMap={
 '正在恢复':'Restoring',
 '待恢复设置':'Pending Restore',
 '基础模式运行中':'Standard Mode',
 '等待授权':'Awaiting UAC',
 '部分生效':'Partial Active',
 '已开启':'Active',
 '仅网络优化':'Network Only',
 '轻量专注中':'Light Focus',
 '未开启':'Off'
}
function sessionState(d,en=false){
 const raw=rawSessionState(d)
 return en?(stateEnMap[raw]||raw):raw
}
// The two live pages share the same chart surfaces. Switching tabs should not
// reallocate canvases, remount the time controls or restart the network graph.
function Dashboard(props){
 const {d,net,open,go,theme,lang}=props
 const [details,setDetails]=useState(false)
 useEffect(()=>{
   if(!net){setDetails(false);return}
   const timer=setTimeout(()=>setDetails(true),180)
   return ()=>clearTimeout(timer)
 },[net])
 return <>
   {net?<NetworkHead {...props}/>:<HomeHead {...props}/>}
   <Graphs theme={theme} d={d} net={net} open={open} go={go} lang={lang}><Period d={d} en={lang==='en'}/></Graphs>
   {net&&details&&<NetworkDetails {...props}/>}
 </>
}
function HomeHead({d,open,ask,lang}){
 const en=lang==='en'
 const active=d.active&&!d.netOnly,raw=rawSessionState(d),st=sessionState(d,en)
 return <>
 <div className="dashboard"><section className="hero">
   <div className="eyebrow"><Gamepad2 size={18}/>{en?'VALORANT':'无畏契约'}<span/> {d.game?(en?'Running':'游戏运行中'):(en?'Standby':'等待启动')}{d.quietMatch&&(en?' · Network comparison':' · 网络对照中')}</div>
   <h1>{d.finishing?(en?'Restoring…':'恢复设置中'):d.pending?(en?'Pending Restore':'待恢复设置'):d.extreme&&d.active?(raw==='已开启'?(en?'Extreme Active':'极限模式已开启'):st):active?(en?'Focus Active':'专注进行中'):(en?'Game Focus':'游戏专注')}</h1>
   <Gauge d={d} en={en} open={open}/>
   <div className="actions">
    {active||d.pending?<Cmd d={d} id="restore" primary icon={<RefreshCw/>} size="lg">{d.pending?(en?'Restore Settings':'恢复设置'):(en?'End & Restore':'结束并恢复')}</Cmd>
     :<Button className="launch" variant="filled" size="lg" disabled={d.testing||d.finishing} icon={<Zap fill="currentColor"/>} onClick={()=>ask('extreme')}>{en?'Start Extreme Mode':'开启极限模式'}</Button>}
    <Record d={d} en={en}/>
    <Button size="lg" icon={<SlidersHorizontal/>} aria-label={en?'Focus Settings':'专注设置'} title={en?'Focus Settings':'专注设置'} onClick={e=>open('focus',e)}/>
   </div>
 </section>
 <AirCard d={d} en={en} open={open}/></div>
 {active&&<div className="session"><b>{d.ready}</b><p>{d.activity} {d.load}</p></div>}
 <Device d={d} open={open} en={en}/>
 </>
}
function RegionPanel({d,en}){
 const v=d.vpn||{}, locked=d.game||d.active||d.readOnly
 const codes=['US','CA','GB','HK','FR','DE','NL','CH','NO','RO']
 const names=en?['United States','Canada','United Kingdom','Hong Kong','France','Germany','Netherlands','Switzerland','Norway','Romania']:['美国','加拿大','英国','中国香港','法国','德国','荷兰','瑞士','挪威','罗马尼亚']
 const [manual,choose]=useState(null)
 const pick=manual??(v.target>=0?v.target:v.best>=0?v.best:3)
 const allowed=i=>v.available==null||v.available===-1||!!(v.available&(1<<i))
 const online=['on','stillOn'].includes(v.status), stop=locked||v.busy
 const verified=online&&v.country===codes[v.target]
 const current=codes.indexOf(v.country)
 const state=locked?(en?'Unavailable during play, Focus or preview':'游戏、专注或预览期间不可操作'):v.busy?(en?'Checking connection…':'正在处理，请稍候…'):!v.cli?(en?'Set up once':'首次使用需要安装连接组件'):v.status==='login'?(en?'Sign in to Windscribe once, then refresh':'首次需在 Windscribe 登录免费账号，完成后点刷新'):online?(verified?(en?'Exit verified':'出口已验证'):v.country&&v.country!=='??'?(en?'Connected · verify target region':'已连接 · 请核对实际出口'):(en?'Connected · exit unverified':'已连接 · 出口尚未验证')):v.status==='off'?(en?'Disconnected':'未连接'):(en?'Status unknown · refresh':'未确认连接状态，请刷新')
 useEffect(()=>{if(v.cli&&!locked&&!v.busy)send('vpn:-1')},[v.cli,locked])
 const canConnect=!stop&&v.cli&&allowed(pick)&&(online||v.status==='off')
 return <>
 <section className="vpnHero">
  <button className="vpnPower" data-on={online} disabled={stop||(v.cli&&!online&&!canConnect)} aria-label={online?(en?'Disconnect VPN':'断开 VPN'):(en?'Enable VPN':'开启 VPN')} onClick={()=>send('vpn:'+(!v.cli?21:online?-2:pick))}><Power size={36}/></button>
  <strong className="regionStatus" role="status">{state}</strong>
  <span>{en?'Current exit':'当前出口'} · {current>=0?names[current]:v.country||'—'}</span>
  <small>{[v.usage&&((en?'Usage ':'已用 / 总量 ')+v.usage),online&&v.seconds>0&&((en?'Session ':'本次连接 ')+Math.floor(v.seconds/60)+'m '+v.seconds%60+'s'),v.requestMs>0&&((en?'Exit check ':'出口请求耗时 ')+v.requestMs+' ms')].filter(Boolean).join(' · ')}</small>
  <div className="actions">
   {!v.cli?<Cmd d={d} primary id="vpn:21" disabled={stop}>{en?'Install VPN component':'安装 VPN 组件'}</Cmd>:<>
   {(!online||!verified||pick!==v.target)&&<Cmd d={d} primary disabled={!canConnect} id={'vpn:'+pick}>{online?(en?'Switch to ':'切换至 '):(en?'Connect to ':'开启 VPN · ')}{names[pick]}</Cmd>}
   {online&&<Cmd d={d} primary={verified&&pick===v.target} disabled={stop} id="vpn:-2">{en?'Disconnect VPN':'断开 VPN'}</Cmd>}
   <Cmd d={d} disabled={stop} id="vpn:-1">{en?'Refresh':'刷新状态'}</Cmd></>}
  </div>
 </section>
 <Line title={en?'Free locations':'免费地区'} detail={en?'Windscribe · subject to quota and availability':'Windscribe · 可用性与额度以账号为准'}>{v.cli&&<Cmd d={d} id="vpn:24" disabled={stop}>{en?'Check exit':'检测出口'}</Cmd>}</Line>
 <div className="regionGrid">{codes.map((c,i)=><button key={c} aria-pressed={i===pick} disabled={stop||!allowed(i)} onClick={()=>choose(i)}><small>{c}</small>{names[i]}{v.best===i&&<small>{en?'Best':'推荐'}</small>}</button>)}</div>
 <p>{en?'Changes your public exit, not your account. Cloudflare checks the region after connecting. Disconnect before playing.':'连接后通过 Cloudflare 核对出口地区，不保存公网 IP。账号地区不会改变。进入游戏前请先断开。'}</p>
 </>
}
function NetworkHead({d,open,ask,lang}){
 const en=lang==='en'
 return <>
   <div className="dashboard"><section className="hero">
     <div className="eyebrow"><Wifi size={17}/>{d.wifi?'Wi-Fi':d.adapter||(en?'Network':'网络连接')}<span/>{d.quietMatch?(en?'Network comparison · probes off':'网络对照 · 已暂停探测'):d.node===4?(en?'Probes Paused':'已暂停探测'):d.ping?d.link:(en?'Awaiting Samples':'等待网络样本')}</div>
     <h1>{en?'Network Stability':'网络稳定性'}</h1>
     <Droplet icon={Wifi} label={en?'Network Tools':'网络工具'} act={e=>open('probe',e)}/>
     <div className="actions">
       {d.netOnly?<Cmd d={d} id="restore" primary size="lg">{en?'End & Restore':'结束并恢复'}</Cmd>:<Button variant="filled" size="lg" icon={<Zap/>} onClick={()=>ask('network')} disabled={d.disabled.includes('network')}>{en?'Optimize Network':'优化网络'}</Button>}
       <Button size="lg" icon={<SlidersHorizontal/>} onClick={e=>open('probe',e)}>{en?'Network Tools':'网络工具'}</Button>
       <Button size="lg" onClick={e=>open('region',e)}>{en?'VPN · Region':'VPN 改地区'}</Button>
       <Cmd size="lg" d={d} id="dns" loading={d.disabled.includes('dns')}>{en?'DNS Test':'DNS 测速'}</Cmd>
     </div>
   </section><AirCard d={d} en={en} open={open}/></div>
 </>
}
function NetworkDetails({d,open,lang}){
 const en=lang==='en'
 return <>
   {(d.options.quietNet.value||!d.options.limit.value)&&<div className="panel"><Line title={en?'Upload protection is off':'对局上传保护未启用'} detail={en?'Turn off comparison and enable gateway and public probes. Limits eligible uploaders only under congestion.':'关闭网络对照，开启网关和双公网探测。仅在拥塞时限制符合条件的后台上传。'}><Cmd d={d} disabled={d.active||d.game||d.readOnly} id="protection">{en?'Enable':'一键启用'}</Cmd></Line></div>}
   <div className="panel"><Line title={en?'Public Probe Target':'公网探测节点'} detail={en?'ICMP RTT reflects round-trip latency to the selected probe target; check in-game stats for actual game server ping.':'ICMP 延迟仅反映到探测节点的往返时间，游戏内 Ping 请以游戏统计为准。'}>
   <Select aria-label={en?'Public Node':'公网节点'} items={choiceItems(d.targets)} value={String(d.node)} disabled={d.nodeLocked} onValueChange={v=>send('node:'+v)}/></Line>
   {d.ping&&<Line title={d.link} detail={d.metrics+'\n'+d.advice}/>}
   {(d.network||d.netOnly)&&<Line title={en?'Session Optimization':'本次优化'} detail={d.network}/>}
   <Line title={en?'App Traffic Ranking':'应用流量排行'} detail={d.guard}><Button onClick={e=>open('ranking',e)}>{en?'View':'查看'}</Button></Line></div>
   {!d.quietMatch&&<Loss d={d} lang={lang}/>}
   <div className="panel"><Line title={en?'Rubber-banding with normal ping?':'Ping 正常，移动却瞬移？'} detail={en?'Check in-game RTT jitter, incoming/outgoing loss and frame time together. Compare the same server with Network comparison in Focus settings. Flux cannot read server corrections.':'对照游戏内的 RTT 抖动、收发丢包和帧时间。可在闪电面板开启「网络对照模式」，同区服复测。公网 Ping 不能判定服务器位置修正。'}><Button onClick={e=>open('focus',e)}>{en?'Focus settings':'专注设置'}</Button></Line></div>
   <div className="panel"><h3>{en?'Network Tools':'网络工具'}</h3><Probe d={d} en={en}/></div>
 </>
}
function Probe({d,en}){
 return <>
 <Line title={en?'30s Baseline A/B':'30 秒基线对比'} detail={d.baseline}><div className="actions"><Cmd d={d} id="compare"/><Cmd d={d} id="reset">{en?'Reset':'清空对比'}</Cmd></div></Line>
 <Line title={en?'DNS Latency Benchmark':'DNS 解析测速'} detail={d.dns}><Cmd d={d} id="dns" loading={d.disabled.includes('dns')}>{en?'Test':'测速'}</Cmd></Line>
 <Toggle d={d} id="both" title={en?'Throttle Upload on Optimize':'优化时同时限制上传'} detail={en?'Applies only to the background application selected below.':'仅对下方选中的后台应用生效。'}/>
 <Line title={en?'Temporary Upload Cap':'临时限制上传'} detail={d.limit}/>
 <div className="actions"><Select aria-label={en?'Target App':'限速应用'} items={choiceItems(d.appsList)} value={String(d.app)} disabled={d.appLocked} onValueChange={v=>send('app:'+v)}/><Cmd d={d} id="limit"/></div>
 <Line title={en?'Windows Network Settings':'Windows 网络设置'}><Cmd d={d} id="internet" icon={<ArrowUpRight/>}>{en?'Open':'打开'}</Cmd></Line></>
}
function Scan({d,open,go,lang}){
 const en=lang==='en'
 const [tab,setTab]=useState(0),busy=d.disabled.includes('scan')
 const alerted=d.findings.filter(x=>x.Check)
 const scopeItems=en
  ?[[Cpu,'Hardware & Kernel','Power policy, kernel timer precision, RAM, GPU driver & display'],[Network,'Network Link','Gateway, dual WAN probes, upload congestion & packet loss'],[Gamepad2,'VALORANT','Render settings, frame-time consistency, overlays & Game DVR'],[Layers3,'Background Apps','CPU, 3D GPU & RAM footprint across foreground & hidden groups']]
  :[[Cpu,'硬件与系统','供电策略、时钟精度、内存、显卡驱动与显示输出'],[Network,'网络链路','网关、公网探测、上传占用与拥塞'],[Gamepad2,'无畏契约','游戏配置、帧时间稳定性、叠加层与录制偏好'],[Layers3,'后台应用','按进程组查看 CPU、GPU与内存占用']]
 return <>
 <section className="hero">
 <div className="eyebrow"><ShieldCheck size={18}/>{d.scanned?d.audit:(en?'System, Network & Game Config':'系统、网络与游戏配置')}</div>
 <h1>{busy?(en?'Scanning…':'正在体检'):d.scanned?(en?alerted.length+' Attention Needed':alerted.length+' 项需关注'):(en?'Smart Checkup':'智能体检')}</h1>
 <Droplet icon={ScanLine} label={en?'Scan System':'扫描本机'} act={()=>{if(!busy)send('scan')}}/>
 <div className="actions">
 <Cmd d={d} primary icon={<ScanLine/>} id="scan" size="lg" loading={busy}>{d.scanned?(en?'Rescan':'重新体检'):(en?'Run Checkup':'开始体检')}</Cmd>
 <Button size="lg" icon={<Layers3/>} onClick={e=>open('background',e)}>{en?'Background Apps':'后台应用'}</Button>
 {d.scanned&&<Button size="lg" onClick={e=>open('plan',e)}>{en?'Optimization Plan':'优化预览'}</Button>}</div>
 </section>
 <div className="sectionHead"><h2>{d.scanned?(en?'Diagnostic Results':'体检结果'):(en?'Inspection Scope':'检查范围')}</h2>
 {d.scanned&&<Segment name={en?'Filter':'检查过滤'} labels={en?['All','Alerts']:['全部','需关注']} index={tab} onChange={setTab}/>}</div>
 <div className="panel">
 {busy?<div className="scanning"><Spinner/>{en?'Inspecting kernel parameters & background load…':'正在读取系统状态与后台负载…'}</div>:!d.scanned?
 scopeItems.map(([ico,label,desc])=><Line key={label} icon={ico} title={label} detail={desc}/>)
 :<>
 {tab===1&&!alerted.length&&<Line title={en?'No items require attention':'未发现需要关注的项目'}/>}
 {d.findings.map((f,i)=>tab&&!f.Check?null:<Line key={i} icon={f.Check?TriangleAlert:CircleCheck} title={f.Title} detail={f.Detail}>
 {f.Link&&(f.Link==='tune'?<Button onClick={()=>go(1)}>{en?'Network':'查看网络'}</Button>:<Cmd d={d} id={'finding:'+i}>{f.Link==='capture'?(en?'Sample':'采样'):(en?'Settings':'系统设置')}</Cmd>)}</Line>)}
 </>}</div>
 <div className="panel"><Line title={d.estimate||(en?'FPS Assessment':'帧率评估')} detail={d.hint}><Cmd d={d} id="explain">{en?'Guide':'采样说明'}</Cmd><Record d={d} en={en}/></Line></div>
 </>
}
function Background({d,en}){
 const [filter,setFilter]=useState(0)
 return <><p>{d.background}</p>
 <div className="actions"><Cmd d={d} id="inspect" loading={d.disabled.includes('inspect')}>{en?'Scan Background':'扫描后台'}</Cmd><Cmd d={d} id="smart"/><Cmd d={d} id="hidden"/></div>
 {d.pauses&&<Line title={en?'Pause Status':'暂停状态'} detail={d.pauses}><Cmd d={d} id="resume">{en?'Cancel / Resume':'取消或恢复'}</Cmd></Line>}
 {!!d.tasks?.length&&<>
 <div className="between"><Segment name={en?'Filter':'后台筛选'} labels={en?['All','Hidden','Selected']:['全部','隐藏','已选']} index={filter} onChange={setFilter}/><small>{d.tasks.filter(t=>t.pick).length+(en?' selected':' 组已选')}</small></div>
 {d.tasks.map((t,i)=>filter===1&&!t.Hidden||filter===2&&!t.pick?null:<Line key={i} title={t.Display+' · '+t.ProcessCount+(en?' proc':' 个进程')} detail={t.Category+' · '+fmt(t.mb)+' MB · CPU '+fmt(t.Cpu,1)+'% · GPU '+fmt(t.Gpu,1)+'%\n'+t.ActionText}>
 <Checkbox aria-label={t.Display} checked={t.pick} disabled={t.disabled} onCheckedChange={v=>send('pick:'+i+':'+Number(v))}/></Line>)}</>}
 </>
}
function Review({d,open,theme,lang}){
 const en=lang==='en'
 const a=d.analysis,any=!!a.series?.length
 const scoreLabels=en?['Avg FPS','1% Low','Best 5s','Slowest · ms']:['平均 FPS','1% Low','最佳 5 秒','最慢帧 · ms']
 return <>
 <section className="hero">
 <div className="eyebrow"><Activity size={18}/>{en?'VALORANT':'无畏契约'}<span/>{en?'Foreground Frame Capture':'前台帧采样'}</div>
 <h1>{en?'Frame Replay':'帧率回放'}</h1>
 <Droplet icon={AudioLines} label={en?'Calibration & A/B':'查看校准与对比'} act={e=>open('trial',e)}/>
 <div className="actions"><Record d={d} primary en={en}/><Button size="lg" icon={<ChartSpline/>} onClick={e=>open('trial',e)}>{en?'Calibration & A/B':'校准与对比'}</Button><Cmd id="report" d={d} size="lg">{en?'Match Report':'对局报告'}</Cmd></div>
 </section>
 <div className="sectionHead"><h2>{en?'Timeline':'时间线'}</h2><div className="actions"><Cmd d={d} id="recent:0">{en?'Last Match':'最近一局'}</Cmd><Cmd d={d} id="recent:1">{en?'Last Trial':'最近校准'}</Cmd></div></div>
 <div className="panel">
 {!any?<div className="void"><AudioLines/><h3>{en?'Awaiting Foreground Frames':'等待前台帧数据'}</h3><p>{en?'Run a 60-second capture in the Practice Range, or enable Extreme Mode to record a match automatically.':'在训练场开始 60 秒采样，或开启极限模式记录一局游戏。'}</p><Cmd d={d} id="explain">{en?'How to Sample':'如何采样'}</Cmd></div>:<>
 <p>{a.title}</p>
 <div className="stats">{scoreLabels.map((n,i)=><div key={n}><small>{n}</small><strong>{a.score[i]}</strong></div>)}</div>
 <div className="between"><div className="actions"><Cmd d={d} id="low">{en?'Lowest FPS':'最低帧率'}</Cmd><Cmd d={d} id="slow">{en?'Slowest Frame':'最慢帧'}</Cmd><Cmd d={d} id="drop">{en?'Dropped':'未显示帧'}</Cmd></div>
 <div className="actions"><Cmd d={d} id="prev" icon={<ChevronLeft/>} aria-label={en?'Previous':'上一段'} disabled={a.left===0}/><Cmd d={d} id="range"/><Cmd d={d} id="next" icon={<ChevronRight/>} aria-label={en?'Next':'下一段'} disabled={a.left+a.count>a.end}/></div></div>
 <p>{a.cursor}</p>
 </>}
 </div>
 {any&&<Fight d={d} en={en} send={send}/>}
 <div className="panel"><FeedbackBox key={d.reportRevision} d={d} en={en} send={send} review/></div>
 {any&&<Playback d={d} theme={theme} send={send} lang={lang}/>}<div className="panel"><Line title={en?'Same-Device Multi-Run A/B':'同机多轮对比'} detail={a.compare}><Button onClick={e=>open('trial',e)}>{en?'Calibrate':'校准'}</Button></Line></div>
 </>
}
function FocusAction({d,commit,en}){
 const raw=rawSessionState(d),state=sessionState(d,en), running=d.extreme&&d.active, ending=d.finishing||d.pending||running
 const elapsed=Math.max(0,d.elapsed||0)
 const duration=[Math.floor(elapsed/3600),Math.floor(elapsed/60)%60,elapsed%60].map(n=>String(n).padStart(2,'0')).join(':')
 const reason=en
  ?(d.pending?'Please restore previous temporary settings first.':d.finishing?'Status updates automatically once settings are restored.':running?
    (d.guardFailed?'Admin helper unavailable. Adaptive frame tuning is paused.':!d.guardGranted?'Waiting for Windows approval to measure frames.':d.incomplete?'Some settings could not be applied; check details below.':'Auto-restores after exiting the game, or stop manually anytime.'):
    d.testing?'Finish calibration first.':d.recording?'Stop manual capture first.':'Measures ready maps and reviews impact after play. Requires UAC.')
  :(d.pending?'请先恢复上次的临时设置。':d.finishing?'还原系统设置后会自动更新状态。':running?
    (d.guardFailed?'测帧不可用，已暂停按帧率调优。':!d.guardGranted?'基础设置已应用，请在 Windows 中完成授权。':d.incomplete?'部分设置未应用，请查看专注详情。':'退游后自动恢复，也可以随时手动结束。'):
    d.testing?'请先结束校准。':d.recording?'请先结束手动采样。':'地图就绪后按需调整，赛后核对影响。测帧需要 Windows 授权。')
 return <section className="focusAction" data-state={raw}>
  <div className="between"><h3><Zap fill="currentColor"/>{en?'Extreme Mode':'极限模式'}</h3><span role="status" className="modeState">{state}</span></div>
  <p>{reason}{running&&d.stage&&<><br/>{d.stage}</>}</p>
  {running&&<b className="timerValue">{(en?'Active　':'已运行　')+duration}</b>}
  <Button size="lg" variant="filled" icon={ending?<RefreshCw/>:<Zap fill="currentColor"/>}
     loading={d.finishing} disabled={d.finishing||!ending&&(d.testing||d.recording||d.disabled.includes('extreme'))}
     onClick={()=>commit(ending?'restore':'extreme')}>
    {d.finishing?(en?'Restoring…':'正在恢复'):d.pending?(en?'Restore Now':'立即恢复设置'):running?(en?'End & Restore':'结束并恢复'):(en?'Start Extreme Mode':'一键开启极限模式')}
  </Button>
  {d.readOnly&&<small>{en?'Read-only preview: clicking will not alter system settings.':'只读预览中，点击不会更改系统设置。'}</small>}
 </section>
}
function Panel({id,d,open,ask,pref,change,lang,changeLang,commit,tone,selectTone,lines,toggleLines}){
 const en=lang==='en'
 const o=(id,title,detail)=><Toggle {...{id,d,title,detail}}/>
 if(id==='wheel')return <WheelTest en={en}/>
 if(id==='receipt'&&d.decision)return <section className="runReceipt" aria-live="polite">
  <div className="receiptHeadline"><Activity size={20}/><strong>{d.decision.state}</strong></div>
  {d.decision.metrics&&<p>{d.decision.metrics}</p>}
  <ol>{d.decision.lines.map((row,i)=><li key={i}><time>{row.slice(0,8)}</time><div>{row.slice(8).trim()}</div></li>)}</ol>
  <small>{en?'Local activity only. Measurements are not proof of a performance gain.':'仅在本机展示。采样值不代表已获得性能提升。'}</small>
 </section>
 if(id==='focus')return <>
  {d.extreme&&<Line title={d.recordState} detail={d.saveError?(en?'Checkpoint failed. Check disk space.':'本机快照写入失败，请检查存储空间。'):(en?'Local summary every 20s during gameplay.':'游戏期间每 20 秒保存一次本机摘要。')}>{d.canRetry&&<Cmd id="retryCapture" d={d}>{en?'Retry':'重新授权'}</Cmd>}</Line>}
  <FocusAction d={d} commit={commit} en={en}/>
  {d.radioQuality&&<Line title={en?'Wi-Fi link':'无线链路'} detail={d.radioQuality}/>}
  {d.extreme&&d.networkGuard&&<Line title={en?'Live protection':'本次网络保护'} detail={d.networkGuard}/>}
  {d.decision?.lines?.length>0&&<Line title={en?'Optimization details':'优化明细'} detail={d.decision.state}><Button onClick={e=>open('receipt',e)}>{en?'View all':'查看全部'}</Button></Line>}
  {o('auto',en?'Auto-Start on Game Launch':'游戏启动时自动开启',en?'Activates while Flux is running; auto-restores after game exit.':'Flux 运行时生效，退出游戏后自动恢复。')}
  {d.targetsFps&&<Line title={en?'Frame reference':'慢帧参考'} detail={en?'Used to spot frame dips. Does not cap FPS.':'用于识别持续掉帧，不修改帧率上限。'}>
   <Select aria-label={en?'Frame reference':'慢帧参考'} items={choiceItems(d.targetsFps.map(v=>v?v+' FPS':(en?'Auto':'自动')+(d.displayFps?' · '+d.displayFps+' Hz':'')))} value={String(d.selectedFps)} disabled={d.extreme} onValueChange={v=>send('fpsTarget:'+v)}/></Line>}
  {d.targetsFps&&<Line title={en?'One-time analysis':'单次深查'} detail={en?'Optional 8 s trace on a frame dip. Adds work during play. Local summary only.':'遇到慢帧时额外测约 8 秒。会增加开销，仅保留本机摘要，下次自动关闭。'}>
    <Select aria-label={en?'One-time analysis':'单次深查'} items={choiceItems(en?['Off','CPU scheduling','GPU busy']:['关闭','线程调度','逐帧 GPU'])} value={String(d.probeNext)} disabled={d.extreme} onValueChange={v=>send('probeNext:'+v)}/></Line>}
  {o('yield',en?'Background CPU Yield':'后台让出处理器',en?'Lowers priority for busy, hidden launcher, wallpaper and graphics helpers while the game is in front.':'游戏线程繁忙时，让反复抢占的隐藏辅助进程降低优先级，按需提前暂停动态壁纸。')}
  {d.options.yield.value&&d.options.memoryYield&&o('memoryYield',en?'Background memory priority':'内存优先让路',en?'Under memory pressure, Windows can reclaim new background pages first. No forced memory clearing.':'内存紧张时，降低争用资源的隐藏辅助进程的内存优先级。由 Windows 决定何时回收，不强制清空内存。')}
  {d.options.yield.value&&d.options.ecoYield&&o('ecoYield',en?'EcoQoS for helpers · test':'后台节能调度 · 对照',en?'Optional. Ask Windows to favor efficiency for busy hidden helpers. Does not change game scheduling.':'可选对照。仅对持续占用 CPU 的隐藏辅助进程请求 EcoQoS，不改游戏调度。')}
  {o('quietNet',en?'Network comparison':'网络对照模式',en?'Turn on to stop active probes, traffic monitoring, Wi-Fi adjustments and upload limits.':'关闭时检测网关及双公网。打开此项可停用主动探测、无线调整和上传限速。')}
  {!d.options.quietNet.value&&d.options.streamGuard&&o('streamGuard',en?'Wi-Fi match guard':'Wi-Fi 对局保护',en?'On a strong link with repeated local spikes or isolated receive stalls, keep temporary media mode across short round breaks. No driver edits.':'自适应模式。强信号下反复停收或网关与公网同步抖动时，尝试临时开启媒体流模式。切网、切出或退游时释放。')}
  {!d.options.quietNet.value&&o('scanLease',en?'Wi-Fi scan experiment':'无线扫描实验',en?'Off by default. Pause background Wi-Fi scans on strong links while playing. Roaming can be delayed.':'默认关闭。游戏前台且信号强时暂停后台扫描，可能延迟漫游。')}
  {!d.options.quietNet.value&&o('limit',en?'Smart Upload Guard':'智能上传保护',en?'Only caps repeated, dominant uploads during congestion. Per-app rates use event time and appear after a short delay. Requires UAC.':'仅在拥塞时限制持续占主要上传的已知程序。应用流量按事件时间统计，显示稍有延迟，需管理员权限。')}
  {!d.options.quietNet.value&&d.options.downloadGuard&&o('downloadGuard',en?'Yield background downloads':'后台下载让路',en?'Opt in. During sustained queueing, briefly pause a hidden qBittorrent, FDM or IDM process in Program Files. Up to 25 s. Transfers may reconnect.':'仅在持续下载挤占网络时，临时暂停标准目录下隐藏的 qBittorrent、FDM 或 IDM 进程，最长 25 秒。下载可能需要重连。')}
  {o('sync',en?'Pause Sync Clients in Match':'对局中暂停同步',en?'Suspends windowless OneDrive & Phone Link during match; resumes on exit.':'仅暂停无窗口的 OneDrive 与手机连接，退游恢复。')}
  <h4>{en?'Light Focus':'轻量专注'}</h4>
  {o('fast',en?'AC Best Performance Power':'插电时优先性能')}{o('wifi',en?'Minimize Wi-Fi Power Saving':'降低 Wi-Fi 省电干预')}{o('game',en?'Enable Windows Game Mode':'启用 Windows 游戏模式')}{o('dvr',en?'Disable Background Game DVR':'临时关闭游戏录制')}
  {d.active&&<p>{d.sessionInfo}</p>}</>
 if(id==='device')return <>
  <Line title={d.model} detail={d.displayInfo?(en?'Primary desktop · ':'主屏桌面 · ')+d.display:d.display} icon={Monitor}/>
  {d.displayInfo?.higher&&<Line title={en?'Higher refresh rate available':'主屏可用更高刷新率'} detail={en?'Windows lists '+d.displayInfo.max+' Hz at the same resolution. This affects the display, not rendered FPS. Check outside a game.':'同分辨率下 Windows 还列出了 '+d.displayInfo.max+' Hz。刷新率影响画面显示，不会直接提高游戏帧数。请在游戏外核对。'}>
   <Cmd d={d} id="display" disabled={d.active||d.game||d.readOnly}>{en?'Advanced Display':'高级显示'}</Cmd></Line>}
  <Line title={d.cpu} detail={d.coreStatus} icon={Cpu}/>
  <div className="cores">{d.core.map((v,i)=><span key={i} title={'CPU '+i+' · '+fmt(v)+'%'}><i style={{height:Math.max(0,v)+'%'}}/></span>)}</div>
  <Line title={d.gpu} detail={d.heat+(en?'\nPower ':'\n功耗 ')+fmt(d.gpuPower,1)+(en?' W　·　Clock ':' W　·　频率 ')+fmt(d.gpuClock)+(en?' MHz　·　VRAM ':' MHz　·　显存 ')+fmt(d.vram/1024,1)+(en?' GB\nPower Limit ':' GB\n功率上限 ')+fmt(d.cap)+(en?' W　·　Max ':' W　·　最高 ')+fmt(d.maxW)+' W'} icon={Gpu}/>
  <Line title={(en?'Physical RAM · ':'物理内存 · ')+d.ram} detail={(en?'Available ':'可用 ')+fmt(d.stats.Free,1)+(en?' GB　·　Used ':' GB　·　占用 ')+fmt(d.stats.Mem)+'%'} icon={MemoryStick}><Button onClick={()=>ask('memory')}>{en?'Purge RAM':'整理内存'}</Button></Line>
  <Line title={en?'System Timer':'系统时钟'} detail={d.timer+' ms'} icon={Timer}/>
  <div className="actions"><Cmd d={d} id="gpu">{en?'Graphics Settings':'图形设置'}</Cmd>{!d.displayInfo?.higher&&<Cmd d={d} id="display" disabled={d.active||d.game||d.readOnly}>{en?'Advanced Display':'高级显示'}</Cmd>}</div></>
 if(id==='region')return <RegionPanel d={d} en={en}/>
 if(id==='wireless')return <Diagnostics d={d} en={en}/>
 if(id==='settings')return <>
  <Line title={en?'Open in tray at sign-in':'登录 Windows 时启动'} detail={d.installed?(en?'For Flux only. Turn on Auto-Start in Focus to capture matches.':'仅启动 Flux。要自动测帧，还需在专注里打开游戏启动时自动开启。'):(en?'Available after installing Flux.':'安装版可用。')}><Cmd d={d} id={'startup:'+(d.launch?0:1)} disabled={!d.installed||d.readOnly}>{d.launch?(en?'Turn off':'关闭'):(en?'Turn on':'开启')}</Cmd></Line>
  <Line title={en?'Close to tray':'关闭窗口后保留托盘'} detail={en?'Double-click the tray icon to return. Quitting ends capture.':'双击托盘图标可重新打开。完全退出将停止录制并结束专注。'}><Cmd d={d} id="quit">{en?'Quit Flux':'退出 Flux'}</Cmd></Line>
  <Line title={en?'Scroll Wheel Test':'滚轮复测'} detail={en?'Check for unintended direction changes.':'检查切枪时可能出现的滚轮反向信号。'}><Button onClick={e=>open('wheel',e)}>{en?'Test':'测试'}</Button></Line>
  <Palette tone={tone} select={selectTone} en={en}/>
  <Line title={en?'Glass contours':'背景流线'}><Switch aria-label={en?'Glass contours':'背景流线'} checked={lines} onCheckedChange={toggleLines}/></Line>
  <Line title={en?'Language':'语言'} detail={en?'Switch interface language between Chinese and English':'即时切换中文与英文界面'}><Segment labels={['中文','English']} index={en?1:0} onChange={i=>changeLang(i?'en':'zh')} name={en?'Language':'语言'}/></Line>
  <Line title={en?'Appearance':'外观'}><Segment labels={en?['System','Light','Dark']:['跟随系统','浅色','深色']} index={['system','light','dark'].indexOf(pref)} onChange={i=>change(['system','light','dark'][i])} name={en?'Appearance':'外观'}/></Line>
  <Line title={en?'Full Screen':'全屏显示'} detail={en?'Press F11 to toggle, Esc to exit':'F11 切换，Esc 退出'}><Switch aria-label={en?'Full Screen':'全屏显示'} checked={d.fullscreen} onCheckedChange={()=>send('full')}/></Line>
  <Line title={en?'Privileges':'权限'} detail={d.admin?(en?'Running as Administrator':'以管理员身份运行'):(en?'Running as standard user.':'当前以普通用户身份运行。')}>{!d.admin&&<Cmd d={d} id="admin">{en?'Relaunch as Admin':'管理员重启'}</Cmd>}</Line>
  <Line title={en?'Memory copy speed':'内存复制实测'} detail={(d.memoryScore?d.memoryScore+' GB/s · ':'')+(en?'Five runs, median. AC power and idle desktop required.':'插电且游戏关闭时可测，取 5 轮中位数。')}><Cmd d={d} id="memorytest" disabled={d.active||d.game||!d.ac||d.readOnly||d.memoryRunning||d.recording||d.testing} loading={d.memoryRunning}>{en?'Measure':'测量'}</Cmd></Line>
  <Line title={en?'Software Update':'检查更新'} detail={d.repo?d.update:(en?'Local preview · public releases pending':'本地体验版 · 暂未连接公开发布渠道')}><Cmd d={d} id="update" loading={d.updating}>{d.newVersion?(en?'Update now':'立即更新'):(en?'Check':'检查更新')}</Cmd></Line>
  {d.sharing?.endpoint&&!d.sharing.undecided&&<Line title={en?'Automatic match feedback':'赛后自动反馈'} detail={d.sharing.automatic?(en?'On · Turn off to cancel pending summaries.':'已开启 · 关闭后取消待发送的摘要。'):(en?'Off · Stays off until you choose to re-enable.':'已关闭 · 开启极限模式也不会重新打开。')}><Switch aria-label={en?'Automatic match feedback':'赛后自动反馈'} checked={d.sharing.automatic} disabled={d.readOnly} onCheckedChange={v=>{if(!v)send('share:{"action":"disable"}');else ask('enableFeedback')}}/></Line>}
  <FeedbackBox d={d} en={en} send={send}/>
  <Line title={en?'Restore Snapshot':'恢复快照'} detail={d.pending?(en?'Pending temporary settings detected.':'检测到待恢复的设置。'):d.active?(en?'End active session and revert temporary tweaks.':'结束当前会话并还原临时设置。'):(en?'No pending temporary changes.':'当前没有待恢复的更改。')}><Cmd d={d} id="restore" disabled={!d.active&&!d.pending}>{en?'Restore Now':'立即恢复'}</Cmd></Line>
  <p>Flux Liquid {d.version||'15.0.0'}　·　Windows x64　·　{en?'Stable · signed updates':'正式版 · 更新清单签名验证'}</p></>
 if(id==='ranking')return <><Line title={en?'Live Upload':'实时上传'} detail={d.topUp||(en?'Start Extreme Mode to inspect app flows.':'等待极限模式开始采样。')}/><Line title={en?'Live Download':'实时下载'} detail={d.topDown||(en?'Start Extreme Mode to inspect app flows.':'等待极限模式开始采样。')}/><p>{d.guard} {d.policy}</p><Line title={en?'NIC Download':'网卡下载'} detail={d.down}/><Line title={en?'NIC Upload':'网卡上传'} detail={d.up}/></>
 if(id==='probe')return <Probe d={d} en={en}/>
 if(id==='trial')return <>
  <Line title={en?'Device Calibration':'本机校准'} detail={d.analysis.guide}><Cmd id="help" d={d}>{en?'Steps':'步骤'}</Cmd></Line>
  {o('extra',en?'Tag as Extreme + Custom Tweak':'标记为极限＋自选设置',en?'Available while Extreme Mode is active. Keep settings identical across 3 runs.':'开启极限模式后可选。三轮保持相同设置。')}
  <Line title={en?'Median of Last 3 Runs':'最近三轮的中位数'} detail={d.analysis.compare}/>
  <p>{en?'Compares records matching identical hardware, driver, display mode, and AC power state.':'仅比较同一硬件、驱动、显示模式和供电条件下的记录。'}</p></>
 if(id==='plan')return <><p>{d.plan}</p>
 {d.checks.map(c=><Line key={c.name} title={c.name} detail={c.now+(c.enabled&&!c.met?' → '+c.target:'')}><small>{c.met?(en?'Optimal':'已满足'):c.enabled?(en?'Will Apply':'待调整'):(en?'Unchanged':'保持原值')}</small></Line>)}</>
 if(id==='background')return <Background d={d} en={en}/>
}
const promptsZh={
 enableFeedback:['重新开启赛后自动反馈？','从下次极限模式起，退游后经 Cloudflare 向 Flux 维护者发送版本、硬件与驱动、显示参数、帧率、卡顿和网络探测摘要。保留 30 天，可随时关闭或在原电脑撤回。'],
 extreme:['开启极限模式？','在本机读取游戏日志中的地图状态与入站统计。赛后核对影响，退游或手动结束时恢复临时设置。'],
 network:['应用网络优化？','按当前设置调整插电无线策略，并在样本充足时比较前后 30 秒表现。'],
 memory:['整理内存？','将压缩后台进程工作集，重新使用应用时可能需要重新载入数据。']
}
const promptsEn={
 enableFeedback:['Enable automatic reports again?','After future Extreme sessions Flux will send its version, hardware, driver, display, frame, stutter and network summaries via Cloudflare to the maintainer. Reports expire after 30 days. Disable or withdraw on this PC.'],
 extreme:['Start Extreme Mode?','Reads map state and inbound totals locally. Reviews impact after play and restores temporary changes when you end the session or exit the game.'],
 network:['Optimize Network?','Applies maximum AC Wi-Fi performance policy and compares 30-second latency before and after when sufficient samples exist.'],
 memory:['Purge Physical RAM?','Trims background process working sets to reclaim free memory immediately.']
}
// Keep sampling in the host. While a large overlay covers the plots, leave
// their last frame in place and catch up with the current data on dismissal.
const Content=memo(function Content({Page,view,net}){
 return <Page {...view} net={net}/>
},(a,b)=>a.Page===b.Page&&a.net===b.net&&a.view.theme===b.view.theme&&a.view.lang===b.view.lang&&
  (b.covered||a.view.d===b.view.d))
function App(){
 const [rawD,setData]=useState(null),[pref,setPref]=useState(getTheme),[theme,setTheme]=useState(()=>toTheme(getTheme()))
 const [lines,setLines]=useState(()=>localStorage.getItem('flux.lines')!=='0')
 function toggleLines(v){setLines(v);localStorage.setItem('flux.lines',v?'1':'0')}
 const [tone,setTone]=useState(()=>palettes.find(p=>p[0]===localStorage.getItem('flux.color'))?.[0]||'orange')
 const swatch=palettes.find(p=>p[0]===tone)
 function selectTone(value){localStorage.setItem('flux.color',value);setTone(value)}
 const [lang,setLang]=useState(getLang)
 const en=lang==='en'
 const d=useMemo(()=>localizeData(rawD,lang),[rawD,lang])
 const [page,setPage]=useState(0),[dialog,setDialog]=useState(''),[panel,setPanel]=useState(''),[toast,setToast]=useState(''),[compact,setCompact]=useState(false)
 useEffect(()=>{
   if(panel!=='device')return
   send('displayWatch:1')
   return ()=>send('displayWatch:0')
 },[panel])
 useLayoutEffect(()=>{
   if(!dialog)return
   send('retain:3')
   return ()=>send('release:3')
 },[!!dialog])
 const displayed=useDeferredValue(page),requestedPage=useRef(null),requestAt=useRef(0)
 const scroller=useRef(),direction=useRef(1),origin=useRef(),modal=useRef(),previous=useRef(0),first=useRef(true),lastNote=useRef(''),closeTimer=useRef()
 // Publish before the chart layout effects read theme-dependent CSS colors.
 useInsertionEffect(()=>{document.documentElement.dataset.theme=theme},[theme])
 useLayoutEffect(()=>{
   if(rawD)send('theme:'+(theme==='dark'?1:0))
 },[theme,!!rawD])
 useLayoutEffect(()=>{
   document.documentElement.lang=en?'en':'zh-CN'
   document.title=en?'Flux · Game Performance Center':'Flux · 游戏性能中心'
   if(rawD)send('lang:'+(en?1:0))
 },[en,!!rawD])
 function change(value){localStorage.setItem('flux.mode',value);setPref(value);setTheme(toTheme(value))}
 function changeLang(value){localStorage.setItem('flux.lang',value);setLang(value)}
 function go(i){if(i===page){scroller.current?.scrollTo({top:0,behavior:reduce()?'instant':'smooth'});return}
  direction.current=i>page?1:-1;requestedPage.current=i;requestAt.current=performance.now();setPage(i);send('page:'+i)}
 function open(id,event){
  origin.current=event?.currentTarget?.getBoundingClientRect()
  setPanel(id)
 }
 useEffect(()=>{
   const sync=()=>{if(getTheme()==='system')setTheme(toTheme('system'))}
   let timeline=null
   const handle=({data})=>{
     document.documentElement.toggleAttribute('data-resting',data.hostActive===false)
     timeline=nextWindow(timeline,data.clockMs,performance.now())
     data.timeline=timeline
     if(requestedPage.current!==null&&data.page!==requestedPage.current&&performance.now()-requestAt.current<850)return
     requestedPage.current=null
     if(data.page!==previous.current){previous.current=data.page;setPage(data.page)}
     if(lastNote.current!==data.status){lastNote.current=data.status
       if(!data.banner&&data.status){setToast(data.status);clearTimeout(closeTimer.current);closeTimer.current=setTimeout(()=>setToast(''),4100)}
     }
     setData(last=>last&&last.clockMs===data.clockMs&&last.period===data.period&&last.node===data.node&&last.reviewing===data.reviewing&&last.ping===data.ping?{...data,rows:last.rows}:data)
   }
   mode.addEventListener('change',sync)
   bridge?.addEventListener('message',handle);send('ready');if(localStorage.getItem('flux.wifiAuto')==='1')send('wifiAuto:1');if(localStorage.getItem('flux.recovery')==='1')send('recover:1')
   return ()=>{bridge?.removeEventListener('message',handle);mode.removeEventListener('change',sync)}
 },[])
 useEffect(()=>{
   const key=e=>{
    if(e.key==='F11'){e.preventDefault();send('full')}
    if(dialog||panel)return
    if(e.key==='Escape')send('escape')
    if(e.ctrlKey&&/^[1-4]$/.test(e.key)){e.preventDefault();go(+e.key-1)}
   }
   addEventListener('keydown',key);return ()=>removeEventListener('keydown',key)
 })
 useLayoutEffect(()=>{
   if(!d)return
   scroller.current.scrollTop=0;setCompact(false)
   if(!reduce()){
    const view=document.querySelector('main'),sign=direction.current
    const entry=first.current?'translate3d(0,14px,0)':'translate3d('+sign*23+'px,0,0)'
    view.animate([{opacity:first.current?.1:.68,transform:entry},{opacity:1,transform:'translate3d(0,0,0)'}],{duration:first.current?370:265,easing:'cubic-bezier(.19,.85,.24,1)'})
   }
   first.current=false
 },[displayed,!!d])
 useLayoutEffect(()=>{
   if(!panel||panel==='focus'||panel==='settings'||reduce()||!origin.current)return
   const r=origin.current,el=modal.current
   const frame=requestAnimationFrame(()=>{
    if(!el?.open)return
    const surface=el.querySelector('.lg-modal-card')||el
    const t=surface.getBoundingClientRect(),x=r.x+r.width/2-t.x-t.width/2,y=r.y+r.height/2-t.y-t.height/2
    surface.animate([{translate:x+'px '+y+'px',scale:Math.max(.1,r.width/t.width)+' '+Math.max(.08,r.height/t.height),opacity:.2},
    {translate:'0px -3px',scale:'1.012 1.017',opacity:1,offset:.79},{translate:'0px 0px',scale:'1',opacity:1}],{duration:490,easing:'cubic-bezier(.21,.81,.23,1)'})
   });return ()=>cancelAnimationFrame(frame)
 },[panel])
 useLayoutEffect(()=>{
  if(!rawD)return
  const launch=document.getElementById('opening')
  if(!launch||launch.classList.contains('ready'))return
  const stop=()=>{window.removeEventListener('keydown',skip,true);launch.removeEventListener('click',skip)}
  const dismiss=(fast=false)=>{
   if(launch.classList.contains('ready'))return
   stop()
   if(fast||rawD.warmResume||rawD.game||reduce()){launch.remove();return}
   const logo=document.querySelector('.brand .fluxF'),mark=launch.querySelector('.fluxF')
   if(logo&&mark){
     const start=mark.getBoundingClientRect(),end=logo.getBoundingClientRect()
     const x=end.left+end.width/2-start.left-start.width/2,y=end.top+end.height/2-start.top-start.height/2
     mark.animate([{transform:'none'},{transform:'translate3d('+x+'px,'+y+'px,0) scale('+end.width/start.width+')'}],{duration:460,easing:'cubic-bezier(.42,0,.16,1)',fill:'forwards'})
     launch.querySelector('strong').animate([{opacity:1},{opacity:0}],{duration:180,fill:'forwards'})
   }
   launch.classList.add('ready')
   setTimeout(()=>launch.remove(),490)
  }
  const skip=e=>{if(e.type==='click'||e.key==='Escape'||e.key==='Enter'){e.preventDefault();e.stopPropagation();clearTimeout(handle);dismiss(true)}}
  launch.addEventListener('click',skip)
  window.addEventListener('keydown',skip,true)
  const handle=setTimeout(()=>dismiss(),reduce()||rawD.warmResume||rawD.game?0:Math.max(0,1370-performance.now()))
  return ()=>{clearTimeout(handle);stop()}
 },[!!rawD])
 const [later,setLater]=useState('')
 const seenReceipt=useRef(0)
 useEffect(()=>{
  const n=d?.decision?.revision
  if(!n||n<=Math.max(d?.receiptSeen||0,seenReceipt.current)||!d?.hostActive||dialog||d?.sharing?.prompt||d?.sharing?.pendingReport>=0||d?.finishing)return
  if(panel==='receipt'){seenReceipt.current=n;send('seenReceipt:'+n);return}
  if(panel)return
  seenReceipt.current=n;send('seenReceipt:'+n)
  open('receipt')
 },[d?.decision?.revision,d?.hostActive,dialog,panel,d?.finishing,d?.sharing?.prompt,d?.sharing?.pendingReport])
 if(!d)return <div className="loading"><Brand en={en}/><Spinner/></div>
 const tabs=(en?navEn:navZh).map((label,i)=>{const Icon=navIcons[i];return {value:String(i),label,icon:<Icon/>}})
 const nameMap=en?nameMapEn:nameMapZh
 const prompts=en?promptsEn:promptsZh
 const props={d,open,go,theme:theme+'-'+tone,lang,tone,ask:id=>id==='extreme'&&d.sharing?.undecided?commit(id):setDialog(id)},Page=[Dashboard,Dashboard,Scan,Review][displayed]
 function commit(id){if(id==='enableFeedback'){send('share:{"action":"enable","consent":true}');return}setPanel('');send(id)}
 const footer={
 focus:<>{d.active&&!d.extreme&&d.netOnly&&<Button onClick={()=>commit('restore')}>{en?'Restore Network':'恢复网络设置'}</Button>}<Button variant="filled" onClick={()=>commit('focus')} disabled={d.extreme||d.testing||d.finishing||d.pending}>{d.active&&!d.netOnly?(en?'End Light Focus':'结束轻量专注'):(en?'Start Light Focus':'开启轻量专注')}</Button></>,
 background:<><Cmd d={d} id="pause">{en?'Pause in Game':'仅对局暂停'}</Cmd><Cmd d={d} id="closeApps" disabled={!d.tasks?.length} destructive>{en?'Close Selected':'关闭所选'}</Cmd></>,
 plan:<Button variant="filled" disabled={d.disabled.includes('optimize')} onClick={()=>commit('optimize')}>{en?'Apply Optimizations':'应用本次优化'}</Button>,
 trial:<><Button disabled={d.testing} onClick={()=>d.extreme?commit('restore'):setDialog('extreme')}>{d.extreme?(en?'End & Restore':'结束并恢复'):(en?'Start Extreme Mode':'开启极限模式')}</Button><Button variant="filled" onClick={()=>commit('trial')}>{d.testing?(en?'Cancel Trial':'取消校准'):(en?'Start Trial':'校准一轮')}</Button></>
 }
 const rawState=rawSessionState(d),dispState=sessionState(d,en)
 const localizedToast=toast?(en?localizeData({status:toast},'en').status:toast):''
 const regular=panel!=='focus'&&panel!=='settings'&&!!panel
 const panelContent=id=><Panel {...props} selectTone={selectTone} lines={lines} toggleLines={toggleLines} commit={commit} id={id} pref={pref} change={change} changeLang={changeLang}/>
 return <div className={'app p'+displayed+(compact?' compact':'')} data-tone={tone} style={{'--accent':swatch[3],'--deep':swatch[4],'--link':swatch[5],'--pigment':swatch[6]}}>
   <div className="sky" aria-hidden="true">
    <Optics theme={theme} tone={tone} lines={lines}/>
   </div>
   <div className="mast">
     <Brand preview={d.readOnly} en={en}/>
     <div className="actions"><ColorWell tone={tone} select={selectTone} en={en}/><LightSwitch theme={theme} change={change} en={en}/>
     <Button size="lg" icon={<ShieldCheck/>} onClick={e=>open('region',e)}>VPN{d.vpn?.status==='on'?' · ON':''}</Button>
     <Button size="lg" icon={<Settings2/>} aria-label={en?'Settings':'设置'} title={en?'Settings':'设置'} onClick={e=>open('settings',e)}/>
     <QuickMenu aria-label={en?'More actions':'更多操作'} items={[
      {label:d.fullscreen?(en?'Exit Full Screen':'退出全屏'):(en?'Full Screen':'全屏显示'),icon:<Maximize2/>,onSelect:()=>send('full')},
      {label:en?'Match Report':'对局报告',icon:<FileText/>,onSelect:()=>send('report')},
      {label:en?'Hardware Status':'本机状态',icon:<Cpu/>,onSelect:()=>open('device')},
      'separator',{label:en?'End & Restore':'结束并恢复',icon:<RefreshCw/>,disabled:!d.active&&!d.pending,onSelect:()=>send('restore')}
     ]}/>
     </div>
   </div>
   <ScrollArea ref={scroller} bar={78} foot={104} className="scroll" onScroll={e=>{const y=e.currentTarget.scrollTop;if(y>85||y<38)setCompact(y>85)}}>
     <main><Content Page={Page} view={props} net={displayed===1} covered={panel==='settings'||panel==='focus'}/></main>
   </ScrollArea>
   <nav aria-label={en?'Primary Navigation':'主导航'}>
     <Dock tabs={tabs} page={page} go={go} lang={lang}/>
     <div className="quick" data-state={rawState}><Button size="lg" aria-label={(en?'Focus Settings, ':'专注设置，')+dispState} title={(en?'Extreme Mode · ':'极限模式 · ')+dispState}
       icon={<Zap fill={d.extreme&&d.active?'currentColor':'none'}/>} onClick={e=>open('focus',e)}/><i aria-hidden="true"/></div>
   </nav>
   {d.sharing?.prompt&&<FirstShare key={d.sharing.prompt} source={d.sharing.prompt} en={en} send={send}/>}
   {d.newVersion&&d.newVersion!==later&&!d.game&&!d.active&&!panel&&!dialog&&!d.sharing?.prompt&&!(d.sharing?.pendingReport>=0)&&!d.caution?
    <Glass className="notice" style={{borderRadius:23}} role="status" aria-live="polite"><div className="upgradeText"><b>{en?'Software update':'发现新版本'} · {d.newVersion}</b><p>{d.update}</p>
    {d.updating&&d.updatePercent>=0?<div role="progressbar" aria-label={en?'Download':'下载进度'} aria-valuenow={d.updatePercent} className="upgradeTrack"><i style={{transform:"scaleX("+d.updatePercent/100+")"}}/></div>:<small>{en?'Your settings stay. Flux restarts after verification.':'保留原设置，验证通过后自动重启。'}</small>}</div>
    <Cmd d={d} primary id="update" loading={d.updating}>{en?'Update now':'立即更新'}</Cmd>
    <Button disabled={d.updating} onClick={()=>setLater(d.newVersion)}>{en?'Later':'稍后'}</Button></Glass>:
    d.sharing?.pendingReport>=0&&!(d.banner&&d.caution)&&!panel&&!dialog?<MatchTag key={d.sharing.pendingReport} d={d} en={en}/>:d.banner&&panel!=='receipt'?<Glass className="notice" style={{borderRadius:23}} role="status"><div><b>{d.banner}</b><p>{d.body}</p></div><button className="jump" aria-label={en?'Dismiss':'知道了'} onClick={()=>send('dismiss')}><X size={18}/></button></Glass>:localizedToast&&<div className="toast" role="status">{localizedToast}</div>}
   {['focus','settings'].map(id=><FastPanel key={id} active={panel===id} source={origin} name={id} title={nameMap[id]} en={en} footer={footer[id]} onDismiss={()=>setPanel('')}>{panelContent(id)}</FastPanel>)}
   <Modal ref={modal} open={regular} className="crystalForm" title={panel==='receipt'?(en?'Optimization details':'优化明细'):nameMap[panel]||'Flux'} onOpenChange={v=>{if(!v)setPanel('')}} footer={footer[panel]}>
     {regular&&<div className="inside">{panelContent(panel)}</div>}
   </Modal>
   <Dialog open={!!dialog} title={prompts[dialog]?.[0]||'Flux'} description={prompts[dialog]?.[1]+(dialog==='network'&&d.options.both.value?(en?' Also caps outbound upload for '+d.appsList[d.app]+'.':' 同时限制 '+d.appsList[d.app]+' 的上传。'):'')} onOpenChange={v=>{if(!v)setDialog('')}} actions={<><Button onClick={()=>setDialog('')}>{en?'Cancel':'取消'}</Button><Button variant="filled" onClick={()=>{commit(dialog);setDialog('')}}>{dialog==='enableFeedback'?(en?'Agree & enable':'同意并开启'):(en?'Continue':'继续')}</Button></>}/>
 </div>
}
createRoot(document.getElementById('root')).render(<App/>)
