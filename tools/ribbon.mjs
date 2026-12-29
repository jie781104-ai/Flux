// Generate the Flux wallpaper once at build time. Swept glass strip in studio lighting.
// All geometry and lighting live here. No image files or remote services are sampled.
import {writeFileSync} from 'node:fs'
import {deflateSync, crc32} from 'node:zlib'
const W=2880,H=1200,S=W/1440,N=W*H
const {sin,cos,exp,pow,abs,sqrt,min,max,PI}=Math
const mix=(a,b,t)=>a+(b-a)*t,clamp=t=>min(1,max(0,t))
const smooth=t=>clamp(t)**2*(3-2*clamp(t))
const dot=(a,b)=>a[0]*b[0]+a[1]*b[1]+a[2]*b[2]
const sub=(a,b)=>a.map((v,i)=>v-b[i])
const cross=([a,b,c],[x,y,z])=>[b*z-c*y,c*x-a*z,a*y-b*x]
const norm=a=>{let n=Math.hypot(...a)||1;return a.map(v=>v/n)}
const bell=(t,c,w)=>exp(-(((t-c)/w)**2))
const light=Buffer.alloc(N*4+H), dark=Buffer.alloc(N*4+H)
const depths=new Float32Array(N).fill(-1e6)
function chunk(name,body){
  const b=Buffer.alloc(12+body.length)
  b.writeUInt32BE(body.length);b.write(name,4);body.copy(b,8)
  b.writeUInt32BE(crc32(b.subarray(4,-4)),b.length-4);return b
}
function png(name,buf){
  const head=Buffer.alloc(13);head.writeUInt32BE(W);head.writeUInt32BE(H,4);head[8]=8;head[9]=6;
  writeFileSync('web/'+name+'.png',Buffer.concat([Buffer.from('89504e470d0a1a0a','hex'),chunk('IHDR',head),chunk('IDAT',deflateSync(buf)),chunk('IEND',Buffer.alloc(0))]))
}
// A continuous elliptical ribbon with a half-twist. Perspective in screen units.
function position(u,v){
  const a=u-0.26
  let x=1050+472*cos(a)+48*sin(2*a),y=212+172*sin(a)-161*cos(a)+66*sin(2*a+0.75),z=140*sin(2*a-.34)+83*cos(a)
  let r=137+44*cos(2*a+1.7), beta=1.46*a+.74*sin(2*a)+.82
  const w=r*cos(v),h=28*sin(v)
  const dx=w*cos(beta)-h*sin(beta),dz=h*cos(beta)+w*sin(beta)
  return [x+cos(a)*dx,y+sin(a)*dx,z+dz]
}
function vertex(u,v) {
  let p=position(u,v)
  let [nx,ny,nz]=norm(cross(sub(position(u+.0001,v),p),sub(position(u,v+.0001),p)))
  if(nz<0){nx=-nx;ny=-ny;nz=-nz}
  const x=2*nx*nz,y=2*ny*nz,z=2*nz*nz-1
  const e=1-nz, fres=e**3
  const t=sin(v)
  const s=.62*y+.22*x+.41*z+.29*sin(u*3+1.3)+.22*cos(2*v+1)
  const shade=clamp(.49+.23*sin(1.3+u*3+v*2)+.24*y+.08*z+.1*cos(5*v+u))
  const edge=bell(t,0,.22)
  const caustic=bell(s,-.49,.017)+.61*bell(s,-.366,.07)+.36*bell(s,.55,.13)+.6*bell(s,.71,.022)+.72*bell(abs(t),.08,.016)
  const reflect=clamp(.8*bell(s,-.59,.18)+caustic+.53*fres+.31*bell(y,.78,.22)+.65*bell(z,-.97,.045))
  let core=clamp(.08+shade*.76+.38*edge+.21*bell(s,-.19,.145)+.2*bell(z,-.79,.12))
  const rim=clamp(.82*caustic+fres*.55+.6*edge)
  const blue=clamp(.5+.35*sin(2*u+2*v)+.2*ny)
  let day=[mix(222,14,core),mix(243,87+47*blue,core),mix(255,229+26*blue,core)]
  let night=[mix(6,30,core),mix(24,104+46*blue,core**1.6),mix(64,255,core**1.4)]
  day=day.map((v,i)=>mix(v,255,reflect))
  night=night.map((v,i)=>mix(v,[192,234,255][i],clamp(.35*reflect+.56*rim)))
  const alpha=clamp(.45+.45*core+rim*.5+.12*reflect)
  return [p[0]*S,p[1]*S,p[2],...day,...night,255*alpha]
}
function face(a,b,c){
  const x0=max(0,Math.ceil(min(a[0],b[0],c[0]))),x1=min(W-1,Math.floor(max(a[0],b[0],c[0])))
  const y0=max(0,Math.ceil(min(a[1],b[1],c[1]))),y1=min(H-1,Math.floor(max(a[1],b[1],c[1])))
  let dx=b[0]-a[0],dy=b[1]-a[1],ex=c[0]-a[0],ey=c[1]-a[1],D=dx*ey-dy*ex
  if(!D)return
  for(let y=y0;y<=y1;y++)for(let x=x0;x<=x1;x++){
    let v=((x-a[0])*ey-(y-a[1])*ex)/D,w=((y-a[1])*dx-(x-a[0])*dy)/D,u=1-v-w
    if(u<-.00001||w<-.00001||v<-.00001)continue
    const i=W*y+x,k=i*4+y+1,z=a[2]*u+b[2]*v+c[2]*w
    if(z<depths[i])continue
    depths[i]=z
    for(let j=0;j<3;j++){
      light[k+j]=a[3+j]*u+b[3+j]*v+c[3+j]*w
      dark[k+j]=a[6+j]*u+b[6+j]*v+c[6+j]*w
    }
    light[k+3]=dark[k+3]=Math.round((a[9]*u+b[9]*v+c[9]*w)*smooth((x/S-435)/325)*smooth((565-y/S)/220))
  }
}
let previous
for(let i=0;i<=1100;i++){
  let row=[]
  for(let j=0;j<=512;j++){
    const p=vertex(i*PI/550,j*PI/256)
    row.push(p)
    if(i&&j){face(previous[j-1],previous[j],p);face(previous[j-1],row[j-1],p)}
  }
  previous=row
}
png('day',light);png('night',dark)
