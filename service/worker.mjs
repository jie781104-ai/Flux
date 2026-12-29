// The public entry point only accepts explicit summaries. No raw traces, account identifiers or file uploads.
const age=30*86400000
const reply=(v,status=200)=>Response.json(v,{status,headers:{'Cache-Control':'private, no-store','X-Content-Type-Options':'nosniff'}})
const one=(x,options)=>options.split(' ').includes(x)
const key=x=>typeof x==='string'&&/^[a-f0-9]{64}$/.test(x)
const fields=(x,s)=>x&&typeof x==='object'&&!Array.isArray(x)&&Object.keys(x).sort().join(' ')===s.split(' ').sort().join(' ')
const num=(v,max=100000000)=>Number.isFinite(v)&&(v===-1||v>=0&&v<=max)
const metrics='fps low tail worst seconds p95 jitter missing cap severe frames probes'
const point='at slow seconds fps worst hot gpu free temp wan lan'
function valid(x){
 if(!fields(x,'version kind scene outcome problem note hardware stats at consent')||x.consent!==1||
    !/^\d{1,3}\.\d{1,3}\.\d{1,3}$/.test(x.version)||!one(x.kind,'manual auto')||
    !one(x.scene,'unknown ranked practice casual deathmatch custom')||
    !one(x.outcome,'unknown better slight same worse')||
    !one(x.problem,'unspecified fight skills duel turn late network warp ping crash other')||
    typeof x.note!=='string'||x.note.length>600||!Number.isInteger(x.at)||!num(x.at,86400))return false
 if(x.kind==='auto'&&(!x.stats||x.note||x.scene!=='unknown'||x.outcome!=='unknown'||x.problem!=='unspecified'||x.at!==-1))return false
 if(x.hardware!==null&&(!fields(x.hardware,'cpu gpu memory display driver')||Object.values(x.hardware).some(v=>typeof v!=='string'||v.length>200)))return false
 const s=x.stats
 if(s===null)return x.at===-1&&x.hardware===null
 if(!fields(s,metrics+' mode events')||!one(s.mode,'unknown extreme isolated baseline custom partial')||
    !metrics.split(' ').every(k=>num(s[k]))||s.frames<1||s.seconds<=0||s.missing>100||!Array.isArray(s.events)||s.events.length>5)return false
 return s.events.every(e=>fields(e,point+' thermal clue')&&typeof e.thermal==='boolean'&&one(e.clue,'heat ram gpu cpu lan wan unknown')&&
    point.split(' ').every(k=>num(e[k]))&&e.at>=0&&e.at<=86400)
}
async function hash(s){
 const b=await crypto.subtle.digest('SHA-256',new TextEncoder().encode(s))
 return Array.from(new Uint8Array(b),n=>n.toString(16).padStart(2,'0')).join('')
}
async function handle(req,env){
 const url=new URL(req.url),db=env.DB
 if(req.method==='GET'&&url.pathname==='/health')return reply({service:'flux-9',retention:30})
 if(req.method==='GET'&&url.pathname==='/admin'){
   if(!key(env.ADMIN)||await hash(req.headers.get('Authorization')||'')!==await hash('Bearer '+env.ADMIN))return reply({},401)
   const before=Number(url.searchParams.get('before'))||Date.now()+1
   const rows=await db.prepare('SELECT id,created,body FROM reports WHERE created>? AND created<? ORDER BY created DESC LIMIT 100').bind(Date.now()-age,before).all()
   return reply(rows.results.map(r=>({id:r.id,created:r.created,...JSON.parse(r.body)})))
 }
 if(req.method!=='POST'||!one(url.pathname,'/report /withdraw'))return reply({},404)
 if(env.LIMIT&&!(await env.LIMIT.limit({key:url.pathname+':'+(req.headers.get('CF-Connecting-IP')||'local')})).success)return reply({},429)
 const size=Number(req.headers.get('Content-Length'))
 if(!size||size>16384||!req.headers.get('Content-Type')?.startsWith('application/json'))return reply({},413)
 const x=await req.json().catch(()=>null)
 if(url.pathname==='/withdraw'&&fields(x,'tokens')&&Array.isArray(x.tokens)&&x.tokens.length>0&&x.tokens.length<=24&&x.tokens.every(key)){
   const ids=await Promise.all(x.tokens.map(hash))
   await db.prepare('DELETE FROM reports WHERE id IN ('+ids.map(()=>'?').join(',')+')').bind(...ids).run()
   return reply({ok:true})
 }
 if(!key(x?.token))return reply({},400)
 const id=await hash(x.token),proof=await hash('delete:'+x.token)
 if(url.pathname==='/withdraw'){
   await db.prepare('DELETE FROM reports WHERE id=? AND proof=?').bind(id,proof).run()
   return reply({ok:true})
 }
 if(!fields(x,'token report')||!valid(x.report))return reply({},422)
 await db.prepare('INSERT OR IGNORE INTO reports(id,proof,created,body) VALUES(?,?,?,?)').bind(id,proof,Date.now(),JSON.stringify(x.report)).run()
 return reply({ok:true})
}
export default {
 async fetch(req,env){try{return await handle(req,env)}catch{return reply({},503)}},
 async scheduled(event,env){await env.DB.prepare('DELETE FROM reports WHERE created<=?').bind(Date.now()-age).run()}
}
