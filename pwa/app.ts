const el = <T extends HTMLElement = HTMLElement>(id:string) => document.getElementById(id) as T
const put = (id:string,value:string) => { el(id).textContent = value }
const root = document.documentElement
const mode = el<HTMLSelectElement>("mode")
const palette = el<HTMLSelectElement>("palette")
const gaming = el<HTMLInputElement>("gaming")
const dark = matchMedia("(prefers-color-scheme: dark)")
function theme(){
  const hour = new Date().getHours()
  const light = [!dark.matches,true,false,hour >= 7 && hour < 19][mode.selectedIndex]
  root.classList.toggle("light",light)
  root.dataset.p = String(palette.selectedIndex)
  el("quick").setAttribute("aria-label",light?"Включить тёмную тему":"Включить светлую тему")
  drawChart()
  try {
    localStorage.setItem("network.theme",JSON.stringify([mode.selectedIndex,palette.selectedIndex]))
  } catch {}
}
let historyPoints:Sample[]=[]
try {
  const [m,p] = JSON.parse(localStorage.getItem("network.theme") || "[]")
  if ([0,1,2,3].includes(m) && [0,1,2].includes(p)){
    mode.selectedIndex=m
    palette.selectedIndex=p
  }
} catch {}
theme()
dark.addEventListener("change",theme)
mode.onchange=palette.onchange=theme
el("quick").onclick=()=>{
  mode.selectedIndex=root.classList.contains("light") ? 2 : 1
  theme()
}
document.querySelectorAll("nav button").forEach((button,i)=>{
  button.addEventListener("click",()=>{
    document.querySelector("[aria-current]")?.removeAttribute("aria-current")
    button.setAttribute("aria-current","page")
    document.querySelectorAll<HTMLElement>("[data-tabs]").forEach(s=>s.hidden=!s.dataset.tabs!.includes(String(i)))
    updatePreview()
    document.querySelector("main")!.scrollTop=0
  })
})

el("settings").onclick=()=>{
  document.querySelector<HTMLButtonElement>("nav button:last-child")!.click()
  palette.focus()
}
put("address","OpenWrt · "+location.hostname)

type Sample = {time:number,rx:number,tx:number}
let last:(Sample & {uptime?:number,ifindex?:number})|undefined
function speeds(data:any){
  const time=performance.now()
  const rx=data?.rx_bytes, tx=data?.tx_bytes
  const valid=[rx,tx].every(n=>Number.isSafeInteger(n)&&n>=0)
  const uptime=data?.uptime_s, ifindex=data?.ifindex
  if(valid && last && time>last.time && time-last.time<=20000 && rx>=last.rx && tx>=last.tx &&
     ifindex===last.ifindex && (last.uptime===undefined ? uptime===undefined :
       uptime>=last.uptime && Math.abs(uptime-last.uptime-(time-last.time)/1000)<=2)){
    const scale=.008/(time-last.time)
    const point={time,rx:(rx-last.rx)*scale,tx:(tx-last.tx)*scale}
    historyPoints.push(point)
    for(const key of ["rx","tx"] as const) put(key,point[key].toLocaleString("ru",{maximumFractionDigits:2}))
  } else {
    historyPoints=[]
    put("rx","—")
    put("tx","—")
  }
  last=valid?{time,rx,tx,uptime,ifindex}:undefined
  historyPoints=historyPoints.filter(p=>time-p.time<=60000)
  drawChart()
  const scope=data?.scope==="lan"?"LAN · ":""
  put("chart",scope+(historyPoints.length>1?"60 с · отдача пунктиром":"Недостаточно замеров"))
}

function drawChart(){
  const canvas=el<HTMLCanvasElement>("chartCanvas")
  canvas.hidden=historyPoints.length<2
  canvas.width=800
  canvas.height=192
  const ctx=canvas.getContext("2d")!
  const style=getComputedStyle(root)
  const time=historyPoints.at(-1)?.time
  if(time===undefined||historyPoints.length<2)return
  const peak=Math.max(1,...historyPoints.flatMap(p=>[p.rx,p.tx]))
  const x=(p:Sample)=>798-(time-p.time)/60000*796
  for(const key of ["rx","tx"] as const){
    const color=style.getPropertyValue(key==="tx"?"--text":"--accent")
    ctx.strokeStyle=color
    ctx.lineWidth=key==="rx"?6:4
    if(key==="tx")ctx.setLineDash([12,10])
    ctx.beginPath()
    for(const p of historyPoints)ctx.lineTo(x(p),186-p[key]/peak*180)
    ctx.stroke()
    if(key==="rx"){
      ctx.lineTo(798,192)
      ctx.lineTo(x(historyPoints[0]),192)
      ctx.fillStyle=color
      ctx.globalAlpha=.16
      ctx.fill()
      ctx.globalAlpha=1
    }
  }
}

const allDevices=el("allDevices")
function updatePreview(){
  const count=el("devices").childElementCount
  const preview=nav.firstElementChild!.hasAttribute("aria-current") && count>4
  allDevices.hidden=!preview
  allDevices.textContent="Все устройства ("+count+")"
  allDevices.closest("section")!.classList.toggle("preview",preview)
}
allDevices.onclick=()=>{
  nav.querySelector<HTMLButtonElement>("button:nth-child(2)")!.click()
  el("devices").querySelector("summary")?.focus()
}

function validName(value:unknown):value is string {
  return typeof value==="string" && value.length<=80 && !/[\p{Cc}\p{Bidi_Control}]/u.test(value)
}
function validateDevices(devices:any){
  if(!Array.isArray(devices)||devices.length>256)throw Error()
  const seen=new Set<string>()
  for(const d of devices){
    if(typeof d?.ip!=="string"||!/^\d{1,3}(?:\.\d{1,3}){3}$/.test(d.ip)||
       d.ip.split(".").some((v:string)=>Number(v)>255||String(Number(v))!==v)||
       typeof d.mac!=="string"||!/^([0-9a-f]{2}:){5}[0-9a-f]{2}$/i.test(d.mac)||
       d.name!=null&&!validName(d.name)||d.online!=null&&typeof d.online!=="boolean")throw Error()
    if(d.reachable_v6!=null){
      const ip=d.reachable_v6
      if(typeof ip!=="string"||ip.length>39||!/^[0-9a-f:]+$/i.test(ip)||
         /^(ff|::$|::1$)/i.test(ip)||new URL("https://["+ip+"]").hostname!=="["+ip+"]")throw Error()
    }
    const id=d.ip+"-"+d.mac.toLowerCase()
    if(seen.has(id))throw Error()
    seen.add(id)
  }
}

function showDevices(devices:any[]){
  const online=devices.filter(d=>d?.online===true).length
  put("count",devices.length&&devices.every(d=>typeof d?.online==="boolean")
    ? online+" онлайн" : devices.length+" в списке · онлайн неизвестно")
  const list=el("devices")
  const open=new Set(Array.from(list.querySelectorAll("details[open]"),node=>node.id))
  const focused=document.activeElement?.closest("details")?.id
  put("devices",devices.length?"":"Нет устройств")
  for(const d of devices){
    const li=document.createElement("li"), details=document.createElement("details")
    const summary=document.createElement("summary"), name=document.createElement("div")
    const sub=document.createElement("small"), extra=document.createElement("small")
    details.id="device-"+(d?.ip||"")+"-"+(d?.mac||"")
    details.open=open.has(details.id)
    const ns="http://www.w3.org/2000/svg"
    const icon=document.createElementNS(ns,"svg"), path=document.createElementNS(ns,"path")
    icon.setAttribute("viewBox","0 0 24 24")
    icon.setAttribute("aria-hidden","true")
    const icons=new Map([
      ["phone","M6 2h12v20H6zM11 19h2"],
      ["pc","M2 4h20v13H2zM12 17v4m-4 0h8"],
      ["tv","M2 7h20v14H2zM8 2l4 5 4-5"]
    ])
    path.setAttribute("d",icons.get(d?.type)??"M12 2a10 10 0 1 0 .1 0M9 10a3 3 0 1 1 4 3l-1 1v1m0 2v.1")
    icon.append(path)
    name.textContent=d?.name||"Неизвестное устройство"
    sub.textContent=d?.ip||"IP неизвестен"
    extra.textContent="MAC · "+(d?.mac||"нет данных")+" · Трафик и лимиты недоступны"
    if(d.reachable_v6)extra.textContent+=" · IPv6 в кеше соседей "+d.reachable_v6
    name.append(sub)
    summary.append(icon,name)
    details.append(summary,extra)
    li.append(details)
    list.append(li)
    if(focused===details.id)summary.focus({preventScroll:true})
  }
  updatePreview()
}

// JSON.parse validates syntax but drops earlier duplicate keys. Inspect the
// validated tokens before using the response, including escaped property names.
function parseResponse(body:string){
  const value=JSON.parse(body)
  const stack:Set<string>[]=[]
  for(const [token,quoted,colon] of body.matchAll(/("(?:[^"\\]|\\.)*")(\s*:)?|[{}\[\]]/g)){
    if(token==="{"||token==="["){
      if(stack.length>=5)throw Error()
      stack.push(new Set())
    }else if(token==="}"||token==="]")stack.pop()
    else if(colon){
      const key=JSON.parse(quoted).toLowerCase()
      const fields=stack.at(-1)!
      if(fields.has(key))throw Error()
      fields.add(key)
    }
  }
  return value
}
class TemporaryFailure extends Error {}
class AccessFailure extends Error {}
async function read(path:"status"|"devices"|"health"|"wifi",signal:AbortSignal){
  const response=await fetch("/api/read_"+path,{signal,headers:{Accept:"application/json"},referrerPolicy:"origin",cache:"no-store",mode:"same-origin",redirect:"error"})
    .catch(()=>{throw new TemporaryFailure()})
  if(response.status===401)throw new AccessFailure("Вход отклонён · проверьте данные читателя")
  if(response.status===403)throw new AccessFailure("Нет разрешения на чтение OpenWrt")
  if(response.status===503 && (path==="wifi"||path==="status"))return undefined
  if([502,503,504].includes(response.status))throw new TemporaryFailure()
  if(response.status!==200||!response.body||
      response.headers.get("Content-Type")?.split(";")[0].trim().toLowerCase()!=="application/json"||
      !response.headers.get("Cache-Control")?.split(",").some(v=>v.trim().toLowerCase()==="no-store"))throw Error()
  // Count decompressed bytes too. An omitted Content-Length must not remove the limit.
  const limit=65536,reader=response.body.getReader(),decoder=new TextDecoder("utf-8",{fatal:true})
  let count=0,body=""
  try{
    if(Number(response.headers.get("Content-Length"))>limit)throw Error()
    while(true){
      const part=await reader.read()
      if(part.done)break
      count+=part.value.byteLength
      if(count>limit)throw Error()
      body+=decoder.decode(part.value,{stream:true})
    }
    return parseResponse(body+decoder.decode())
  }finally{
    void reader.cancel().catch(()=>{})
    reader.releaseLock()
  }
}
let timer=0,controller:AbortController|undefined
let routerModel="Роутер"
let previous=0,retries=0,recovering=false
let nextDetail=0,interval=10,paused=false,detailAt=0
let suspended=true,due=0
function arm(delayMs:number){
  clearTimeout(timer)
  due=performance.now()+delayMs
  if(!suspended&&!document.hidden)timer=window.setTimeout(wake,delayMs)
}
function wake(){
  if(suspended||document.hidden||controller)return
  if(paused&&!recovering)return
  paused=recovering=false
  void poll()
}
function stop(){
  clearTimeout(timer)
  const obsolete=controller
  controller=undefined
  obsolete?.abort()
  last=undefined
}
function clearTelemetry(reason:string){
  nextDetail=0
  speeds(null)
  el("dot").dataset.state="unknown"
  put("count","")
  routerModel="Роутер"
  put("model",routerModel)
  put("status","Нет данных")
  put("info",reason)
  put("devices","Нет данных")
  updatePreview()
  put("wifi","Нет данных")
  put("health","Нет данных")
}
function pause(reason:string){
  stop()
  paused=true
  recovering=false
  clearTelemetry(reason)
  el("dot").dataset.state="error"
  el<HTMLButtonElement>("retry").disabled=false
  el("retry").hidden=false
}
function reconnect(){
  const delay=[3,10,30][retries]
  if(!delay)return pause("Нет связи · повторите вручную")
  pause("Нет связи · повтор через "+delay+" с")
  retries++
  recovering=true
  el<HTMLButtonElement>("retry").disabled=true
  arm(delay*1000)
}
async function poll(){
  if(document.hidden||paused)return
  if(location.protocol!=="https:")return pause("Требуется HTTPS")
  el("retry").hidden=true
  // A rapid hide/show must not restart an in-flight request immediately.
  due=performance.now()+1000
  const request=controller=new AbortController()
  const timeout=setTimeout(()=>request.abort(),5000)
  try {
    let commitDetails:(()=>void)|undefined
    if(performance.now()>=nextDetail){
      const {cpu,ram,model,build,uptime_s,available_kib,wan_port}=await read("health",request.signal)
      if(request!==controller)return
      if(![cpu,ram].every(n=>Number.isFinite(n)&&n>=0&&n<=100))throw Error()
      if(cpu>=85||ram>=90)return pause("Перегрузка · опрос остановлен")
      const minimal=cpu>=65||ram>=80||(previous===2&&(cpu>=60||ram>=75))
      const economy=cpu>=40||(previous>=1&&cpu>=35)
      previous=minimal?2:economy?1:0
      detailAt=performance.now()
      const devices=await read("devices",request.signal)
      if(request!==controller)return
      const wifi=await read("wifi",request.signal)
      if(request!==controller)return
      validateDevices(devices)
      if(wifi!==undefined&&typeof wifi?.enabled!=="boolean")throw Error()
      routerModel=typeof model==="string" && /^[A-Za-z0-9][A-Za-z0-9 ._()+,-]{0,79}$/.test(model)?model:"Роутер"
      const facts=["CPU "+cpu+"%","RAM "+ram+"%"]
      if(Number.isInteger(available_kib)&&available_kib>=0&&available_kib<=2147483647)
        facts.push("Доступно "+(available_kib/1024).toFixed(1)+" МиБ")
      if(Number.isInteger(uptime_s)&&uptime_s>=0&&uptime_s<=315576000)
        facts.push("Работает "+Math.floor(uptime_s/3600)+" ч "+Math.floor(uptime_s/60%60)+" мин")
      if(typeof build==="string"&&/^[A-Za-z0-9][A-Za-z0-9._+-]{0,63}$/.test(build))
        facts.push("Сборка "+build)
      if(wan_port!==undefined){
        const {rx,tx,rx_errors,tx_errors}=wan_port
        if(![rx,tx,rx_errors,tx_errors].every(n=>Number.isSafeInteger(n)&&n>=0))throw Error()
        facts.push("Порт wan с запуска · RX "+rx+" Б, ошибок "+rx_errors+" · TX "+tx+" Б, ошибок "+tx_errors+" · offload не проверен")
      }
      let radioInfo=wifi===undefined?"Нет данных":wifi.enabled?"Включён":"Выключен"
      if(wifi?.radios!==undefined){
        if(!wifi.enabled||!Array.isArray(wifi.radios)||!wifi.radios.length||wifi.radios.length>8)throw Error()
        for(const {channel,mhz,width,ssid,dbm} of wifi.radios){
          if(!Number.isInteger(channel)||channel<1||channel>196||mhz>5895||
             mhz!==(channel===14?2484:channel<=13?2407+5*channel:5000+5*channel)||
             width!=null&&![20,40,80,160].includes(width)||
             ssid!=null&&(typeof ssid!=="string"||!/^[A-Za-z0-9._-]{1,32}$/.test(ssid))||
             dbm!=null&&(!Number.isFinite(dbm)||dbm<0||dbm>60))throw Error()
          radioInfo+=" · "+(ssid??"SSID —")+" · канал "+channel+" ("+mhz+" МГц), ширина "+(width??"—")+" МГц, "+(dbm??"—")+" дБм"
        }
      }
      commitDetails=()=>{
        put("health",facts.join(" · "))
        put("wifi",radioInfo)
        showDevices(devices)
      }
    }
    const data=await read("status",request.signal)
    if(request!==controller)return
    const [fast,slow]=previous===2?[10,60]:gaming.checked||previous===1?[3,20]:[1,10]
    interval=fast
    nextDetail=detailAt+slow*1000
    if(data!==undefined){
      if(data?.scope!=="lan"||data.connected!=null&&typeof data.connected!=="boolean"||
         data.simulated!=null&&typeof data.simulated!=="boolean")throw Error()
      if(![data.rx_bytes,data.tx_bytes].every(n=>Number.isSafeInteger(n)&&n>=0))throw Error()
      const {ifindex,uptime_s}=data
      if(ifindex!==undefined&&(!Number.isInteger(ifindex)||ifindex<1||ifindex>2147483647))throw Error()
      if(uptime_s!==undefined&&(!Number.isInteger(uptime_s)||uptime_s<0||uptime_s>315576000))throw Error()
    }
    commitDetails?.()
    if(data===undefined){
      retries=0
      el("dot").dataset.state="unknown"
      put("model",routerModel)
      put("status","Счётчики LAN недоступны")
      put("info","Повтор через 10 с · только чтение")
      speeds(null)
      arm(10000)
      return
    }
    retries=0
    el("dot").dataset.state=data.connected===true?"ok":data.connected===false?"error":"unknown"
    put("model",data.simulated===true&&validName(data.model)&&data.model?data.model:routerModel)
    put("status",data.connected===true?"Подключён":data.connected===false?"LAN доступна · WAN недоступна":"Подключение неизвестно")
    put("info",(data?.simulated?"Демо · ":"")+"Интервал опроса · "+interval+" с · только чтение")
    speeds(data)
    arm(interval*1000)
  } catch (error) {
    if(request!==controller)return
    if(error instanceof TemporaryFailure || request.signal.aborted)reconnect()
    else if(error instanceof AccessFailure)pause(error.message)
    else pause("Проверьте формат данных API")
  } finally {
    clearTimeout(timeout)
    if(controller===request)controller=undefined
  }
}
// Rate preferences take effect on the next scheduled poll. Never queue an extra request.
gaming.onchange=()=>{
  if(nextDetail)nextDetail=detailAt+(previous===2?60:gaming.checked||previous===1?20:10)*1000
}
el("retry").onclick=()=>{
  if(!paused||recovering||suspended||document.hidden)return
  retries=0
  paused=false
  wake()
}
function suspend(){
  if(suspended)return
  suspended=true
  stop()
  if(!paused)clearTelemetry("Опрос приостановлен")
}
function visibleAgain(){
  if(document.hidden)return suspend()
  if(!suspended)return
  suspended=false
  if(paused&&!recovering)return
  if(!recovering)put("info","Ожидание нового замера…")
  const remaining=due-performance.now()
  if(remaining>0)arm(remaining)
  else wake()
}
document.addEventListener("visibilitychange",visibleAgain)
window.addEventListener("pagehide",suspend)
window.addEventListener("pageshow",visibleAgain)
setInterval(()=>{if(!document.hidden&&mode.selectedIndex===3)theme()},60000)
if(location.protocol==="https:"&&"serviceWorker" in navigator)
  navigator.serviceWorker.register("./sw.js").catch(()=>{el("offline").hidden=false})
const nav=document.querySelector("nav")!
function sizeNavigation(){
  nav.classList.toggle("large",nav.clientWidth<parseFloat(getComputedStyle(root).fontSize)*19)
}
// A software keyboard can shrink only the visual viewport. Keep pinch zoom native.
function sizeViewport(){
  const view=window.visualViewport
  document.body.style.maxHeight=view?.scale===1 ? view.height+"px" : ""
}
window.visualViewport?.addEventListener("resize",sizeViewport)
sizeViewport()
new ResizeObserver(sizeNavigation).observe(nav)
window.addEventListener("resize",sizeNavigation)
sizeNavigation()
