// Compile the original vector mark into the Windows multi-resolution icon.
import {chromium} from 'playwright-core'
import {writeFileSync,readFileSync} from 'node:fs'
const source=readFileSync('web/main.jsx','utf8')
const svg=source.match(/<svg className="fluxF".*?<\/svg>/)[0].replace('className="fluxF"','xmlns="http://www.w3.org/2000/svg"').replace('currentColor','#107AF3')
const browser=await chromium.launch({channel:'msedge',headless:true})
try{
 const page=await browser.newPage(),sizes=[16,20,24,32,40,48,64,96,128,256],pngs=[]
 const head=Buffer.alloc(6+16*sizes.length)
 head.writeUInt16LE(1,2);head.writeUInt16LE(sizes.length,4)
 let end=head.length
 for(const [i,n] of sizes.entries()){
    await page.setViewportSize({width:n,height:n})
    await page.setContent('<style>body{margin:0}svg{display:block;width:100%;height:100%}</style>'+svg)
    const b=await page.screenshot({omitBackground:true})
    pngs.push(b)
    const o=6+i*16
    head[o]=head[o+1]=n%256
    head.writeUInt16LE(1,o+4);head.writeUInt16LE(32,o+6)
    head.writeUInt32LE(b.length,o+8);head.writeUInt32LE(end,o+12)
    end+=b.length
 }
 writeFileSync('assets/Flux.ico',Buffer.concat([head,...pngs]))
 writeFileSync('preview/Flux-F.png',pngs.at(-1))
}finally{await browser.close()}
