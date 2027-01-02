import {useState,useEffect} from 'react'
import {Button,Modal,Switch} from 'glisse'
import {Activity,ChevronRight,ShieldCheck} from 'lucide-react'
const post=(x)=>window.chrome?.webview?.postMessage('share:'+JSON.stringify(x))
const val=(x,unit='')=>Number.isFinite(x)&&x>=0?x+unit:'—'
const time=t=>Math.floor(t/60)+':'+String(t%60).padStart(2,'0')
const clues={
 heat:['显卡报告热限制。检查散热，冷却后复测。','GPU thermal limit. Retest after cooling.'],
 ram:['可用内存不足 1.5 GB。先退出闲置应用再对比。','Under 1.5 GB available. Close idle apps and compare.'],
 gpu:['游戏 3D 负载较高。单独降低特效或抗锯齿后复测。','High GPU load. Retest with lower effects or AA.'],
 cpu:['最忙核心负载较高。检查多线程渲染及后台 CPU 占用。','Busy CPU core. Check multithreaded rendering and background load.'],
 lan:['网关延迟偏高。用网线复测，单独判断网络问题。','High gateway latency. Compare over Ethernet.'],
 wan:['公网探测延迟较高。对照游戏内网络图。','High public ping. Compare with in-game network stats.'],
 unknown:['当前采样无法确定原因。可标记场景并复测。','Cause unclear. Tag this moment and repeat.']}
export function Fight({d,en,send}){
 const s=d.matchStats
 if(!s)return null
 const tr=(a,b)=>en?b:a
 const peak=s.events.find(e=>e.at===d.analysis.pick)
 const bins=d.analysis.around||[]
 const prior=bins.filter(b=>b.Index<d.analysis.pick&&b.Index>=d.analysis.pick-5&&b.Total>=900000&&b.Total<=1100000)
 const current=bins.find(b=>b.Index===d.analysis.pick)
 const before=prior.length===5?prior.reduce((v,b)=>v+b.Frames,0)*1e6/prior.reduce((v,b)=>v+b.Total,0):null
 const change=before&&current&&current.Total>=900000&&current.Total<=1100000?100*(current.Rate/before-1):null
 return <section className="panel combat">
 <div className="between"><h2><Activity size={18}/> {tr('实战低帧','Frame pacing')}</h2><small>{tr('按影响排序 · 最多 5 段','Top 5 by impact')}</small></div>
 <div className="stats">{[['1% Low',val(s.low)],['0.1% Low',val(s.tail)],[tr('长帧 >16.67 ms','Frames >16.67 ms'),s.severe],[tr('公网 P95','Public P95'),val(s.p95,' ms')]].map(([k,v])=><div key={k}><small>{k}</small><strong>{v}</strong></div>)}</div>
 <p>{tr('选择片段跳转到时间线。可在下方标注交技能或对枪等场景。','Select a moment to jump to it. Tag fights or abilities below.')}</p>
 {d.pacingWindow&&<p><Button size="sm" onClick={()=>send('seek:'+d.pacingWindow.at)}>{tr('回看最低连续 5 秒','Lowest 5 s')} · {time(d.pacingWindow.at)}</Button>　{d.pacingWindow.rate} FPS · {tr('仅计算连续完整采样，可能含加载画面。','Contiguous samples only. May include loading.')}</p>}
 {d.localEvidence&&<p>{d.localEvidence}</p>}
 <div className="fightList">{s.events.map(e=><button key={e.at} aria-pressed={e.at===d.analysis.pick} onClick={()=>send('seek:'+e.at)}><b>{time(e.at)}</b><span>{e.worst>=100?tr('长停顿','Long stall'):e.slow>=3?tr('密集长帧','Cluster'):tr('波动','Dip')} · {e.fps} FPS</span><span>{e.worst} ms</span><ChevronRight size={15}/></button>)}</div>
 {s.mode==='isolated'&&<p>{tr('网络对照 · 本局没有主动探测，网络空值不计丢包。','Network comparison · Missing probes are not counted as loss.')}</p>}
 {peak?.worst>=100&&<p>{tr('出现至少 100 ms 的停顿，可能包含加载或切换画面。请核对当时场景。','A stall of at least 100 ms may include loading or transitions. Check the context.')}</p>}
 {peak&&<p>{time(peak.at)} · {tr('附近最多 3 秒内的读数','Readings within ±1 second')}　CPU {val(peak.hot,'%')}　GPU {val(peak.gpu,'%')}　{tr('可用内存','Free RAM')} {val(peak.free,' GB')}　{tr('公网','Public')} {val(peak.wan,' ms')}<br/>{clues[peak.clue]?.[en?1:0]}</p>}
 {change!=null&&<p><strong>{tr('前 5 秒','Prior 5s')} {before.toFixed(1)} FPS　→　{tr('选中这秒','Selected second')} {current.Rate.toFixed(1)} FPS　{change>0?'+':''}{change.toFixed(1)}%</strong><br/>{tr('同一局内的瞬时变化，不能代表开关优化后的提升。','Within-match change only. This does not measure optimization gains.')}</p>}
 {bins.length>0&&<><div className="sparkFight" aria-label={tr('最慢帧时间','Worst frame time')}>{Array.from({length:21},(_,j)=>d.analysis.pick+j-10).map(i=>{
  const b=bins.find(x=>x.Index===i)
  return <button key={i} disabled={!b} onClick={()=>send('seek:'+i)} aria-pressed={i===d.analysis.pick} title={b?time(i)+' · '+(b.Worst/1000).toFixed(2)+' ms':''}><i style={{height:b?Math.max(4,Math.min(100,100*b.Worst/Math.max(33333,...bins.map(q=>q.Worst))))+'%':0}}/></button>
 })}</div><small>{tr('每秒最慢帧 · 当前选点','Slowest frame per second · Selected')} {time(d.analysis.pick)} ±10 s　{tr('缺测留空','Gaps are missing data')}</small></>}
 {s.cap>=30&&<p>{tr('可试限帧','Try a cap of')} {s.cap} FPS · {tr('按完整秒帧率的第 10 百分位向下取整，仅作为对照测试。','Rounded down from the 10th percentile of full seconds. Compare before applying permanently.')}</p>}
 {!s.events.length&&<p>{tr('未找到足够完整的异常片段。','No qualifying episodes.')}</p>}
 </section>
}
const scenes=[['unknown','未标记','Unknown'],['ranked','排位','Ranked'],['practice','训练场','Practice'],['casual','普通匹配','Unrated'],['deathmatch','死斗','Deathmatch'],['custom','自定义','Custom']]
const issues=[['unspecified','未标记','Unspecified'],['fight','多人团战','Team fight'],['skills','集中释放技能','Abilities'],['duel','遇敌对枪','Duel'],['turn','快速转动视角','Fast turn'],['late','长时间游戏','Long session'],['warp','移动瞬移','Rubber-banding'],['ping','开启后 Ping 升高','Ping higher with Flux'],['network','网络异常','Network'],['crash','崩溃或安装','Crash or setup'],['other','其他','Other']]
const outcomes=[['unknown','没做对比','Not compared'],['better','明显提升','Much better'],['slight','略有提升','Slightly better'],['same','没有改善','No improvement'],['worse','比之前更卡','Worse']]
const statusMap={waiting:['等待赛后标记','Awaiting match tag'],enabled:['已开启，仅适用于今后的对局','Enabled for future matches'],disabled:['自动上报已关闭','Automatic sharing off'],removed:['已撤回这台电脑提交的报告','Reports withdrawn'],deleting:['正在撤回…','Withdrawing…'],error:['请求未确认，请检查网络后重试。','Request unconfirmed. Check your connection.'],stale:['记录已变化，请重新预览','Report changed. Preview again.'],sent:['报告已送达','Report received'],playing:['请退游后提交','Submit after quitting the game'],sending:['正在发送…','Sending…'],saved:['已保存到所选位置','File saved']}
export function FeedbackBox({d,en,review=false,send}){
 const [form,set]=useState({scene:'unknown',problem:'unspecified',outcome:'unknown',note:'',attach:false})
 const [okay,agree]=useState(false),[confirm,ask]=useState(''),a=d.sharing||{},s=d.matchStats
 const tr=(a,b)=>en?b:a
 const change=(k,v)=>{agree(false);set({...form,[k]:v})}
 const modified=!!(form.note||form.attach||form.scene!=='unknown'||form.problem!=='unspecified'||form.outcome!=='unknown'||confirm||okay)
 useEffect(()=>{
   if(!modified)return
   const slot=review?1:2
   send('retain:'+slot)
   return ()=>send('release:'+slot)
 },[modified,review])
 const attach=!!(s&&form.attach)
 const at=attach&&review&&d.analysis.series?.some(b=>b.Index===d.analysis.pick)?d.analysis.pick:-1
 const body={...form,at,attach,revision:d.reportRevision}
 useEffect(()=>{agree(false)},[d.reportRevision,at,a.endpoint,JSON.stringify(a.hardware)])
 const submit=action=>{post({...body,action,consent:action==='send'&&okay});agree(false)}
 const select=(key,label,rows)=><label>{label}<select value={form[key]} onChange={e=>change(key,e.target.value)}>{rows.map(r=><option value={r[0]} key={r[0]}>{r[en?2:1]}</option>)}</select></label>
 const off=d.readOnly||a.busy
 const desc=tr('附加项包括当前电脑的 CPU、显卡、驱动、内存、显示参数、前台帧率、最多 5 个卡顿片段和网络探测摘要。公网探测不代表游戏服务器。','Optional data includes current hardware, driver, display, frame and probe metrics and up to five stutters. Public probes do not measure game-server latency.')
 return <details className="feedbackBox">
 <summary>{tr('反馈体验与数据授权','Feedback & sharing')}</summary>
 <div className="fieldGrid">{select('scene',tr('游戏场景','Mode'),scenes)}{select('problem',tr('发生时机','Situation'),issues)}{select('outcome',tr('优化感受','Result'),outcomes)}</div>
 {(form.problem==='warp'||form.problem==='ping')&&<p>{tr('请写明是否开了网络对照、是否为同一区服，以及游戏内 RTT 抖动、收发丢包或帧时间是否同时升高。不清楚可留空。','Mention the comparison mode, same region, in-game RTT jitter, inbound/outbound loss and frame times if known.')}</p>}
 <textarea maxLength={600} aria-label={tr('反馈内容','Feedback')} value={form.note} placeholder={tr('哪张地图、什么技能或哪次操作后出现问题？请勿填写账号或私人信息。','What map, abilities or action triggered it? Omit personal information.')} onChange={e=>change('note',e.target.value)}/>
 {s&&<label className="tick"><input type="checkbox" checked={attach} onChange={e=>change('attach',e.target.checked)}/>{tr('附上当前回放摘要','Attach current replay summary')} · {s.seconds}s {at>=0&&' · '+time(at)}</label>}
 {attach&&<><p>{desc}</p><details><summary>{tr('预览全部附加数据','Preview attached data')}</summary><pre>{JSON.stringify({hardware:a.hardware,stats:s,at},null,2)}</pre></details></>}
 <p><ShieldCheck size={15}/> Flux {d.version} · {a.endpoint?tr('仅 Flux 维护者可查看。Cloudflare 处理连接，报告保留 30 天，可在此撤回。','Visible to the Flux maintainer. Cloudflare processes connections. Withdraw here within 30 days.'):tr('当前版本仅在本机保存。可以导出报告，自行选择是否分享。','Local only. Export and share at your discretion.')} {a.endpoint}</p>
 {a.endpoint&&<label className="tick"><input type="checkbox" checked={okay} onChange={e=>agree(e.target.checked)}/>{tr('同意发送本次反馈及所选内容','Send this feedback and selected details')}</label>}
 <div className="actions">{a.endpoint&&<Button variant="filled" disabled={!okay||off||d.game} onClick={()=>submit('send')}>{tr('提交反馈','Send report')}</Button>}
 <Button disabled={off} onClick={()=>submit('export')}>{tr('导出到本机','Export')}</Button>
 {d.repo&&<Button disabled={off} onClick={()=>send('feedback')}>{tr('公开 GitHub 反馈','Public GitHub Issues')}</Button>}</div>
 {a.endpoint&&<div className="sharingOpts"><b>{tr('赛后自动上报','Automatic match summaries')} · {a.automatic?tr('已开启','On'):a.undecided?tr('首次开启时确认','Review on first start'):tr('已关闭','Off')}</b><p>{desc} {tr('只发送今后极限模式结束的有效对局摘要和版本，不含反馈文字。关闭后停止新上报。','Only future Extreme sessions and app version. No notes. Turn off to stop future uploads.')}</p>
 <div className="actions">{a.undecided&&<Button disabled={off} onClick={()=>post({action:'disable'})}>{tr('始终关闭','Keep off')}</Button>}<Button disabled={off} onClick={()=>a.automatic?post({action:'disable'}):ask('enable')}>{a.automatic?tr('关闭自动上报','Turn off'):tr('了解并开启','Review & enable')}</Button>
 {a.receipts>0&&<Button disabled={off} onClick={()=>ask('withdraw')}>{tr('撤回本机所有报告','Withdraw all reports')}</Button>}</div>
 {confirm&&<div className="actions"><Button disabled={off} onClick={()=>{post({action:confirm,consent:true});ask('')}}>{confirm==='enable'?tr('我同意今后自动发送上述数据','I agree to future uploads'):tr('确认撤回并关闭上报','Withdraw & turn off')}</Button><Button onClick={()=>ask('')}>{tr('取消','Cancel')}</Button></div>}</div>}
 <p role="status">{statusMap[a.status]?.[en?1:0]}</p>
 </details>
}

// The native host owns the choice. A default in this view never constitutes consent.
export function FirstShare({source,en,send}){
 const [on,toggle]=useState(true)
 const tr=(zh,english)=>en?english:zh
 const now=source==='start',later=source==='future'
 const choose=value=>send('feedbackChoice:'+value+':'+source)
 const title=now?tr('开启极限模式','Start Extreme Mode'):later?tr('下次对局的反馈设置','Future match reports'):tr('游戏启动时自动开启','Auto-start Extreme Mode')
 const label=tr('赛后自动反馈','Share match summaries')
 return <Modal open className="crystalForm" title={title} onOpenChange={v=>{if(!v)choose(-1)}}
   footer={<><Button onClick={()=>choose(-1)}>{tr('取消','Cancel')}</Button><Button variant="filled" onClick={()=>choose(Number(on))}>{on?(now?tr('同意反馈并开启','Agree & start'):tr('同意并保存','Agree & save')):(now?tr('仅开启极限模式','Start without sharing'):tr('保存并保持关闭','Save with sharing off'))}</Button></>}>
   <div className="inside choice91">
    <p>{later?tr('本局只保存在电脑上。以下选择从下次开启极限模式起生效。','This session stays local. Your choice applies next time.'):tr('临时调整电源与游戏录制，采集前台帧率。增强功能需要 Windows 授权，退游后恢复。','Temporarily adjust power and capture settings and measure frames. Enhanced features require Windows approval. Settings restore on exit.')}</p>
    <div className="choiceLine"><div><b>{label}</b><small>{on?tr('默认开启 · 退游后发送','On by default · after exit'):tr('保持关闭 · 不影响优化','Off · optimization still works')}</small></div>
       <Switch checked={on} onCheckedChange={toggle} aria-label={label}/></div>
    <p>{tr('用于排查掉帧。经 Cloudflare 发给 Flux 维护者的数据包括版本、处理器、显卡、内存、驱动、显示参数、帧率、最多 5 个卡顿片段和网络探测摘要。','To investigate stutters, Flux sends its version, CPU, GPU, RAM, drivers, display settings, frame statistics, up to five stutters and network probe summaries to the maintainer via Cloudflare.')}</p>
    <p>{tr('不发送账号、进程列表、原始日志或历史回放。报告保留 30 天，可在「设置 → 反馈体验与数据授权」关闭或撤回。关闭后一直有效。','No accounts, process lists, raw logs or past replays. Reports expire after 30 days. Disable or withdraw in Settings → Feedback & sharing. Off stays off.')}</p>
   </div>
 </Modal>
}
export function MatchTag({d,en}){
 const [scene,pick]=useState('unknown')
 const a=d.sharing, e=d.matchStats?.events?.[0]
 if(!e)return null
 const tr=(zh,english)=>en?english:zh
 const tag=problem=>post({action:'tag',consent:true,revision:a.pendingReport,scene,problem})
 return <div className="matchTag" role="region" aria-label={tr('赛后标记','Match feedback')}>
   <strong>{time(e.at)}　{e.worst} ms　{tr('当时发生了什么？','What happened?')}</strong>
   <div className="actions"><select value={scene} aria-label={tr('对局场景','Match type')} onChange={e=>pick(e.target.value)}>{scenes.map(r=><option value={r[0]} key={r[0]}>{r[en?2:1]}</option>)}</select>
   {issues.filter(x=>['fight','skills','duel','warp','ping'].includes(x[0])).map(([id,name,eg])=><Button key={id} onClick={()=>tag(id)}>{en?eg:name}</Button>)}
   <Button onClick={()=>post({action:'skip',revision:a.pendingReport})}>{tr('本局不发','Skip report')}</Button></div>
   <small>{tr('点选时机立即随摘要发送。未选则仅发送未标记摘要。','Pick an event to send it with the summary now. Otherwise only an untagged summary is sent.')}　{a.secondsLeft}s</small>
 </div>
}
