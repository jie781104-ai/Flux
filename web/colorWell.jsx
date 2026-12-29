import {useState,useRef,useLayoutEffect} from 'react'
// One precomputed spring for a single composited sheet. No per-frame JS writes.
const spring=Array.from({length:55},(_,i)=>{
 const t=i/54
 const scale=(w,f)=>1-Math.exp(-w*t)*(Math.cos(f*t)+w/f*Math.sin(f*t))
 const x=i===54?1:.12+.88*scale(7,10)
 const y=i===54?1:.67+.33*scale(6,14)+.30*Math.sin(2*Math.PI*t)*Math.exp(-4*t)
 const dy=i===54?0:(scale(7.6,8.6)-1)*62
 return {transform:'translate3d(0,'+dy+'px,0) scale('+x+','+y+')',opacity:Math.min(1,t*6+.1)}
})
import {Palette,palettes} from './optics'

// Keep the tray attached to the button, including at the minimum window width.
export function ColorWell({tone,select,en}) {
 const root=useRef(),key=useRef(),tray=useRef(),motion=useRef()
 const [state,setState]=useState('shut')
 const open=state==='open'
 const name=palettes.find(p=>p[0]===tone)[en?2:1]
 const title=en?'Glass color · '+name+' · 7 colors':'玻璃底色 · '+name+' · 7 种颜色'
 const close=()=>setState(matchMedia('(prefers-reduced-motion: reduce)').matches?'shut':'leaving')
 useLayoutEffect(()=>{
   const placement=()=>{
     const box=key.current.getBoundingClientRect(),x=box.left+box.width/2
     const half=tray.current.offsetWidth/2
     const delta=Math.min(innerWidth-half-12,Math.max(half+12,x))-x
     tray.current.style.setProperty('--shift',delta+'px')
   }
   placement()
   addEventListener('resize',placement)
   return ()=>removeEventListener('resize',placement)
 },[])
 useLayoutEffect(()=>{
   if(state==='shut'){motion.current?.cancel();motion.current=null;return}
   if(!matchMedia('(prefers-reduced-motion: reduce)').matches){
     const a=motion.current??=tray.current.querySelector('.trayLens').animate(spring,{duration:490,fill:'both'})
     a.onfinish=open?null:()=>setState('shut')
     a.playbackRate=open?1:-1.9
     a.play()
   }
   if(!open)return
   const outside=e=>{if(!root.current.contains(e.target))close()}
   const keys=e=>{
     if(e.key==='Escape'){
       e.preventDefault();e.stopPropagation();close();key.current.focus({preventScroll:true})
     }else if(['ArrowLeft','ArrowRight','ArrowDown','ArrowUp','Home','End'].includes(e.key)){
       const buttons=Array.from(tray.current.querySelectorAll('button'))
       const i=buttons.indexOf(document.activeElement)
       const j=i<0?buttons.findIndex(b=>b.matches('[aria-pressed=true]')):
         e.key==='Home'?0:e.key==='End'?6:(i+(['ArrowRight','ArrowDown'].includes(e.key)?1:6))%7
       buttons[j].focus({preventScroll:true});e.preventDefault();e.stopPropagation()
     }else if(e.ctrlKey&&/^[1-4]$/.test(e.key))close()
   }
   addEventListener('pointerdown',outside,true)
   addEventListener('focusin',outside,true)
   addEventListener('keydown',keys,true)
   return ()=>{
     if(motion.current)motion.current.onfinish=null
     removeEventListener('pointerdown',outside,true)
     removeEventListener('focusin',outside,true)
     removeEventListener('keydown',keys,true)
   }
 },[state])
 useLayoutEffect(()=>{
   if(state!=='leaving')return
   const id=setTimeout(()=>setState('shut'),310)
   return ()=>clearTimeout(id)
 },[state])
 return <div className="colorWell" data-state={state} ref={root}>
  <button type="button" ref={key} className="colorKey" aria-label={en?'Glass color':'玻璃底色'}
    aria-expanded={open} aria-controls={open?'colorTray':undefined} title={title}
    onClick={()=>open?close():setState('open')}><span key={tone}/></button>
  <div className="colorTray" id="colorTray" ref={tray} inert={!open}>
    <div className="trayLens"><Palette tone={tone} select={select} en={en}/></div>
  </div>
 </div>
}
