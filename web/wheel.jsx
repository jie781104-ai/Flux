import {useState,useEffect,useRef} from 'react'
import {Button} from 'glisse'
import {Mouse} from 'lucide-react'
import {readStep} from './wheel.mjs'
export function WheelTest({en}){
 const area=useRef(null),pending=useRef(null),timer=useRef(null)
 const [steps,setSteps]=useState([]),[arrow,setArrow]=useState('')
 function cancel(){clearTimeout(timer.current);pending.current=null;setArrow('')}
 useEffect(()=>{
  const el=area.current
  function wheel(e){
   if(!document.hasFocus()||e.ctrlKey||!e.deltaY)return
   e.preventDefault()
   if(steps.length>=20)return
   clearTimeout(timer.current)
   pending.current=readStep(pending.current,e.deltaY)
   setArrow(e.deltaY<0?'↑':'↓')
   timer.current=setTimeout(()=>{
    const done=pending.current
    if(done)setSteps(rows=>rows.concat(done).slice(0,20))
    cancel()
   },420)
  }
  el.addEventListener('wheel',wheel,{passive:false})
  window.addEventListener('blur',cancel)
  return ()=>{clearTimeout(timer.current);window.removeEventListener('blur',cancel);el.removeEventListener('wheel',wheel)}
 },[steps.length])
 const reverse=steps.filter(s=>s.reversed).length,multi=steps.filter(s=>s.count>1&&!s.reversed).length
 return <section className="wheelTest">
  <p>{en?'Point here. Scroll one notch in one direction, then wait for the next dot. Repeat 20 times.':'指向下方区域，始终朝同一方向轻滚一格。每次等圆点亮起，再滚下一格，共 20 次。'}</p>
  <div className="wheelArea" ref={area}>
   <Mouse size={25}/><strong>{arrow||(steps.length===20?'✓':steps.length+' / 20')}</strong>
   <div className="wheelSteps">{Array.from({length:20},(_,i)=><i data-step={steps[i]?.reversed?'reverse':steps[i]?'done':''} key={i}/>)}</div>
  </div>
  <div className="between" aria-live="polite"><b>{en?'Reversals':'组内反向'}　{reverse}</b><b>{en?'Repeated':'同向多次'}　{multi}</b>
   <Button onClick={()=>{cancel();setSteps([])}}>{en?'Reset':'重测'}</Button></div>
  <p>{reverse?(en?'Mixed directions detected. Compare with a different mouse and check duplicate bindings.':'检测到单组内方向变化。请排查重复绑定，并换一只鼠标对照。'):(en?'Multiple events may be normal. This test cannot detect game-side corrections.':'同向多次可能来自系统滚动设置。这里无法判断游戏内的武器回切原因。')}</p>
  <small>{en?'420 ms per group. Try number keys for direct weapon slots. Only this area listens. No remapping, storage or upload.':'停顿 420 毫秒后分组。可用数字键直切武器对照。仅此区域接收滚动，不改键、不保存、不上传。'}</small>
 </section>
}
