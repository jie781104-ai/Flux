import {memo,useEffect,useLayoutEffect,useRef,useState} from 'react'
import {Button} from 'glisse'
import {Ellipsis,X} from 'lucide-react'

const reduced=()=>matchMedia('(prefers-reduced-motion: reduce)').matches
const ease='cubic-bezier(.21,.74,.21,1)'

// Let the browser composite the moving surface. The backdrop stays put, so
// it only has to sample the underlying page in the panel's final position.
function enter(node,source,menu=false){
 if(reduced())return
 const from=source||node.getBoundingClientRect()
 const dest=node.getBoundingClientRect()
 const x=from.left+from.width/2-dest.left-dest.width/2
 const y=from.top+from.height/2-dest.top-dest.height/2
 const sx=Math.max(.12,from.width/dest.width),sy=Math.max(.10,from.height/dest.height)
 const travel=(a,w,h)=>'translate3d('+x*a+'px,'+y*a+'px,0) scale('+w+','+h+')'
 return node.animate([
  {transform:travel(1,sx,sy),opacity:.17,easing:'cubic-bezier(.19,.76,.24,1)'},
  {transform:travel(-.009,menu?1.04:1.016,menu?1.058:1.024),opacity:1,offset:.68,easing:'ease-in-out'},
  {transform:travel(.003,.996,.993),opacity:1,offset:.86,easing:'ease-out'},
  {transform:'none',opacity:1}
 ],{duration:menu?310:365})
}

// The two frequently used panels have a stable layout. Prepare their controls
// one at a time during idle time. Hidden trees are inert and skip data updates.
export const FastPanel=memo(function FastPanel({active,source,name,title,en,footer,children,onDismiss}){
 const ref=useRef(),body=useRef(),surface=useRef(),dismiss=useRef()
 dismiss.current=onDismiss
 const [ready,prepare]=useState(false)
 useEffect(()=>{
   if(ready||active)return
   let idle
   const timer=setTimeout(()=>{
     idle=requestIdleCallback(()=>prepare(true))
   },name==='focus'?550:1050)
   return ()=>{clearTimeout(timer);if(idle)cancelIdleCallback(idle)}
 },[ready,active,name])
 useLayoutEffect(()=>{
   const el=ref.current
   if(!el)return
   if(active){
     if(!ready)prepare(true)
     if(!el.open)el.showModal()
     body.current.scrollTop=0
     const animation=enter(surface.current,source.current)
     return ()=>animation?.cancel()
   }
   if(el.open){
     if(reduced()){el.close();return}
     const animation=surface.current.animate([{opacity:1,transform:'none'},{opacity:0,transform:'translate3d(0,5px,0) scale(.945)'}],{duration:155,easing:ease})
     animation.onfinish=()=>{if(el.open)el.close()}
     return ()=>{animation.onfinish=null;animation.cancel()}
   }
 },[active])
 if(!ready&&!active)return null
 return <dialog ref={ref} className="fastPanel" data-name={name} data-active={active} aria-labelledby={'title-'+name}
    onCancel={e=>{e.preventDefault();dismiss.current()}} onClose={()=>{if(active&&!ref.current?.open)dismiss.current()}}
    onClick={e=>{if(e.target===ref.current)dismiss.current()}}>
   <div ref={surface} className="quickCard" inert={!active}>
    <header><b id={'title-'+name}>{title}</b><button className="closeQuick" aria-label={en?'Close':'关闭'} onClick={onDismiss}><X size={17}/></button></header>
    <div ref={body} className="quickBody"><div className="inside">{children}</div></div>
    {footer&&<footer>{footer}</footer>}
   </div>
 </dialog>
},(prev,next)=>!next.active&&!prev.active&&prev.en===next.en)

// Menu rows keep their final size while the whole layer travels from the dot.
export function QuickMenu({items,'aria-label':label}){
 const [open,setOpen]=useState(false)
 const [leaving,setLeaving]=useState(false)
 const group=useRef(),list=useRef(),button=useRef(),last=useRef(false)
 function hide(restore=false){
   setLeaving(!reduced());setOpen(false)
   if(restore)button.current.focus({preventScroll:true})
 }
 function show(fromEnd=false){last.current=fromEnd;setLeaving(false);setOpen(true)}
 useLayoutEffect(()=>{
   if(!leaving)return
   const el=list.current
   const a=el.animate([{transform:'none',opacity:1},{transform:'translate3d(5px,-7px,0) scale(.9,.84)',opacity:0}],
     {duration:145,easing:ease,fill:'forwards'})
   a.onfinish=()=>setLeaving(false)
   return ()=>{a.onfinish=null;a.cancel()}
 },[leaving])
 const options=()=>Array.from(list.current.querySelectorAll('button:not(:disabled)'))
 useLayoutEffect(()=>{
   if(!open)return
   const animation=enter(list.current,button.current.getBoundingClientRect(),true)
   options().at(last.current?-1:0)?.focus({preventScroll:true})
   const outside=e=>{if(!group.current.contains(e.target))hide()}
   const key=e=>{
     if(e.key==='Escape'){hide(true);e.preventDefault();e.stopPropagation();return}
     if(e.key==='Tab'){hide();return}
     if(!['Home','End','ArrowDown','ArrowUp'].includes(e.key))return
     e.preventDefault();e.stopPropagation()
     const all=options(),i=all.indexOf(document.activeElement)
     const j=e.key==='Home'?0:e.key==='End'?all.length-1:(i+all.length+(e.key==='ArrowUp'?-1:1))%all.length
     all[j]?.focus({preventScroll:true})
   }
   addEventListener('pointerdown',outside,true)
   addEventListener('focusin',outside,true)
   addEventListener('keydown',key,true)
   return ()=>{
     animation?.cancel()
     removeEventListener('pointerdown',outside,true)
     removeEventListener('focusin',outside,true)
     removeEventListener('keydown',key,true)
   }
 },[open])
 return <div ref={group} className="quickMenu">
  <Button ref={button} size="lg" icon={<Ellipsis/>} aria-label={label} aria-haspopup="menu" aria-expanded={open}
   onClick={()=>open?hide():show()}
   onKeyDown={e=>{if(e.key==='ArrowDown'||e.key==='ArrowUp'){e.preventDefault();show(e.key==='ArrowUp')}}}/>
  {(open||leaving)&&<div ref={list} role="menu" className="fastList" inert={!open} aria-label={label}>
   {items.map((item,i)=>item==='separator'?<hr key={i}/>:<button key={i} role="menuitem" tabIndex={-1}
     disabled={item.disabled} onClick={()=>{hide(true);item.onSelect()}}>{item.icon}{item.label}</button>)}
  </div>}
 </div>
}
