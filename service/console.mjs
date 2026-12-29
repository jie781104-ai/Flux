import {createServer} from 'node:http'
import {randomBytes} from 'node:crypto'
import {spawn,execFileSync} from 'node:child_process'
import fs from 'node:fs'
import path from 'node:path'
import {local} from './replays.mjs'
const root=path.join(process.env.LOCALAPPDATA,'FluxConsole')
fs.mkdirSync(root,{recursive:true})
const html=fs.readFileSync(new URL('dashboard.html',import.meta.url))
const nonce=randomBytes(32).toString('hex'),file=path.join(root,'account.xml')
const cloud=fs.existsSync(file)?JSON.parse(execFileSync('powershell.exe',['-NoProfile','-NonInteractive','-Command',"$c=Import-Clixml -LiteralPath (Join-Path $env:LOCALAPPDATA 'FluxConsole\\account.xml'); @{url=$c.UserName;token=$c.GetNetworkCredential().Password}|ConvertTo-Json -Compress"],{encoding:'utf8'})):null
if(cloud&&!/^https:\/\/flux-reports\.[a-z0-9-]+\.workers\.dev$/.test(cloud.url))throw Error('Unexpected Worker hostname')
let last=Date.now()
const server=createServer(async(req,res)=>{
 const host='127.0.0.1:'+server.address().port
 const reply=(status,obj)=>{res.writeHead(status,{'Content-Type':'application/json'});res.end(JSON.stringify(obj))}
 res.setHeader('Cache-Control','no-store')
 res.setHeader('Referrer-Policy','no-referrer')
 res.setHeader('X-Content-Type-Options','nosniff')
 res.setHeader('Content-Security-Policy',"default-src 'none'; connect-src 'self'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; frame-ancestors 'none'; form-action 'none'; base-uri 'none'")
 if(req.headers.host!==host||req.method!=='GET'||req.headers.origin&&req.headers.origin!=='http://'+host)return reply(403,{})
 if(req.url==='/'){res.writeHead(200,{'content-type':'text/html; charset=utf-8'});res.end(html);return}
 if(req.headers.authorization!=='Bearer '+nonce)return reply(401,{})
 last=Date.now()
 try{
   if(req.url==='/local')return reply(200,{rows:local(),connected:!!cloud})
   if(req.url==='/cloud'&&cloud){
     let before=Date.now()+86400000,rows=[]
     for(let p=0;p<10;p++){
       const r=await fetch(cloud.url+'/admin?before='+before,{headers:{Authorization:'Bearer '+cloud.token},redirect:'error',signal:AbortSignal.timeout(10000)})
       if(!r.ok)throw Error()
       const batch=await r.json();rows.push(...batch)
       if(batch.length<100)break
       before=batch.at(-1).created
     }
     return reply(200,{rows,connected:true})
   }
   return reply(404,{})
 }catch{return reply(502,{})}
})
server.listen(0,'127.0.0.1',()=>{
 const base='http://127.0.0.1:'+server.address().port+'/'
 if(process.argv.includes('--online-check')){
   fetch(base+'cloud',{headers:{Authorization:'Bearer '+nonce}}).then(async res=>{
     const data=await res.json()
     if(!res.ok||!Array.isArray(data.rows))throw Error('Dashboard cloud fetch failed')
     console.log('Remote dashboard access: OK. QA visible:',data.rows.some(x=>x.note==='Synthetic end-to-end QA'))
   }).finally(()=>server.close());return
 }
 if(process.argv.includes('--check')){
   Promise.all([fetch(base+'local'),fetch(base+'local',{headers:{Authorization:'Bearer '+nonce}}),fetch(base)]).then(async([deny,allow,page])=>{
    const data=await allow.json()
    if(deny.status!==401||!allow.ok||!page.ok)throw Error('auth')
    console.log('Local auth OK. Replays:',data.rows.length,'Cloud:',data.connected)
    server.close()
   });return
 }
 const child=spawn('rundll32.exe',['url.dll,FileProtocolHandler',base+'#'+nonce],{windowsHide:true,stdio:'ignore'})
 child.unref()
 setInterval(()=>{if(Date.now()-last>3600000)process.exit(0)},60000).unref()
})
