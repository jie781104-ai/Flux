import {Activity} from 'lucide-react'

export function Loss({d,lang='zh'}){
 const en=lang==='en'
 const lanes=en?['Gateway','Public','Backup']:['网关','公网','备用']
 return <div className="panel">
   <div className="between"><h3><Activity/>{en?'Probe History':'探测记录'}</h3><small>{d.ping?d.loss:(en?'No probes':'暂无探测')}</small></div>
   {['lan','net','alt'].map((key,j)=>{
     const a=d.rows.filter(r=>r[key]>=-1),lost=a.filter(r=>r[key]===-1).length
     return <div className="strip" key={j}><span>{lanes[j]}</span>
       <div>{d.rows.map((r,i)=><i key={i} className={r[key]===-1?'miss':r[key]<0?'none':''} title={r.t+'   '+(r[key]===-1?(en?'No reply':'未响应'):fmt(r[key])+' ms')}/>)}</div><small>{lost} / {a.length}</small></div>})}
   <p>{en?'Amber bars indicate probe timeouts; grey indicates no sample. Missed / total probes are shown on the right.':'橙色表示探测未响应，灰色表示无数据。右侧为未响应次数与探测总数。'}</p><p>{d.lossDetail}</p>
   <p>{d.lossAdvice}</p>
 </div>
}

export const fmt=(n,p=0)=>Number.isFinite(n)&&n>=0?n.toFixed(p):'—'
