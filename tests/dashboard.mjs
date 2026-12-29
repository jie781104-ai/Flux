import {chromium} from 'playwright-core'
import {local} from '../service/replays.mjs'
import {readFileSync} from 'node:fs'
import assert from 'node:assert/strict'
const html=readFileSync('service/dashboard.html','utf8')
const browser=await chromium.launch({channel:'chrome',headless:true})
try{
 const page=await browser.newPage({viewport:{width:1280,height:925}})
 const errors=[]
 page.on('pageerror',e=>errors.push(e.message))
 const rows=local()
 const synthetic=Array.from({length:12},(_,i)=>({version:i<6?'9.0.0':'9.1.0',kind:'manual',note:'',scene:'ranked',problem:'skills',outcome:'same',hardware:{gpu:'<GPU>',cpu:'Test CPU'},stats:{mode:'extreme',seconds:70,fps:200,low:i<6?150:118,severe:3,events:[{clue:'gpu'}]}}))
 await page.route('**/*',route=>{
   if(route.request().url()==='http://127.0.0.1:33572/')return route.fulfill({contentType:'text/html;charset=utf-8',body:html})
   if(route.request().url().endsWith('/local'))return route.fulfill({json:{rows,connected:false}})
   if(route.request().url().endsWith('/cloud'))return route.fulfill({json:{rows:synthetic,connected:true}})
   return route.abort()
 })
 await page.goto('http://127.0.0.1:33572/#test')
 await page.waitForSelector('.metric',{timeout:5000})
 assert.equal(await page.locator('tr[data-k]').count(),rows.length)
 await page.screenshot({path:'preview/dashboard.png',fullPage:true})
 await page.locator('input[type=file]').setInputFiles({name:'test.json',mimeType:'application/json',buffer:Buffer.from(JSON.stringify({version:'9.0.0',kind:'manual',note:'<img src=x onerror=alert(1)>',scene:'ranked',outcome:'worse',problem:'skills',stats:null}))})
 await page.getByText('技能爆发',{exact:true}).last().waitFor({state:'visible',timeout:4000})
 assert.equal(await page.locator('img').count(),0)
 assert.equal(await page.locator('tr[data-k]').count(),1)
 await page.locator('#remote').click()
 await page.getByText(/下降 21.3%/).waitFor({timeout:4500})
 assert.equal(await page.locator('#clues tbody td').nth(1).textContent(),'12')
 assert.equal(await page.locator('#gpurank tbody td').first().textContent(),'<GPU>')
 await page.locator('#version').selectOption('9.1.0')
 assert.equal(await page.locator('tr[data-k]').count(),6)
 assert.equal(await page.locator('#alerts .warning').count(),0)
 await page.locator('#clear').click()
 synthetic[0].hardware.cpu='Different CPU';synthetic[1].stats.seconds=15
 await page.locator('#refresh').click()
 await page.locator('#eligible').getByText(/11 \/ 12/).waitFor({timeout:4000})
 assert.equal(await page.locator('#alerts .warning').count(),0)
 assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth),false)
 assert.deepEqual(errors,[])
 console.log('Dashboard passes replay, import and HTML escaping tests')
}finally{await browser.close()}
