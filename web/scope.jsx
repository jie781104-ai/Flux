import React,{useState,useLayoutEffect,useRef,useMemo} from 'react'
import {Button} from 'glisse'
import {Activity,Radio,ArrowDownUp,Cpu,ChevronRight,Pause,Play,Expand,Shrink} from 'lucide-react'
import {remaining,ok,stats,gapLimit,inkProgress,sample} from './timeline.mjs'
// Only animated plot pixels are coalesced. Sampling, labels, gestures and the dock
// are independent of the plot paint budget. Inactive windows paint once per reading.
let lastInteraction=performance.now()
const interact=()=>{lastInteraction=performance.now()}
for(const event of ['pointermove','pointerdown','keydown','wheel','focus'])
 window.addEventListener(event,interact,{passive:true})
const colors=['var(--wave)','var(--sea)','var(--iris)']
const txt=(v,p=0)=>ok(v)?v.toFixed(p):'—'
const clip=(x,l,h)=>Math.max(l,Math.min(h,x))
function spec(type,en=false){
 switch(type){
 case 'net':return {title:en?'Network Latency':'网络延迟',icon:Radio,keys:['net','lan','alt'],names:en?['Public','Gateway','Backup']:['公网','网关','备用'],unit:'ms',sub:en?'Per-Sec Jitter':'逐秒抖动',bar:'delta'}
 case 'flow':return {title:en?'Live Throughput':'实时流量',icon:ArrowDownUp,keys:['down','up'],names:en?['Down','Up']:['下载','上传'],unit:'Mbps',sub:en?'Per-Sec Upload':'逐秒上传',bar:'up'}
 case 'frame':return {title:en?'Game FPS':'游戏帧率',icon:Activity,keys:['fps'],names:en?['Foreground FPS']:['前台帧率'],unit:'FPS',sub:en?'Slowest Frame':'最慢帧',bar:'worst'}
 case 'time':return {title:en?'Frame Time':'帧时间',icon:Activity,keys:['ms','Average'],names:en?['Slowest','Average']:['最慢','平均'],unit:'ms',sub:en?'Long Frames':'长帧数',bar:'Severe'}
 default:return {title:en?'Hardware Load':'硬件负载',icon:Cpu,keys:['cpu','gpu','hot'],names:en?['CPU','GPU 3D','Hot Core']:['CPU','GPU 3D','最忙核心'],unit:'%',sub:en?'Core Heatmap':'核心热力图'}
 }
}
const css=(node,key)=>getComputedStyle(node).getPropertyValue(key).trim()
function fitCanvas(canvas,h){
 const w=canvas.clientWidth,dpr=Math.min(2,devicePixelRatio),c=canvas.getContext('2d')
 if(canvas.width!==Math.round(w*dpr)||canvas.height!==Math.round(h*dpr)){
   canvas.width=Math.round(w*dpr);canvas.height=Math.round(h*dpr)
 }
 c.setTransform(canvas.width/w,0,0,canvas.height/h,0,0);return {w,c}
}
const ink=(color,a)=>color+Math.round(255*clip(a,0,1)).toString(16).padStart(2,'0')
function draw(canvas,{type,series,summary,span,theme,big,mark,mask,review,en}){
 const config=spec(type,en),{keys,bar}=config
 const h=canvas.clientHeight
 if(canvas.clientWidth<90||h<40)return
 const grid=fitCanvas(canvas,h)
 const w=grid.w
 const output=grid.c
 function layer(key,ratio){
  const node=canvas[key]??=document.createElement('canvas')
  const W=Math.round(w*ratio),H=Math.round(h*ratio)
  if(node.width!==W||node.height!==H){node.width=W;node.height=H}
  const ctx=node.getContext('2d')
  ctx.setTransform(W/w,0,0,H/h,0,0);ctx.clearRect(0,0,w,h)
  return ctx
 }
 const axes=layer('axes',canvas.width/w),inkLayer=layer('traces',Math.min(3,canvas.width/w*1.6))
 let c=axes
 const a=32,b=w-52,width=b-a,y0=14,y1=h-(big?106:83),height=y1-y0
 span=Math.max(1,span)
 const pos=r=>a+width*(1-r.age/span)
 const palette=['--wave','--sea','--iris'].map(k=>css(canvas,k)),text=css(canvas,'--numbers')
 const p=palette[0],isCore=type==='cpu',maximum=Math.max(.01,...series.flatMap(r=>keys.map((key,i)=>mask[i]?r[key]||0:0)))
 const step=10**Math.floor(Math.log10(maximum))
 const max=isCore?100:Math.ceil(maximum*1.13/step*4)/4*step
 const y=v=>y1-clip(v/max,0,1)*height
 function path(x1,y1,x2,y2,color,weight=1,dash=[]){
   c.beginPath();c.moveTo(x1,y1);c.lineTo(x2,y2);c.strokeStyle=color;c.lineWidth=weight;c.setLineDash(dash);c.stroke()
 }
 function label(s,x,yy,align='left',color=text,strong=false){
   c.font=(strong?'600 ':'')+'10.5px "Segoe UI", "Microsoft YaHei UI", sans-serif'
   c.textAlign=align;c.fillStyle=color;c.fillText(s,x,yy)
 }
 function dot(x,y,r,col){c.fillStyle=col;c.beginPath();c.arc(x,y,r,0,2*Math.PI);c.fill()}
 function rounded(x,y,w,h,r,col){
   c.fillStyle=col;c.beginPath();c.roundRect(x,y,w,h,r);c.fill()
 }
 const levels=big?5:4
 for(let k=0;k<=levels;k++){
   const yy=y(k*max/levels)
   path(a,yy,b,yy,ink(text,.21),.75,k?[2,3]:[])
 }
 const steps=width<300?3:5
 for(let k=0;k<=steps*4;k++){
   const x=a+width*k/(steps*4)
   if(k%4===0){
    path(x,y0,x,y1,ink(text,.13),.7)
    const offset=Math.round(span*(1-k/(steps*4)))
    const time=review?(series[0]?.Index+series[0]?.age||span)+1-offset+'s':!offset?'0s':'−'+offset+'s'
    label(time,x,h-3,'center')
   }else path(x,y1,x,y1+3,ink(text,.32),.75)
 }
 const main=keys[0],bins=big?32:22
 function scaleMarks(limit){
 for(let k=0;k<=levels;k++){
   const v=k*limit/levels
   label(limit<1?txt(v,2):Number(v.toFixed(limit<10?1:0)),a-7,y1-height*k/levels+3,'right')
 }
 const dist=Array(bins).fill(0)
 for(let r of series)if(ok(r[main]))dist[Math.min(bins-1,Math.floor(r[main]/limit*bins))]++
 const maxBin=Math.max(1,...dist)
 for(let i=0;i<bins;i++){
   const dy=height/bins,ratio=dist[i]/maxBin
   rounded(b+10,y1-(i+1)*dy,1.4+ratio*37,Math.max(1,dy-1.2),1,ink(p,.13+Math.sqrt(ratio)*.68))
 }
 if(ok(summary.p95)&&summary.n>=2){
  const line=y1-summary.p95*height/limit
  path(a,line,b+8,line,ink(text,.68),.9,[5,4])
  rounded(b+8,line-7,30,14,5,p)
  label('P95',b+23,line+3.5,'center',theme.startsWith('dark')?'#071425':'#ffffff',true)
 }
 }
 label(en?'Dist.':'分布',b+11,y1+13)
 c=inkLayer
 const band=[]
 for(let j=0;j<series.length;j++){
   const r=series[j],batch=[]
   for(let i=j;i>=0&&j-i<7;i--){
     if(!ok(series[i][main])||i<j&&series[i].age-series[i+1].age>=gapLimit)break
     batch.push(series[i][main])
   }
   if(batch.length>1)band.push({x:pos(r),...stats(batch),index:j})
 }
 for(let j=1;j<band.length;j++){
   const x=band[j-1],z=band[j]
   if(z.index-x.index!==1)continue
   c.beginPath();c.moveTo(x.x,y(x.min));c.lineTo(x.x,y(x.max));c.lineTo(z.x,y(z.max));c.lineTo(z.x,y(z.min));c.closePath()
   c.fillStyle=ink(p,.115);c.fill()
   path(x.x,y(x.max),z.x,y(z.max),ink(p,.29),.85)
   path(x.x,y(x.min),z.x,y(z.min),ink(p,.24),.85)
   path(x.x,y(x.mean),z.x,y(z.mean),ink(p,.65),1,[2,3])
 }
 function curve(items,col,idx){
   if(!items.length)return
   const path=new Path2D()
   path.moveTo(...items[0])
   for(let j=1;j<items.length;j++){
     const [u,v]=items[j-1],[x,yy]=items[j],delta=(x-u)*.23
     path.bezierCurveTo(u+delta,v,x-delta,yy,x,yy)
   }
   if(!idx){
     const fill=new Path2D(path)
     fill.lineTo(items.at(-1)[0],y1);fill.lineTo(items[0][0],y1);fill.closePath()
     const gradient=c.createLinearGradient(0,y0,0,y1)
     gradient.addColorStop(0,ink(col,.32));gradient.addColorStop(1,ink(col,.01))
     c.fillStyle=gradient;c.fill(fill)
   }
   c.setLineDash(idx===2?[4,3]:[]);c.strokeStyle=ink(col,idx===2?.82:1)
   c.lineJoin='round';c.lineWidth=idx===0?2.15:1.45;c.stroke(path)
   if(items.length===1)dot(...items[0],2,col)
 }
 for(let i=keys.length-1;i>=0;i--){
   if(!mask[i])continue
   let run=[],prev
   const key=keys[i],col=palette[i]
   for(const r of series){
    if(!ok(r[key])||prev&&prev.age-r.age>=gapLimit){curve(run,col,i);run=[]}
    if(ok(r[key]))run.push([pos(r),y(r[key])])
    prev=r
   }
   curve(run,col,i)
 }
 const peak=summary.n>3?series.find(r=>r[main]===summary.max):null
 const base=y1+24,bottom=h-21,barH=bottom-base,columns=Math.max(1,...series.map(r=>r.cores?.length||0))
 const st=bar?stats(series.map(r=>r[bar])):null
 const bw=width/span
 c=axes
 label(config.sub,a,base-7,'left',text,true)
 label(isCore?(columns>1?columns+(en?' threads':' 线程'):(en?'Waiting':'等待读数')):((en?'Peak ':'峰值 ')+txt(st.max,type==='flow'||type==='frame'?2:0)+(type==='flow'?' Mbps':type==='time'?(en?' f':' 帧'):' ms')),b,base-7,'right')
 c=inkLayer
 c.save();c.beginPath();c.rect(a-1,base,width+2,barH);c.clip()
 for(const r of series){
   const x=pos(r)
   if(isCore){
    const dy=barH/columns
    r.cores?.forEach((v,j)=>{
      if(!ok(v))return
      const f=v/100
      c.fillStyle=ink(f>.91?palette[2]:p,.065+.935*Math.pow(f,.78))
      c.fillRect(x-bw*.47,base+dy*j,bw*.94,Math.max(.7,dy-.54))
    })
   }else{
    const v=r[bar]
    if(ok(v)){
     const ySpan=1.2+(barH-1.2)*v/(st.max||1)
     rounded(x-bw*.36,bottom-ySpan,Math.max(.8,bw*.72),ySpan,1.3,ink(v>st.p95?palette[2]:p,.78))
    }
    if(type==='net'&&r.net===-1)path(x,base,x,bottom,'#ef8834',1.7)
   }
 }
 c.restore()
 c=axes
 if(isCore){
   for(let i=0;i<6;i++)rounded(b+12,base+i*barH/6,24,barH/6-.9,1,ink(p,1-.17*i))
 }else if(st.n){
   path(a,bottom,b,bottom,ink(text,.17),.8)
   label(en?'Mean':'均值',b+10,base+10);label(txt(st.mean,type==='flow'?2:1),b+10,bottom,'left',text,true)
 }
 c=inkLayer
 if(mark){
  const x=pos(mark)
  path(x,y0,x,bottom,ink(text,.75),1.2,[3,2])
  keys.forEach((k,i)=>{if(mask[i]&&ok(mark[k])){dot(x,y(mark[k]),5,'#ffffff');dot(x,y(mark[k]),3.5,palette[i])}})
 }
 const last=series.at(-1),prev=series.at(-2)
 function present(lag,visibleSpan,limit){
   const dx=width*lag/visibleSpan,sx=span/visibleSpan
   output.clearRect(0,0,w,h)
   output.drawImage(axes.canvas,0,0,w,h)
   c=output
   scaleMarks(limit)
   const sy=max/limit
   const slide=(top,depth,zoom)=>{
     c.save()
     c.beginPath();c.rect(a-1,top,width+2,depth);c.clip()
     c.drawImage(inkLayer.canvas,dx+b*(1-sx),y1*(1-zoom),w*sx,h*zoom)
     c.restore()
   }
   if(sy===1)slide(0,h,1)
   else{
     slide(0,y1+3,sy)
     slide(base,barH,1)
   }
   if(peak){
     const x=b-(peak.age-lag)*width/visibleSpan,yy=y1-summary.max*height/limit
     if(x>=a&&x<=b){
       dot(x,yy,4.1,p);dot(x,yy,2.2,'#ffffff')
       label(txt(summary.max,config.unit==='Mbps'?2:0),clip(x,a+14,b-14),yy-8,'center',p,true)
     }
   }
   if(!review&&Math.abs(visibleSpan-span)>.01){
     c.clearRect(0,h-15,b+6,15)
     for(let i=0;i<=steps;i++){
       const t=visibleSpan*(1-i/steps)
       label(t?'−'+t.toFixed(1)+'s':'0s',a+i*width/steps,h-3,'center')
     }
   }
   if(!last)return
   for(let i=keys.length-1;i>=0;i--){
     const key=keys[i],col=palette[i]
     if(!mask[i]||!ok(last[key]))continue
     let head=y(last[key])
     if(lag>0){
       if(!prev||prev.age>=gapLimit||prev.age<=0||lag>prev.age||!ok(prev[key]))continue
       head=y(prev[key])+(head-y(prev[key]))*inkProgress(1-lag/prev.age)
     }
     head=y1+(head-y1)*sy
     dot(b,head,i?4.6:6.8,ink(col,.2));dot(b,head,i?2.6:3.45,col);dot(b,head,1.25,'#ffffff')
   }
 }
 present.limit=max;present.minimum=maximum*1.06
 return present
}
function Scope({type,series,span,cursor,move,lock,toggle,big=false,theme,review=false,d,go,open,lang='zh'}){
 const en=lang==='en'
 const ref=useRef(null),{title,icon:Icon,keys,names,unit,bar}=spec(type,en)
 const [mask,setMask]=useState([true,true,true])
 const [size,setSize]=useState(0)
 const summary=useMemo(()=>stats(series.map(r=>r[keys[0]])),[series,type])
 const mark=cursor==null?null:series.reduce((a,r)=>!a||Math.abs(r.age-cursor)<Math.abs(a.age-cursor)?r:a,null)
 const nearest=mark&&Math.abs(mark.age-cursor)<1.55?mark:null
 const now=nearest||(cursor==null?series.at(-1):null)||{},num=unit==='Mbps'?2:0
 useLayoutEffect(()=>{
    let w=ref.current.clientWidth,h=ref.current.clientHeight
    const obs=new ResizeObserver(()=>{const el=ref.current;if(el&&(el.clientWidth!==w||el.clientHeight!==h)){w=el.clientWidth;h=el.clientHeight;setSize(n=>n+1)}})
    obs.observe(ref.current);return ()=>obs.disconnect()
 },[])
 const windowRef=useRef({span,lag:0}), current=useRef()
 useLayoutEffect(()=>{
   const canvas=ref.current, frame=draw(canvas,{type,series,summary,span,theme,big,mark:nearest,mask,review,en})
   if(!frame)return
   const motion=matchMedia('(prefers-reduced-motion: reduce)')
   const live=d.hostActive!==false&&!(review||lock||d.reviewing||cursor!=null||d.game&&!document.hasFocus())
   const clock=d.timeline, old=windowRef.current
   const previousLimit=old.type===type?clip(old.limit,frame.minimum,frame.limit*1.95):frame.limit
   const start=performance.now(),prior=old.span, covered=!!document.querySelector('dialog[open]:not([data-active=false])')
   let raf=0,onscreen=true,painted=-Infinity
   // Skip redundant compositing under the two frequently opened modal sheets.
   // The host keeps collecting every sample, and dismissal redraws the latest data.
   function tick(time){
     raf=0
     if(time>start+1&&document.querySelector('dialog.fastPanel[open][data-active=true]'))return
     const active=live&&document.hasFocus()&&onscreen&&!document.hidden&&!motion.matches&&!covered
     const t=active?clip((time-start)/570,0,1):1
     const lag=active?remaining(clock,time):0
     const shown=span+(prior-span)*(1-t*t*(3-2*t))
     const limit=frame.limit+(previousLimit-frame.limit)*(1-t*t*(3-2*t))
     if(active&&lag>0&&time-lastInteraction>8000&&time-painted<15.5&&prior===span){
       raf=requestAnimationFrame(tick)
       return
     }
     painted=time
     windowRef.current={span:shown,lag,type,limit}
     frame(lag,shown,limit)
     if(active&&(lag>.0002||t<1&&(prior!==span||previousLimit!==frame.limit)))raf=requestAnimationFrame(tick)
   }
   current.current=()=>{cancelAnimationFrame(raf);tick(performance.now())}
   current.current()
   const observer=new IntersectionObserver(([entry])=>{
     if(onscreen!==entry.isIntersecting){onscreen=entry.isIntersecting;current.current()}
   })
   observer.observe(canvas)
   return ()=>{observer.disconnect();cancelAnimationFrame(raf)}
 },[type,series,summary,span,theme,big,nearest,cursor==null,mask,size,lock,d.reviewing,d.timeline,d.game,d.hostActive,review,en])
 const seek=e=>{
   const rect=ref.current.getBoundingClientRect(), {span:range,lag}=windowRef.current
   const scale=rect.width/ref.current.clientWidth
   const offset=clip(1-((e.clientX-rect.x)/scale-32)/(ref.current.clientWidth-84),0,1)
   return clip(lag+offset*range,0,span)
 }
 const metrics=[[en?'Mean':'均值',summary.mean],['P50',summary.p50],['P95',summary.p95],['P99',summary.p99],[en?'Peak':'峰值',summary.max]]
 const target=en?(type==='net'?'Network Details':type==='frame'?'Frame Replay':type==='flow'?'App Traffic':'Device Details'):(type==='net'?'网络详情':type==='frame'?'帧率回放':type==='flow'?'应用排行':'设备详情')
 const jump=e=>type==='net'?(d.page===1?open('probe',e):go(1)):type==='frame'?go(3):open(type==='flow'?'ranking':'device',e)
 return <section className={'plotCard scope'+(big?' big':'')} style={{borderRadius:28}}>
   <div className="between"><h3><Icon/>{title}</h3><div className="actions"><span className="scopeNote">{nearest?nearest.t:cursor!=null?(en?'No sample':'该时刻无采样'):type==='net'?d.quietMatch&&!review?(en?'Network comparison · probes off':'网络对照 · 探测暂停'):d.node===4?(en?'Probes paused':'探测暂停'):'ICMP · '+d.targets[d.node]:review?(en?'Per-sec replay':'逐秒回放'):summary.n+(en?' samples':' 个有效样本')}</span>
    {!review&&<button className="jump" title={target} aria-label={target} onClick={jump}><ChevronRight size={17}/></button>}</div></div>
   <div className="measure"><div><strong>{txt(now[keys[0]],num)}</strong> {unit}</div>
   <div className="quantiles">{metrics.map(([name,n],i)=><div key={name}><small>{name}</small><b>{txt(n,num||(!i?1:0))}</b></div>)}</div></div>
    <div className="traces">{keys.map((k,i)=><button key={k} style={{'--trace':colors[i]}} onClick={()=>{if(i)setMask(mask.map((v,j)=>i===j?!v:v))}} aria-pressed={mask[i]} title={i?(en?'Toggle ':'切换显示')+names[i]:(en?'Primary curve':'主曲线')}><i/>{names[i]} <b>{txt(now[k],num)}</b></button>)}
    {type==='net'&&<span>{cursor!=null?'Δ '+txt(now.delta):(en?'Jitter ':'抖动 ')+txt(d.ping?d.summary.Jitter:-1,1)} ms</span>}
    {type==='frame'&&<span>{review?'1% Low '+d.analysis.score[1]+' FPS':d.frameInfo}</span>}</div>
   <canvas ref={ref} title={review||lock||d.reviewing?undefined:(en?"Live values with ~1s curve buffer. Click to freeze raw samples.":"数值实时更新，曲线缓冲约 1 秒。单击可定格原始采样。")} className="scopePlot" tabIndex={0} aria-label={title+(en?', hover to inspect, click to lock, Left/Right step, Esc unlock':'，移动查看，单击锁定，左右键逐秒查看，Esc 解除')}
    onPointerMove={e=>{if(!lock)move(seek(e))}} onPointerLeave={()=>{if(!lock)move(null)}} onClick={e=>toggle(seek(e))}
    onKeyDown={e=>{if(e.key==='Escape'&&lock)toggle(null)
      if(e.key==='ArrowLeft'||e.key==='ArrowRight'){e.preventDefault();move(clip((cursor||0)+(e.key==='ArrowLeft'?1:-1),0,span))}
      if(e.key==='Enter')toggle(cursor??0)}}/>
   {big&&<div className="scopeFoot">{nearest?nearest.t+'　'+keys.map((k,i)=>names[i]+' '+txt(now[k],num)+unit).join('　')+(bar?'　'+spec(type,en).sub+' '+txt(now[bar],2):''):(en?'Shaded band shows 7-sample min/max range; dotted trace is rolling mean. Right histogram shows distribution.':'阴影带为近 7 个连续样本的极值范围，点线为滚动均值。右侧为主曲线分布。')}</div>}
 </section>
}
export function Graphs({d,net=false,go,open,theme,lang='zh',children}){
 const en=lang==='en'
 const [cursor,setCursor]=useState(null),[held,setHeld]=useState(null),[big,setBig]=useState(false)
 const data=held||d
 const series=useMemo(()=>data.rows.map(sample),[data.rows])
 const seconds=Math.ceil(series[0]?.age||0)
 const span=Math.min(data.reviewing?300:data.period,Math.max(10,Math.ceil(seconds/10)*10))
 const toggle=at=>{setHeld(held?null:d);setCursor(held?null:at)}
 const props={series,span,cursor,move:setCursor,lock:!!held,toggle,big,d:data,theme,go,open,lang}
 useLayoutEffect(()=>{setHeld(null);setCursor(null)},[d.period,d.node,d.reviewing,net])
 useLayoutEffect(()=>{setBig(false)},[net])
 const frame=series.some(r=>r.fps>0)
 return <>
 <div className="sectionHead"><h2>{held?(en?'Frozen Analysis':'定格分析'):d.reviewing?(en?'Sample Replay':'采样回看'):net?(en?'Link Telemetry':'链路监测'):(en?'Live Telemetry':'实时监测')}</h2><div className="scopetools">
   <Button size="sm" icon={held?<Play/>:<Pause/>} onClick={()=>toggle(cursor??0)}>{held?(en?'Resume Live':'恢复实时'):(en?'Freeze':'定格')}</Button>
   <Button size="sm" icon={big?<Shrink/>:<Expand/>} onClick={()=>setBig(!big)}>{big?(en?'Side by Side':'并排显示'):(en?'Expand':'展开分析')}</Button>
   {children}
 </div></div>
 <div className={'duo dense'+(big?' stacked':'')}>
  <Scope {...props} type={net?'flow':frame?'frame':'cpu'}/>
  <Scope {...props} type="net"/>
  {big&&frame&&!net&&<Scope {...props} type="cpu"/>}
  {big&&!net&&<Scope {...props} type="flow"/>}
 </div>
 </>
}
export function Playback({d,theme,send,lang='zh'}){
 const en=lang==='en'
 const a=d.analysis,span=Math.max(0,a.count-1)
 const [hover,move]=useState(null)
 const series=useMemo(()=>(a.series||[]).map(r=>({...r,t:en?'Sec '+(r.Index+1):'第 '+(r.Index+1)+' 秒',fps:r.Rate,worst:r.Worst/1000,ms:r.Worst/1000,age:span-(r.Index-a.left)})),[a,span,en])
 const cursor=hover??(a.pick>=a.left&&a.pick<a.left+a.count?span-(a.pick-a.left):null)
 const chosen=cursor==null?null:series.find(r=>r.age===Math.round(cursor))
 const shared={d,theme,series,span,review:true,cursor,move,lock:false,lang,toggle:t=>{if(t!=null)send('seek:'+Math.round(a.left+span-t))}}
 const tracks=[[en?'Hot Core':'最忙核心','Hot','%'],[en?'Game 3D':'游戏 3D','Gpu','%'],[en?'Public RTT':'公网延迟','Net','ms'],[en?'NIC Upload':'网卡上传','Up','Mbps'],['> 16.67 ms','Severe',en?'f':'帧']]
 return <div className="replayScope">
  <div className="duo dense"><Scope type="frame" {...shared}/><Scope type="time" {...shared}/></div>
  <div className="panel"><div className="between"><h3><Activity/>{en?'Per-Second Correlation':'逐秒关联'}</h3><small>{chosen?.t||(en?'Hover to inspect, click to pin':'移动查值，单击固定')}</small></div>
   {tracks.map(([label,k,u])=>{
      const max=u==='%'?100:Math.max(.01,...series.map(r=>r[k]))
      return <div className="heatRow" key={k}>
       <span>{label}</span>
       <div onPointerLeave={()=>move(null)}>{Array.from({length:a.count},(_,i)=>{
        const r=series.find(x=>x.Index===a.left+i)
        const value=r?.[k]
        return <button key={i} title={(en?'Sec ':'第 ')+(a.left+i+1)+(en?' · ':' 秒 · ')+txt(value,1)+' '+u}
          aria-pressed={r!=null&&chosen===r} disabled={!r} onClick={()=>shared.toggle(span-i)} onPointerEnter={()=>move(span-i)}
          style={{'--level':ok(value)?(.09+.91*value/max)*100+'%':'0%'}}/>
       })}</div><span>{txt(chosen?.[k],k==='Up'?2:0)} {u}</span>
      </div>
   })}
   <p>{en?'Each row scales independently; deeper fill indicates higher load or latency. Empty cells indicate no sample.':'各行独立着色，颜色越深代表该项数值越高。无样本时留空。'}</p><p>{a.finding}</p><p>{a.conclusion}</p>
  </div>
 </div>
}
