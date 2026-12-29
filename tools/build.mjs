import { build } from "esbuild"
import { existsSync } from "node:fs"
if(!existsSync('web/night.png')) await import('./ribbon.mjs')
await build({entryPoints:['web/main.jsx'],outfile:'web/app.js',bundle:true,minify:true,target:'chrome114',jsx:'automatic',legalComments:'eof',define:{'process.env.NODE_ENV':'"production"'}})
