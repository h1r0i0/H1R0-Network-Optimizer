"""Browser-level recovery and circuit-breaker checks against synthetic API responses."""
from pathlib import Path
from urllib.parse import urlparse
from browser_fixture import OUTPUT, launch
from playwright.sync_api import sync_playwright, expect

state = {'status':503, 'cpu':10}
requests = []


def endpoint(route):
    path = urlparse(route.request.url).path
    if not path.startswith('/api/'):
        filename = path[1:] or 'index.html'
        if filename in ('index.html', 'style.css', 'app.js', 'app.webmanifest'):
            return route.fulfill(path=Path(filename))
        return route.abort()
    requests.append(path)
    if path == '/api/read_health' and state.get('bad'):
        body = '{"cpu":5,"ram":12}' + (' ' * 65536 if state['bad']=='size' else '')
        return route.fulfill(body=body, content_type='text/html' if state['bad']=='mime' else 'application/json',
                             headers={} if state['bad']=='cache' else {'Cache-Control':'no-store'})
    if path == '/api/read_health':
        return route.fulfill(headers={'Cache-Control':'no-store'},status=state['status'], json={'cpu':state['cpu'], 'ram':20,'model':'Lab Router','build':'r1234-abc','uptime_s':3661,'available_kib':32768})
    if path == '/api/read_wifi':
        return route.fulfill(status=503, json={})
    if path == '/api/read_devices':
        return route.fulfill(headers={'Cache-Control':'no-store'}, content_type='application/json', body='[]')
    if path == '/api/read_status' and state.get('denyStatus'):
        return route.fulfill(status=403,json={})
    if path == '/api/read_status':
        return route.fulfill(headers={'Cache-Control':'no-store'}, json={'connected':None, 'rx_bytes':123, 'tx_bytes':0, 'scope':'lan'})
    raise AssertionError(path)


with sync_playwright() as pw:
    browser = launch(pw)
    page = browser.new_page(is_mobile=True,has_touch=True,service_workers='block')
    page.route('**/*', endpoint)
    page.add_init_script("""
        window.attempts=0
        window.aborts=0
        const realFetch=window.fetch
        window.fetch=(url,options)=>{
          if(String(url).startsWith("/api/")){
            window.attempts++
            if(window.hold){
              return new Promise((resolve,reject)=>{
                options.signal.addEventListener("abort",()=>{
                  window.aborts++
                  reject(new DOMException("aborted","AbortError"))
                },{once:true})
              })
            }
          }
          return realFetch(url,options)
        }
    """)
    page.clock.install()
    page.goto('https://network.invalid/')
    info = page.locator('#info')
    expect(info).to_contain_text('повтор через 3 с')
    page.evaluate("""() => {
      for(let i=0;i<10;i++){
        window.dispatchEvent(new Event('pagehide'))
        window.dispatchEvent(new Event('pageshow'))
      }
    }""")
    assert page.evaluate('attempts') == 1, 'Visibility bypassed backoff'
    for seconds in (3,10,30):
        expect(info).to_contain_text(f'повтор через {seconds} с')
        page.clock.fast_forward(seconds * 1000)
    expect(info).to_contain_text('вручную')
    page.clock.fast_forward(120000)
    assert len(requests) == 4
    for status, cpu, message in [(401,10,'Вход отклонён'),(403,10,'Нет разрешения'),(200,88,'Перегрузка'),
                                 (200,101,'Проверьте формат')]:
        state.update(status=status, cpu=cpu)
        before = len(requests)
        page.click('#retry')
        expect(info).to_contain_text(message)
        page.clock.fast_forward(120000)
        assert len(requests) == before + 1
    for bad in ('size','cache','mime'):
        state.update(bad=bad)
        before=len(requests)
        page.click('#retry')
        expect(info).to_contain_text('Проверьте формат')
        page.clock.fast_forward(60000)
        assert len(requests)==before+1
    state.update(bad=None,status=503,cpu=20)
    page.click('#retry')
    expect(info).to_contain_text('повтор через 3 с')
    state.update(status=200)
    page.clock.fast_forward(3000)
    expect(info).to_contain_text('Интервал опроса · 1 с')
    expect(page.locator('#status')).to_have_text('Подключение неизвестно')
    expect(page.locator('#model')).to_have_text('Lab Router')
    expect(page.locator('#health')).to_contain_text('Работает 1 ч 1 мин')
    expect(page.locator('#health')).to_contain_text('Сборка r1234-abc')
    expect(page.locator('#health')).to_contain_text('Доступно 32.0 МиБ')
    state.update(denyStatus=True)
    page.clock.fast_forward(1000)
    expect(info).to_contain_text('Нет разрешения')
    expect(page.locator('#model')).to_have_text('Роутер')
    for field in ('health','devices','wifi','status'):
        expect(page.locator('#'+field)).to_have_text('Нет данных')
    expect(page.locator('#rx')).to_have_text('—')
    before=len(requests)
    page.clock.fast_forward(60000)
    assert len(requests)==before
    state.update(denyStatus=False)
    page.click('#retry')
    expect(info).to_contain_text('Интервал опроса · 1 с')
    attempts = page.evaluate('attempts')
    page.evaluate("""() => {
      const box = document.querySelector('#gaming')
      for(let i=0;i<31;i++)box.click()
    }""")
    assert page.evaluate('attempts') == attempts, 'Gaming switch caused network burst'
    page.clock.fast_forward(3000)
    expect(info).to_contain_text('Интервал опроса · 3 с')
    assert page.evaluate('attempts') == attempts+1, 'Unnecessary detail refresh'
    page.evaluate('window.hold=true')
    page.clock.fast_forward(3000)
    held = page.evaluate('attempts')
    page.evaluate("window.dispatchEvent(new Event('pagehide'))")
    expect(page.locator('#model')).to_have_text('Роутер')
    expect(page.locator('#health')).to_have_text('Нет данных')
    expect(page.locator('#rx')).to_have_text('—')
    assert page.evaluate('aborts') == 1, 'Pending fetch was not cancelled'
    page.clock.fast_forward(60000)
    assert page.evaluate('attempts') == held
    page.evaluate("window.dispatchEvent(new Event('pageshow'))")
    page.clock.fast_forward(6000)
    expect(info).to_contain_text('повтор через 3 с')
    assert page.evaluate('aborts') == 2, 'Timeout failed to cancel fetch'
    page.evaluate("window.dispatchEvent(new Event('pagehide'))")
    before = len(requests)
    page.clock.fast_forward(120000)
    assert len(requests) == before
    print('PASS retry intervals, exhaustion, 401/403, mid-session revocation, cleared telemetry, overload, bounded no-store JSON, backoff, 31 switches, cancellation, timeout, pagehide')
    browser.close()
