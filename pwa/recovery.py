"""Browser-level recovery and circuit-breaker checks against synthetic API responses."""
import json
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
        if state['bad']=='duplicate':
            body=r'{"cpu":95,"\u0043pu":1,"ram":12}'
        if state['bad']=='depth':
            body='{"cpu":10,"ram":12,"extra":[[[[[]]]]]}'
        return route.fulfill(body=body, content_type='text/html' if state['bad']=='mime' else 'application/json',
                             headers={} if state['bad']=='cache' else {'Cache-Control':'no-store'})
    if path == '/api/read_health':
        return route.fulfill(headers={'Cache-Control':'no-store'},status=state['status'], json={'cpu':state['cpu'], 'ram':20,'model':'Lab Router','build':'r1234-abc','uptime_s':3661,'available_kib':32768})
    if path == '/api/read_wifi':
        return route.fulfill(status=503, json={})
    if path == '/api/read_devices':
        return route.fulfill(headers={'Cache-Control':'no-store'}, content_type='application/json', body=json.dumps(state.get('devices',[])))
    if path == '/api/read_status' and state.get('denyStatus'):
        return route.fulfill(status=403,json={})
    if path == '/api/read_status':
        return route.fulfill(headers={'Cache-Control':'no-store'}, json={'connected':None, 'rx_bytes':123, 'tx_bytes':0, 'scope':'lan', **state.get('counters',{})})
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
    page.clock.install(time=1700000000)
    page.clock.pause_at(1700000010)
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
    for bad in ('size','cache','mime','duplicate','depth'):
        state.update(bad=bad)
        before=len(requests)
        page.click('#retry')
        expect(info).to_contain_text('Проверьте формат')
        expect(page.locator('#retry')).to_be_visible()
        page.clock.fast_forward(60000)
        assert len(requests)==before+1
    state.update(bad=None,status=503,cpu=20)
    page.click('#retry')
    expect(info).to_contain_text('повтор через 3 с')
    state.update(status=200,counters=dict(ifindex=4,uptime_s=99,rx_bytes=0))
    page.clock.fast_forward(3000)
    expect(info).to_contain_text('Интервал опроса · 1 с')
    expect(page.locator('#status')).to_have_text('Подключение неизвестно')
    expect(page.locator('#model')).to_have_text('Lab Router')
    expect(page.locator('#health')).to_contain_text('Работает 1 ч 1 мин')
    expect(page.locator('#health')).to_contain_text('Сборка r1234-abc')
    expect(page.locator('#health')).to_contain_text('Доступно 32.0 МиБ')
    for uptime, index, received, expected in [
            (100, 4, 125000, '1'), (101, 4, 375000, '2'), (1, 4, 375000, '—'),
            (2, 4, 500000, '1'), (3, 5, 625000, '—'), (4, 5, 750000, '1'),
            (5, 5, 0, '—')]:
        state.update(counters=dict(ifindex=index, uptime_s=uptime, rx_bytes=received))
        page.clock.fast_forward(1000)
        if expected=='—':
            expect(page.locator('#chartCanvas')).to_be_hidden()
        expect(page.locator('#rx')).to_have_text(expected)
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
    device=dict(name=None, ip='192.0.2.1', mac='02:00:00:00:00:01')
    for invalid in [dict(ifindex=0), dict(uptime_s=315576001), dict(rx_bytes=2**53),
                    dict(connected=1), dict(scope="wan")]:
        state.update(counters=invalid)
        page.clock.fast_forward(1000)
        expect(info).to_contain_text('Проверьте формат')
        expect(page.locator('#retry')).to_be_visible()
        expect(page.locator('#health')).to_have_text('Нет данных')
        state.update(counters={})
        page.click('#retry')
        expect(info).to_contain_text('Интервал опроса')
    for invalid in [dict(ip='192.0.2.256'),dict(ip='192.0.02.1'),dict(mac='not mac'),
                    dict(name='a'*81),dict(name='ab\u202ecd'),dict(online=1)]:
        state.update(devices=[device | invalid])
        page.clock.fast_forward(11000)
        expect(info).to_contain_text('Проверьте формат')
        expect(page.locator('#retry')).to_be_visible()
        expect(page.locator('#devices')).to_have_text('Нет данных')
        state.update(devices=[device])
        page.click('#retry')
        expect(info).to_contain_text('Интервал опроса')
    page.evaluate("window.dispatchEvent(new Event('pagehide'))")
    expect(page.locator('#devices')).to_have_text('Нет данных')
    page.evaluate("window.dispatchEvent(new Event('pageshow'))")
    page.clock.fast_forward(1000)
    expect(page.locator('#devices')).to_contain_text('192.0.2.1')
    expect(page.locator('#count')).to_contain_text('онлайн неизвестно')
    print("PASS counter resets, uptime rollback, changed interface, invalid counters and devices, resume")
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
