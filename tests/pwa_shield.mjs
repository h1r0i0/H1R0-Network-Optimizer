// Exercise the built reader without DOM, credentials, sockets or a live router.
import {readFileSync} from 'node:fs'
import {runInNewContext} from 'node:vm'
import assert from 'node:assert/strict'
const js=readFileSync(new URL('../pwa/app.js',import.meta.url),'utf8')
const start=js.indexOf('class TemporaryFailure')
const end=js.indexOf('let timer',start)
assert(start>=0 && end>start)
const calls=[]
const read=runInNewContext(js.slice(start,end)+'\nread',{
  TextDecoder,
  fetch:async (url,opts)=>{
    calls.push([url,opts])
    return new Response('{}',{headers:{'Content-Type':'application/json','Cache-Control':'no-store'}})
  }
})
for(const path of ['wan','wifi?set=1','status/..','devices#','health\n',null,['wifi']])
  await assert.rejects(read(path),/Provider Shield/)
assert.equal(calls.length,0)
for(const path of ['status','devices','wifi','health']){
  await read(path)
  const [url,opts]=calls.shift()
  assert.equal(url,'/api/read_'+path)
  assert.equal(opts.method,'GET')
  assert.equal(opts.body,undefined)
  assert.equal(opts.redirect,'error')
  assert.equal(opts.mode,'same-origin')
  assert.equal(opts.cache,'no-store')
}
console.log('PASS PWA offline Provider Shield')
