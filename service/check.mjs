import assert from 'node:assert/strict'
import {DatabaseSync} from 'node:sqlite'
import {readFileSync} from 'node:fs'
import handler from './worker.mjs'
const db=new DatabaseSync(':memory:')
db.exec(readFileSync(new URL('./schema.sql',import.meta.url),'utf8'))
const env={DB:{prepare:sql=>({bind:(...args)=>({run:()=>db.prepare(sql).run(...args),all:()=>({results:db.prepare(sql).all(...args)})})})},ADMIN:'b'.repeat(64)}
async function call(path,obj,key){
 const init={headers:{}}
 if(obj){
  init.method='POST';init.body=JSON.stringify(obj);init.headers['Content-Type']='application/json'
  init.headers['Content-Length']=String(Buffer.byteLength(init.body))
 }
 if(key)init.headers.Authorization='Bearer '+key
 return handler.fetch(new Request('https://test.invalid/'+path,init),env)
}
const token='a'.repeat(64),report={version:'9.0.0',kind:'manual',scene:'ranked',outcome:'same',problem:'skills',note:'test',at:65,hardware:null,stats:{fps:220,low:120,tail:80,worst:64,seconds:120,p95:14,jitter:3,missing:0,cap:200,severe:2,frames:26400,probes:120,mode:'extreme',events:[{at:65,slow:2,seconds:3,fps:190,worst:64,hot:75,gpu:98,free:6,temp:70,wan:10,lan:1,thermal:false,clue:'gpu'}]},consent:1}
const post=r=>call('report',{token,report:r})
for(const problem of ['warp','ping']){
 const fixture={...report,problem,stats:{...report.stats,mode:'isolated',probes:0,p95:-1,jitter:-1,missing:-1}}
 assert.equal((await post(fixture)).status,200)
 assert.equal((await call('withdraw',{token})).status,200)
}
const rows=async()=>await (await call('admin',null,env.ADMIN)).json()
assert.equal((await call('admin')).status,401)
assert.equal((await call('admin',null,'invalid')).status,401)
for(const change of [{consent:0},{ip:'private'},{hardware:{user:'name'}},{kind:'auto'},{stats:{...report.stats,raw:'secret'}}])assert.equal((await post({...report,...change})).status,422)
assert.equal((await post(report)).status,200)
await post(report)
assert.equal((await rows()).length,1)
assert(!JSON.stringify(await rows()).includes(token))
await call('withdraw',{token:'c'.repeat(64)})
assert.equal((await rows()).length,1)
await call('withdraw',{tokens:[token]})
assert.equal((await rows()).length,0)
assert.equal((await post({...report,kind:'auto',scene:'unknown',problem:'unspecified',outcome:'unknown',at:-1,note:''})).status,200)
db.exec('UPDATE reports SET created=1')
await handler.scheduled(null,env)
assert.equal(db.prepare('SELECT COUNT(*) AS n FROM reports').get().n,0)
console.log('PASS: unauthorized, consent, shape, automatic, duplicate, receipts, withdrawal, TTL')
