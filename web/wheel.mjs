// One deliberate step per group. WheelEvent deltas are OS/browser events, not hardware notches.
export function readStep(step,dy){
 if(!Number.isFinite(dy)||dy===0)return step
 const dir=Math.sign(dy)
 if(!step)return {dir,count:1,reversed:false}
 return {dir:step.dir,count:step.count+1,reversed:step.reversed||dir!==step.dir}
}
