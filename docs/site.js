'use strict'
const $=selector=>document.querySelector(selector)
const repo='jie781104-ai/Flux' // populated only for an approved publication
if(!repo){
 for(const a of document.querySelectorAll('.download,.checksum')){
  a.removeAttribute('href')
  a.setAttribute('aria-disabled','true')
  a.style.opacity='.65'
  a.style.cursor='default'
  const title=a.querySelector('span')||a
  title.textContent='尚未发布'
  title.dataset.en='Coming soon'
 }
}else{
 $('.checksum').href='https://github.com/'+repo+'/releases/latest/download/SHA256SUMS.txt'
 for(const a of document.querySelectorAll('.download'))a.href='https://github.com/'+repo+'/releases/latest/download/Flux-Setup.exe'
 for(const [id,suffix] of [['#feedbackLink','issues/new/choose'],['#releasesLink','releases']]){
   $(id).hidden=false;$(id).href='https://github.com/'+repo+'/'+suffix
 }
}
let en=false
const copy=Array.from(document.querySelectorAll('[data-en]')).map(el=>[el,el.textContent,el.dataset.en])
function setLanguage(v){
 en=v
 document.documentElement.lang=en?'en':'zh-CN'
 document.title=en?'Flux · Game Performance Center':'Flux · 游戏性能中心'
 for(const [el,zh,english] of copy)el.textContent=en?english:zh
 for(const img of document.querySelectorAll('[data-shot]'))img.src='media/'+(en?'en':'zh')+'-'+img.dataset.shot
 try{localStorage.setItem('flux.web.language',en?'en':'zh')}catch{}
 read()
}
$('#language').onclick=()=>setLanguage(!en)
function show(v){
 $('#compare').value=v
 $('.compare').style.setProperty('--pos',v+'%')
}
$('#compare').oninput=e=>show(e.target.value)
$('#day').onclick=()=>show(100)
$('#night').onclick=()=>show(0)
const colors=['#0a67e9','#ce551a'], bottom=[110,230], scale=[100,Math.max(1,...samples.map(x=>x[1]))]
const x=i=>i*600/(samples.length-1),y=(v,k)=>bottom[k]-v*94/scale[k]
const series=colors.map((color,k)=>{
 let old=false,d=''
 samples.forEach((r,i)=>{
   if(r[k]<0||r[k]==null){old=false;return}
   d+=(old?'L':'M')+x(i)+' '+y(r[k],k);old=true
 })
 return '<path d="'+d+'" stroke="'+color+'" fill="none" stroke-width="2.7" stroke-linecap="round" stroke-linejoin="round"/><circle id="point'+k+'" r="6" stroke="white" stroke-width="2" fill="'+color+'"/>'
})
$('#wave').innerHTML='<path d="M0 13H600M0 63H600M0 111H600M0 132H600M0 182H600M0 230H600" stroke="#dae4ee"/><path d="M0 2V240" id="cursor" stroke="#6d7584" stroke-dasharray="5 5" stroke-width="1.5"/>'+series.join('')
function read(){
 const i=Number($('#scrub').value)
 $('#cursor').setAttribute('transform','translate('+x(i)+',0)')
 for(let k=0;k<2;k++){
  const v=samples[i][k],good=v!=null&&v>=0
  $(k?'#net':'#cpu').textContent=good?v+(k?' ms':'%'):'—'
  const dot=$('#point'+k);dot.style.display=good?'':'none'
  dot.setAttribute('cx',x(i));dot.setAttribute('cy',y(v,k))
 }
 $('#second').textContent=(i-59)+' s'
 $('#scrub').setAttribute('aria-valuetext',$('.read').innerText)
}
$('#scrub').oninput=read
$('#template').onclick=()=>{
 const text=en?'Flux 10.2.0\nWindow mode and screen refresh rate\nSteps\nExpected result\nActual result\n':'Flux 10.2.0\n窗口模式和屏幕刷新率\n复现步骤\n预期效果\n实际效果\n'
 const a=document.createElement('a');a.href=URL.createObjectURL(new Blob(['\ufeff',text],{type:'text/plain;charset=utf-8'}));a.download='Flux-feedback.txt';a.click();setTimeout(()=>URL.revokeObjectURL(a.href),1000)
}
let choice
try{choice=localStorage.getItem('flux.web.language')}catch{}
setLanguage(choice?choice==='en':false)
