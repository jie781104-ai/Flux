import fs from 'node:fs'
import path from 'node:path'
function parse(data,filename){
 let i=0
 function int(){const n=data.readInt32LE(i);i+=4;return n}
 function num(){const n=data.readDoubleLE(i);i+=8;return n}
 function str(){let count=0,scale=1,b;do{b=data.readUInt8(i++);count+=scale*(b&127);scale*=128;if(scale>2**35)throw Error()}while(b>=128)
 if(count>32768||i+count>data.length)throw Error(); const s=data.toString('utf8',i,i+count);i+=count;return s}
 const ver=str(),v2=ver==='FluxTrace2'
 if(!v2&&ver!=='FluxTrace1')throw Error()
 const mode=v2?str():'unknown',tail=v2?num():-1
 str();str()
 const low=num(),n=int()
 if(!n||n>86401||n<0)throw Error()
 let frames=0,total=0,worst=0,severe=0
 const bins=[],ping=[]
 for(let k=0;k<n;k++){
  const at=int(),f=int();int();const slow=int(),max=int(),us=Number(data.readBigInt64LE(i));i+=8;int();int()
  const hot=num(),gpu=num(),wan=num();num()
  const free=v2?num():-1,lan=v2?num():-1,temp=v2?num():-1,thermal=v2&&int()===1
  if(v2&&data.readUInt8(i++))ping.push(wan)
  if(us<=0||f<1||at<0||!Number.isFinite(wan))throw Error()
  frames+=f;total+=us;severe+=slow;worst=Math.max(worst,max/1000)
  if(us>=900000&&us<=1100000)bins.push({at,slow,fps:f*1e6/us,worst:max/1000,hot,gpu,wan,lan,free,temp,thermal})
 }
 const quant=(a,p)=>a.length?a.slice().sort((x,y)=>x-y)[Math.ceil(a.length*p)-1]:-1
 const base=bins.length>=10?quant(bins.map(b=>b.fps),.5):0
 const rank=b=>Math.min(b.slow,12)*3+Math.min(b.worst,60)*.32+Math.max(0,1-b.fps/Math.max(1,base))*40
 const events=[]
 for(const b of bins.filter(b=>b.slow||b.worst>=12&&b.fps<base*.78||b.fps<base*.65).sort((a,b)=>rank(b)-rank(a))){
  if(events.some(e=>Math.abs(e.at-b.at)<=10))continue
  const near=bins.filter(x=>Math.abs(b.at-x.at)<=1),max=k=>Math.max(...near.map(x=>x[k]))
  const free=near.filter(x=>x.free>=0).map(x=>x.free)
  events.push({...b,hot:max('hot'),gpu:max('gpu'),free:free.length?Math.min(...free):-1,slow:near.reduce((v,x)=>v+x.slow,0),wan:max('wan'),temp:max('temp'),thermal:near.some(x=>x.thermal)})
  if(events.length===5)break
 }
 const t=filename.slice(0,15),created=new Date(+t.slice(0,4),+t.slice(4,6)-1,+t.slice(6,8),+t.slice(9,11),+t.slice(11,13),+t.slice(13,15)).getTime()
 const good=ping.filter(x=>x>=0)
 return {id:filename,created,scene:'unknown',problem:'unspecified',outcome:'unknown',kind:'local',version:v2?'9.x':'旧格式',stats:{fps:frames*1e6/total,seconds:total/1e6,frames,low,tail,worst,severe,events,mode,p95:quant(good,.95),missing:ping.length?100*(1-good.length/ping.length):-1}}
}
export function local(){
 const folder=path.join(process.env.LOCALAPPDATA,'FluxDesktop','Reports','Replays')
 if(!fs.existsSync(folder))return []
 const rows=[]
 for(const file of fs.readdirSync(folder).filter(x=>/^\d{8}-\d{6}-\d+-(game|manual|trial)-[0-9a-f]+\.ftrace$/.test(x)).sort().reverse().slice(0,200)){
   try{const p=path.join(folder,file);if(fs.statSync(p).size<9500000)rows.push(parse(fs.readFileSync(p),file))}catch{}
 }
 return rows
}
