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
  put("quick",light ? "☾":"☀")
  try {
    localStorage.setItem("network.theme",JSON.stringify([mode.selectedIndex,palette.selectedIndex]))
  } catch {}
}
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
    document.querySelectorAll<HTMLElement>("section[data-tabs]").forEach(s=>s.hidden=!s.dataset.tabs!.includes(String(i)))
    document.querySelector("main")!.scrollTop=0
  })
})

type Sample = {time:number,rx:number,tx:number}
let last:Sample|undefined
let historyPoints:Sample[]=[]
function speeds(data:any){
  const time=performance.now()
  const rx=data?.rx_bytes, tx=data?.tx_bytes
  const valid=[rx,tx].every(n=>Number.isSafeInteger(n)&&n>=0)
  if(valid && last && time>last.time && rx>=last.rx && tx>=last.tx){
    const scale=.008/(time-last.time)
    const point={time,rx:(rx-last.rx)*scale,tx:(tx-last.tx)*scale}
    historyPoints.push(point)
    for(const key of ["rx","tx"] as const) put(key,point[key].toLocaleString("ru",{maximumFractionDigits:2}))
  } else {
    historyPoints=[]
    put("rx","—")
    put("tx","—")
  }
  last=valid?{time,rx,tx}:undefined
  historyPoints=historyPoints.filter(p=>time-p.time<=60000)
  const canvas=el<HTMLCanvasElement>("chartCanvas")
  canvas.width=800
  canvas.height=192
  const ctx=canvas.getContext("2d")!
  const style=getComputedStyle(root)
  ctx.strokeStyle=style.color
  ctx.globalAlpha=.16
  for(let y=6;y<192;y+=60)ctx.strokeRect(0,y,800,1)
  ctx.globalAlpha=1
  const peak=Math.max(1,...historyPoints.flatMap(p=>[p.rx,p.tx]))
  for(const key of ["tx","rx"] as const){
    ctx.strokeStyle=style.getPropertyValue(key==="tx"?"--text":"--accent")
    ctx.lineWidth=4
    ctx.beginPath()
    for(const p of historyPoints)ctx.lineTo(798-(time-p.time)/60000*796,186-p[key]/peak*180)
    ctx.stroke()
  }
  put("chart",(data?.scope==="lan"?"LAN · ":"")+(historyPoints.length>1?"60 секунд · до "+Math.ceil(peak)+" Мбит/с":"Недостаточно замеров"))
}

class TemporaryFailure extends Error {}
async function read(path:"status"|"devices"|"health"|"wifi",signal:AbortSignal){
  const response=await fetch("/api/read_"+path,{signal,headers:{Accept:"application/json"},referrerPolicy:"origin",cache:"no-store",mode:"same-origin",redirect:"error"})
    .catch(()=>{throw new TemporaryFailure()})
  if(response.status===503 && (path==="wifi"||path==="status"))return undefined
  if([502,503,504].includes(response.status))throw new TemporaryFailure()
  if(!response.ok)throw Error()
  return response.json()
}
let timer=0,controller:AbortController|undefined
let previous=0,retries=0,recovering=false
let nextDetail=0,interval=10,paused=false
function stop(){
  clearTimeout(timer)
  controller?.abort()
  last=undefined
}
function pause(reason:string){
  stop()
  paused=true
  recovering=false
  speeds(null)
  put("status","Нет данных")
  put("info",reason)
  put("devices","Нет данных")
  put("wifi","Нет данных")
  put("health","Нет данных")
  el("retry").hidden=false
}
function reconnect(){
  const delay=[3,10,30][retries]
  if(!delay)return pause("Нет связи · повторите вручную")
  pause("Нет связи · повтор через "+delay+" с")
  retries++
  recovering=true
  timer=window.setTimeout(resume,delay*1000)
}
function resume(){
  if(document.hidden)return
  paused=recovering=false
  refresh()
}
async function poll(){
  if(document.hidden||paused)return
  if(location.protocol!=="https:")return pause("Требуется HTTPS")
  el("retry").hidden=true
  const request=controller=new AbortController()
  const timeout=setTimeout(()=>request.abort(),5000)
  try {
    if(performance.now()>=nextDetail){
      const {cpu,ram}=await read("health",request.signal)
      if(request!==controller)return
      if(![cpu,ram].every(n=>Number.isFinite(n)&&n>=0&&n<=100))throw Error()
      if(cpu>=85||ram>=90)return pause("Перегрузка · опрос остановлен")
      const minimal=cpu>=65||ram>=80||(previous===2&&(cpu>=60||ram>=75))
      const economy=cpu>=40||(previous>=1&&cpu>=35)
      previous=minimal?2:economy?1:0
      const [fast,slow]=minimal?[10,60]:gaming.checked||economy?[3,20]:[1,10]
      interval=fast
      nextDetail=performance.now()+slow*1000
      const [devices,wifi]=await Promise.all([read("devices",request.signal),read("wifi",request.signal)])
      if(request!==controller)return
      if(!Array.isArray(devices)||devices.length>256)throw Error()
      put("health","CPU "+cpu+"% · RAM "+ram+"%")
      put("wifi",typeof wifi?.enabled==="boolean"?wifi.enabled?"Включён":"Выключен":"Нет данных")
      put("devices",Array.isArray(devices)?devices.length?"":"Нет устройств":"Нет данных")
      if(Array.isArray(devices))for(const d of devices){
        const li=document.createElement("li"),sub=document.createElement("span")
        li.textContent=d?.name||"Без имени"
        sub.textContent=[d?.ip,d?.mac].filter(Boolean).join(" · ")
        li.append(sub)
        el("devices").append(li)
      }
    }
    const data=await read("status",request.signal)
    if(request!==controller)return
    if(data===undefined){
      retries=0
      put("status","Счётчики LAN недоступны")
      put("info","Повтор через 10 с · только чтение")
      speeds(null)
      timer=window.setTimeout(poll,10000)
      return
    }
    if(![data?.rx_bytes,data?.tx_bytes].every(n=>Number.isSafeInteger(n)&&n>=0))throw Error()
    retries=0
    put("status",typeof data?.connected==="boolean"?data.connected?"Подключён":"Отключён":"Подключение неизвестно")
    put("info",(data?.simulated?"Демо · ":"")+"Интервал опроса · "+interval+" с · только чтение")
    speeds(data)
    timer=window.setTimeout(poll,interval*1000)
  } catch (error) {
    if(request!==controller)return
    if(error instanceof TemporaryFailure || request.signal.aborted)reconnect()
    else pause("Проверьте доступ и формат данных API")
  } finally {clearTimeout(timeout)}
}
function refresh(){
  stop()
  controller=undefined
  nextDetail=0
  if(!document.hidden&&!paused)void poll()
}
gaming.onchange=()=>{if(!paused)refresh()}
el("retry").onclick=()=>{retries=0;resume()}
function visibleAgain(){
  if(!document.hidden&&recovering)resume()
  else refresh()
}
document.addEventListener("visibilitychange",visibleAgain)
window.addEventListener("pagehide",()=>{stop();controller=undefined})
window.addEventListener("pageshow",visibleAgain)
setInterval(()=>{if(!document.hidden&&mode.selectedIndex===3)theme()},60000)
if(location.protocol==="https:"&&"serviceWorker" in navigator)
  navigator.serviceWorker.register("./sw.js").catch(()=>{el("offline").hidden=false})
const nav=document.querySelector("nav")!
function sizeNavigation(){
  nav.classList.toggle("large",nav.clientWidth<parseFloat(getComputedStyle(root).fontSize)*19)
}
new ResizeObserver(sizeNavigation).observe(el("quick"))
window.addEventListener("resize",sizeNavigation)
sizeNavigation()
