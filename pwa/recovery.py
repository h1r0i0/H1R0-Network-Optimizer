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
    if path == '/api/read_health':
        return route.fulfill(status=state['status'], json={'cpu':state['cpu'], 'ram':20,'model':'Lab Router','build':'r1234-abc','uptime_s':3661,'available_kib':32768})
    if path == '/api/read_wifi':
        return route.fulfill(status=503, json={})
    if path == '/api/read_devices':
        return route.fulfill(json=[])
    if path == '/api/read_status':
        return route.fulfill(json={'connected':None, 'rx_bytes':123, 'tx_bytes':0, 'scope':'lan'})
    raise AssertionError(path)


with sync_playwright() as pw:
    browser = launch(pw)
    page = browser.new_page(is_mobile=True,has_touch=True,service_workers='block')
    page.route('**/*', endpoint)
    page.clock.install()
    page.goto('https://network.invalid/')
    info = page.locator('#info')
    for seconds in (3,10,30):
        expect(info).to_contain_text(f'повтор через {seconds} с')
        page.clock.fast_forward(seconds * 1000)
    expect(info).to_contain_text('вручную')
    page.clock.fast_forward(120000)
    assert len(requests) == 4
    for status, cpu, message in [(403,10,'Проверьте доступ'),(200,88,'Перегрузка'),
                                 (200,101,'Проверьте доступ')]:
        state.update(status=status, cpu=cpu)
        before = len(requests)
        page.click('#retry')
        expect(info).to_contain_text(message)
        page.clock.fast_forward(120000)
        assert len(requests) == before + 1
    state.update(status=503,cpu=20)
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
    page.evaluate("window.dispatchEvent(new Event('pagehide'))")
    before = len(requests)
    page.clock.fast_forward(120000)
    assert len(requests) == before
    print('PASS retry intervals, exhaustion, access denial, overload, invalid telemetry, recovery, pagehide')
    browser.close()
