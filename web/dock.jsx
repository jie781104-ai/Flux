import {useLayoutEffect,useRef} from 'react'
import {Glass} from 'glisse'

// Two damped surfaces: the leading edge follows the pointer, the back keeps
// its momentum. The lens and its contents share one continuous outline.
const clamp=(v,min,max)=>Math.max(min,Math.min(max,v))
const step=84, start=46, end=start+3*step, width=344, height=68
const at=i=>start+i*step
const spring=(v,goal,k,b,dt)=>{
 v.speed+=((goal-v.x)*k-v.speed*b)*dt
 v.x+=v.speed*dt
}
function outline(x,y,w,h,dir,neck){
 const half=w/2, r=h/2
 const l=r*(1-dir*.17),a=r*(1+dir*.17)
 const left=x-half+l,right=x+half-a
 const mid=(left+right)*.5, ly=y+neck*1.2, ry=y-neck*.95
 const s=.55228, waist=r*(1-neck*.39),tangent=(right-left)*.222
 return [
  'M',left,ly-l,
  'C',left+(mid-left)*.34,ly-l,mid-tangent,y-waist,mid,y-waist,
  'C',mid+tangent,y-waist,right-(right-mid)*.34,ry-a,right,ry-a,
  'C',right+s*a,ry-a,right+a,ry-a*s,right+a,ry,
  'C',right+a,ry+a*s,right+a*s,ry+a,right,ry+a,
  'C',right-(right-mid)*.55,ry+a,mid+tangent,y+waist,mid,y+waist,
  'C',mid-tangent,y+waist,left+(mid-left)*.55,ly+l,left,ly+l,
  'C',left-l*s,ly+l,left-l,ly+l*s,left-l,ly,
  'C',left-l,ly-l*s,left-l*s,ly-l,left,ly-l,'Z'
 ].map(n=>typeof n==='number'?+n.toFixed(2):n).join(' ')
}
export function Dock({tabs,page,go,lang='zh'}){
 const el=useRef(),control=useRef(),state=useRef()
 state.current={go,page}
 useLayoutEffect(()=>{
  const host=el.current, glass=host.querySelector('.membrane'), edge=host.querySelector('#outline'),
        row=host.querySelector('.dockRow'),clone=host.querySelector('.copyRow'),light=host.querySelector('#sheen'),
        lens=host.querySelector('.refract'),marks=[...row.children]
  const reduced=matchMedia('(prefers-reduced-motion: reduce)')
  const ball=x=>({x,speed:0})
  let target=at(state.current.page),head=ball(target),tail=ball(target),lift=ball(0),lean=ball(0),up=0
  let pointer=null,frame=0,last=0,initial=0,grab=0,dragged=false,hoverIndex=-1
  function paint(){
   const delta=clamp(head.x-tail.x,-81,81), dir=Math.tanh(delta/39),pull=Math.abs(delta)
   const held=clamp(lift.x,-.34,1.18)
   const x=head.x-delta*.46, y=height/2+lean.x-3.5*held
   // On release, exchange horizontal stretch for height before settling.
   const bounce=pointer===null?Math.max(0,-held):0
   const w=81+19*held+pull*1.05-9*bounce,h=57+17*held-pull*.085+33*bounce
   const d=outline(x,y,w,h,dir,clamp((pull-5)/77,0,.94))
   edge.setAttribute('d',d)
   row.style.clipPath='path(evenodd, "M0 0H344V68H0Z '+d+'")'
   lens.style.clipPath='path("'+d+'")'
   for(let i=0;i<4;i++){
     const distance=at(i)-x
     const factor=Math.exp(-Math.pow(distance/44,2))
     const zoom='translate('+(distance*factor*.066*held)+'px,'+((y-34)*factor*.46)+'px) scale('+(1+factor*(.03+held*.175))+')'
     clone.children[i].style.transform=zoom
     for(const node of marks[i].children)node.style.transform=zoom
   }
   light.setAttribute('cx',String(.28+.24*dir))
   glass.style.setProperty('--raise',Math.max(0,held).toFixed(3))
   const index=clamp(Math.round((head.x-start)/step),0,3)
   if(index!==hoverIndex){
     hoverIndex=index
     marks.forEach((b,i)=>b.toggleAttribute('data-candidate',i===index))
   }
  }
  function tick(now){
   frame=0
   let dt=clamp((now-last)/1000,0,.05);last=now
   const press=pointer!==null?1:0
   while(dt>0){
    const sub=Math.min(.004,dt);dt-=sub
    spring(head,target,press?3400:920,press?96:29,sub)
    spring(tail,target,press?315:515,press?27:19,sub)
    spring(lift,press,press?790:650,press?31:16,sub)
    spring(lean,up,590,23,sub)
   }
   const calm=(b,to)=>Math.abs(b.x-to)<.018&&Math.abs(b.speed)<.20
   if(reduced.matches||calm(head,target)&&calm(tail,target)&&calm(lean,up)&&calm(lift,press)){
    head=ball(target);tail=ball(target);lean=ball(up);lift=ball(press)
   }else frame=requestAnimationFrame(tick)
   paint()
  }
  function wake(){if(!frame){last=performance.now();frame=requestAnimationFrame(tick)}}
  const local=e=>{const r=host.getBoundingClientRect();return [(e.clientX-r.left)*width/r.width,(e.clientY-r.top)*height/r.height]}
  function down(e){
   if(e.button!==0||pointer!==null||!e.isPrimary)return
   const [x]=local(e)
   pointer=e.pointerId;host.setPointerCapture(pointer);initial=x;dragged=false
   const nearest=clamp(Math.round((x-start)/step),0,3)
   target=at(nearest);grab=x-target
   host.dataset.drag='';wake()
  }
  function move(e){
   if(pointer!==e.pointerId)return
   const [x,y]=local(e)
   if(!dragged&&Math.abs(x-initial)<3)return
   dragged=true
   const free=x-grab, limited=clamp(free,start,end)
   target=limited+19*Math.tanh((free-limited)/37)
   up=9*Math.tanh((y-height/2)/27);wake()
  }
  function finish(e,cancel=false){
   if(pointer===null||e&&e.pointerId!==pointer)return
   if(!cancel)move(e)
   const next=cancel?state.current.page:clamp(Math.round((target-start)/step),0,3)
   const id=pointer;pointer=null;up=0;target=at(next)
   if(host.hasPointerCapture(id))host.releasePointerCapture(id)
   delete host.dataset.drag
   if(!cancel){
    if(!reduced.matches){lift.speed-=4;tail.speed=clamp(tail.speed,-710,710)}
    state.current.go(next)
   }
   wake()
  }
  const cancel=e=>finish(e,true),blur=()=>finish(null,true)
  control.current=i=>{if(pointer===null){target=at(i);wake()}}
  host.addEventListener('pointerdown',down);host.addEventListener('pointermove',move)
  host.addEventListener('pointerup',finish);host.addEventListener('pointercancel',cancel)
  host.addEventListener('lostpointercapture',cancel);window.addEventListener('blur',blur)
  paint()
  return ()=>{cancelAnimationFrame(frame);host.removeEventListener('pointerdown',down);host.removeEventListener('pointermove',move)
   host.removeEventListener('pointerup',finish);host.removeEventListener('pointercancel',cancel)
   host.removeEventListener('lostpointercapture',cancel);window.removeEventListener('blur',blur)}
 },[])
 useLayoutEffect(()=>control.current(page),[page])
 function keys(e,i){
  const to={ArrowRight:(i+1)%4,ArrowLeft:(i+3)%4,Home:0,End:3}[e.key]
  if(to!==undefined){e.preventDefault();el.current.querySelectorAll('[role=tab]')[to].focus();go(to)}
 }
 return <div role="tablist" aria-label={lang==='en'?'Main Tabs':'主界面'} className="liquidDock" ref={el}>
   <Glass className="dockRail" style={{borderRadius:40}} aria-hidden="true"/>
   <div className="dockRow">{tabs.map(({label,icon},i)=>
    <button role="tab" aria-selected={i===page} tabIndex={i===page?0:-1} key={i} onClick={e=>{if(!e.detail)go(i)}} onKeyDown={e=>keys(e,i)}>{icon}<span>{label}</span></button>)}</div>
   <div className="membrane" aria-hidden="true">
    <div className="refract"><div className="copyRow">{tabs.map(({label,icon},i)=>
      <div key={i}>{icon}<span>{label}</span></div>)}</div></div>
    <svg viewBox="0 0 344 68" className="rim">
     <defs>
      <path id="outline"/>
      <linearGradient id="waveGlass" x2=".2" y2="1">
       <stop stopColor="white" stopOpacity=".39"/><stop offset=".24" stopColor="#93c7ff" stopOpacity=".05"/>
       <stop offset=".62" stopColor="#b1dbfc" stopOpacity=".015"/><stop offset=".91" stopColor="#b1eaff" stopOpacity=".18"/>
       <stop offset="1" stopColor="white" stopOpacity=".76"/>
      </linearGradient>
      <linearGradient id="meniscus" x1=".18" y1="0" x2=".77" y2="1">
       <stop stopColor="white"/><stop offset=".13" stopColor="white" stopOpacity=".86"/><stop offset=".34" stopColor="#c2d9ff" stopOpacity=".3"/>
       <stop offset=".56" stopColor="#fcfaff" stopOpacity=".34"/><stop offset=".81" stopColor="white"/><stop offset="1" stopColor="white" stopOpacity=".49"/>
      </linearGradient>
      <radialGradient id="sheen" cy="0" r=".39"><stop stopColor="white" stopOpacity=".93"/><stop offset=".6" stopColor="white" stopOpacity=".14"/><stop offset="1" stopColor="white" stopOpacity="0"/></radialGradient>
      <clipPath id="innerLens"><use href="#outline"/></clipPath>
     </defs>
     <g clipPath="url(#innerLens)">
      <use href="#outline" fill="url(#waveGlass)"/>
      <use href="#outline" fill="none" stroke="url(#meniscus)" strokeWidth="11" opacity=".45" style={{filter:'blur(1.7px)'}}/>
      <use href="#outline" fill="url(#sheen)" stroke="#295188" strokeWidth="4" strokeOpacity=".24" transform="translate(0 2)" style={{filter:'blur(1.5px)'}}/>
     </g>
     <use href="#outline" fill="none" stroke="url(#meniscus)" strokeWidth="1.6"/>
    </svg>
   </div>
 </div>
}
