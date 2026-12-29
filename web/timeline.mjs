// A trailing viewport, in monotonic seconds. Only x coordinates and the
// rendering boundary move. Hover, quantiles and exports never read a pixel.
export const gapLimit=2.45
export function nextWindow(prev,clockMs,arrival){
 if(!Number.isFinite(clockMs))return null
 if(prev?.stamp===clockMs)return prev
 const step=(clockMs-(prev?.stamp??clockMs))/1000
 const steady=step>0&&step<gapLimit&&arrival-prev.arrival<gapLimit*1000
 const duration=steady?Math.max(.54,Math.min(1.45,.76*prev.duration+.24*step)):1
 // The previous viewport never advances past its newest known sample.
 const delay=steady?Math.min(step+remaining(prev,arrival),duration*1.25):0
 return {stamp:clockMs,arrival,duration,delay}
}
export function remaining(window,now){
 if(!window)return 0
 const t=Math.max(0,(now-window.arrival)/(window.duration*1000))
 return window.delay*Math.max(0,1-t)
}
export function stats(data){
 const a=data.filter(ok).sort((a,b)=>a-b),n=a.length
 const q=t=>n?a[Math.ceil(t*n)-1]:null
 return {min:a[0],mean:n?a.reduce((s,v)=>s+v,0)/n:null,p50:q(.5),p95:q(.95),p99:q(.99),max:q(1),n}
}
export const ok=x=>typeof x==='number'&&x>=0&&Number.isFinite(x)
export function sample(row,i,rows){
 const prev=rows[i-1],gap=prev?.age-row.age
 const delta=ok(row.net)&&ok(prev?.net)&&gap>0&&gap<gapLimit?Math.abs(row.net-prev.net):-1
 return {...row,delta}
}
// The moving ink tip follows the same cubic as curve(). It has no numeric
// label. Hide the tip over gaps, even if the next sample is already present.
export function inkProgress(ratio){
 let a=0,b=1
 for(let i=0;i<12;i++){
   const t=(a+b)/2,u=1-t
   if(3*.23*u*u*t+3*.77*u*t*t+t*t*t<ratio)a=t
   else b=t
 }
 const t=(a+b)/2
 return t*t*(3-2*t)
}
