import {useEffect,useRef,memo} from 'react'
// Background geometry is independent of page layout. Paint at rest only on
// resize or palette change. Pointer tracking runs at most once per frame.
export const palettes=[
 ['orange','橙','Orange','#fa602d','#cb3d15','#953013','#ff6b36'],
 ['white','白','White','#ffffff','#e4e4e5','#414147','#e9e9ea'],
 ['black','黑蓝','Midnight','#27518e','#091932','#174c91','#102c59'],
 ['red','红','Red','#eb3946','#b80f26','#ad1d2a','#ed3545'],
 ['blue','蓝','Blue','#3487fb','#104dca','#0954bf','#237bf2'],
 ['green','绿','Green','#1d9a6b','#086142','#076044','#0f9062'],
 ['purple','紫','Purple','#975bed','#592cbf','#672bbb','#9150ee']
]
export function Palette({tone,select,en}){
 return <div className="tonePicker"><div className="between"><b>{en?'Glass color':'玻璃底色'}</b><small>{palettes.find(p=>p[0]===tone)[en?2:1]}</small></div>
 <div className="tints" role="group" aria-label={en?'Glass color':'玻璃底色'}>{palettes.map(p=><button key={p[0]} style={{'--chip':p[6]}} title={p[en?2:1]} aria-label={p[en?2:1]} aria-pressed={tone===p[0]} onClick={()=>select(p[0])}/>)}</div></div>
}
const fragment=`#version 300 es
precision highp float;
out vec4 frag;
uniform vec2 resolution,point;
uniform vec3 hue;
uniform float dark, mono, detail;
float shine(float x,float k){return exp2(-abs(x)*k);}
float bowl(vec2 p,vec2 c,vec2 r,float slope){
 vec2 q=(p-c);
 return (length(vec2(q.x+slope*q.y,q.y)/r)-1.)*min(r.x,r.y);
}
// The virtual room fills the viewport. Only the internal contours bend light.
float band(float x,float a,float b,float blur){
 return smoothstep(a-blur,a+blur,x)*(1.-smoothstep(b-blur,b+blur,x));
}
float room(vec2 p){
 float x=p.x+.045*(p.y-.4), y=p.y;
 float softness=.062;
 float l=.23+.19*cos(x*6.9-1.4)+.21*smoothstep(.12,.83,x);
 l+=.22*band(x,.05,.30,softness*1.6)*shine(y-.07,1.7);
 l-=.19*band(x,.31,.39,softness);
 l+=.23*band(x,.56,.74,softness*1.2);
 l+=.30*band(x,.81,1.06,softness);
 l-=.29*band(x,.858,.878,softness*.7);
 l+=.25*shine(x-.924,12.);
 float desk=smoothstep(.74-softness,.74+softness,y);
 l=mix(l,.34+.37*shine(y-.765,9.)+.21*shine(x-.85,5.)-.26*shine(x-.2,6.),desk);
 l-=.20*shine(y-.738,15.);
 l+=.17*shine(y-.776,17.);
 return clamp(l+.13*(1.-y),0.,1.);
}
void main(){
 vec2 px=vec2(gl_FragCoord.x,resolution.y-gl_FragCoord.y),p=px/resolution;
 vec2 v=(point-.5)*vec2(.069,.049);
 vec2 uv=p-v;
 float a=uv.y+.33*uv.x-.25+.09*cos(5.4*uv.x+v.y*9.);
 float b=uv.y-.94+.43*uv.x+.08*sin(5.6*uv.x+v.x*10.);
 float c=bowl(p+v*.7,vec2(.78,-.37),vec2(.47,.51),.31);
 float d=bowl(p+v*.61,vec2(.95,1.32),vec2(.61,.53),.43);
 float fold=min(min(abs(a),abs(b)),min(abs(c),abs(d)));
 float curl=shine(fold,18.);
 float illumination=room(p+.02*v+.031*curl);
 float lines=detail;
 float glow=shine(length((p-point)*vec2(.87,1.)),3.);
 float midnight=step(1.9,mono);
 float ambient=clamp(.12+.73*illumination+.12*glow,0.,1.);
 vec3 mineral=mix(hue,vec3(.93,.88,.85),.31);
 vec3 roomColor=mix(mineral*.32,vec3(1.,.982,.953),smoothstep(.03,1.06,ambient));
 vec3 surface=mix(mineral,vec3(1.),.23+ambient*.52);
 surface*=.79+.29*illumination;
 vec3 base=mix(roomColor,surface,.58);
 if(mono==1.)base=vec3(.57+.43*ambient);
 if(dark>.5)base=.036+(.12+.52*ambient)*mix(base*base,mineral*.35,.38);
 if(midnight>0.){
  vec3 sea=mix(vec3(.018,.031,.071),vec3(.035,.18,.397),pow(ambient,1.95));
  base=sea+vec3(.017,.11,.25)*shine(uv.x-uv.y*.46-.65,5.);
  base*=1.-dark*.15;
 }
 float sheen=.52+.48*sin(11.5*p.x+6.2*p.y+point.x*2.7);
 vec3 ice=mix(vec3(1.),vec3(.49,.81,1.),midnight);
 float m=midnight+dark*(1.-midnight);
 base+=ice*lines*(.05+.105*m)*curl;
 base+=ice*lines*(.09+.34*m)*shine(fold-.004,239.)*(.40+.60*sheen);
 base*=1.-lines*.093*shine(fold-.013,95.);
 base+=ice*lines*.069*shine(fold-.029,42.);
 base+=ice*.063*glow;
 frag=vec4(base,1.);
}`
export const Optics=memo(function Optics({tone,theme,lines}){
 const ref=useRef(),paint=useRef()
 useEffect(()=>{
  const el=ref.current,gl=el.getContext('webgl2',{alpha:false,depth:false,antialias:false,preserveDrawingBuffer:false})
  if(!gl)return
  const pr=gl.createProgram()
  function attach(type,source){
    const s=gl.createShader(type);gl.shaderSource(s,source);gl.compileShader(s)
    if(!gl.getShaderParameter(s,gl.COMPILE_STATUS))throw Error(gl.getShaderInfoLog(s))
    gl.attachShader(pr,s);gl.deleteShader(s)
  }
  try{
    attach(gl.VERTEX_SHADER,'#version 300 es\nvoid main(){gl_Position=vec4(vec2(gl_VertexID==1?3.:-1.,gl_VertexID==2?3.:-1.),0.,1.);}')
    attach(gl.FRAGMENT_SHADER,fragment)
    gl.linkProgram(pr);if(!gl.getProgramParameter(pr,gl.LINK_STATUS))throw Error(gl.getProgramInfoLog(pr))
  }catch(e){console.warn(e);return}
  gl.useProgram(pr)
  const loc=name=>gl.getUniformLocation(pr,name)
  const [at,size,hue,night,mono,detail]=['point','resolution','hue','dark','mono','detail'].map(loc)
  let raf=0,last=0,x=.45,y=.4,tx=x,ty=y,paused=false
  const reduce=matchMedia('(prefers-reduced-motion: reduce)')
  function draw(now){
    raf=0
    if(document.hidden)return
    if(!paused&&last&&now-last<14&&Math.abs(x-tx)+Math.abs(y-ty)>.0012){wake();return}
    let t=reduce.matches?1:1-Math.exp(-Math.min(48,now-last)/154);last=now
    x+=(tx-x)*t;y+=(ty-y)*t
    gl.uniform2f(at,x,y);gl.drawArrays(gl.TRIANGLES,0,3)
    if(el.style.opacity!=='1')el.style.opacity='1'
    if(!paused&&Math.abs(x-tx)+Math.abs(y-ty)>.0012)wake()
  }
  function wake(){if(!raf)raf=requestAnimationFrame(draw)}
  const resize=()=>{
   const ratio=Math.min(1,devicePixelRatio,Math.sqrt(1150000/(innerWidth*innerHeight)))
   const w=Math.round(innerWidth*ratio),h=Math.round(innerHeight*ratio)
   if(w!==el.width||h!==el.height){el.width=w;el.height=h;gl.viewport(0,0,w,h)}
   gl.uniform2f(size,w,h);wake()
  }
  paint.current=(tone,theme,lines)=>{
   gl.uniform1f(detail,lines?1:0)
   const color=palettes.find(p=>p[0]===tone)[6]
   gl.uniform3f(hue,...color.match(/\w\w/g).map(t=>parseInt(t,16)/255))
   gl.uniform1f(night,theme==='dark'?1:0);gl.uniform1f(mono,tone==='black'?2:tone==='white'?1:0);wake()
  }
  function follow(e){
    paused=!!e.target.closest?.('nav,dialog,.scopePlot,.mast .actions')
    if(paused||reduce.matches||e.buttons)return
    tx=e.clientX/innerWidth;ty=e.clientY/innerHeight;wake()
  }
  resize();addEventListener('resize',resize);addEventListener('pointermove',follow,{passive:true})
  document.addEventListener('visibilitychange',wake)
  return ()=>{cancelAnimationFrame(raf);removeEventListener('pointermove',follow);removeEventListener('resize',resize);document.removeEventListener('visibilitychange',wake);gl.deleteProgram(pr)}
 },[])
 useEffect(()=>paint.current?.(tone,theme,lines),[tone,theme,lines])
 return <canvas ref={ref} className="water" aria-hidden="true"/>
})
