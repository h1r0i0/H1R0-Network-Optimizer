from browser_fixture import OUTPUT, launch
from playwright.sync_api import sync_playwright
from pathlib import Path
import mimetypes

from urllib.parse import urlparse

totals=[0,0]
def mock(route):
    key = urlparse(route.request.url).path[1:] or "index.html"
    if key.startswith("api/"):
        assert route.request.method == "GET"
        if key=="api/read_wifi":
            return route.fulfill(status=503)
        data = {"read_health":{"cpu":24,"ram":39},"read_status":{"connected":True,"scope":"lan","simulated":True}}
        data["read_devices"]=[
            dict(name=name,ip=f"192.0.2.{i}",type=kind,online=True)
            for i,(name,kind) in enumerate([("H1R0 PC","pc"),("iPhone 14","phone"),("Android TV","tv"),(None,None)],2)]
        data["read_status"].update(rx_bytes=totals[0],tx_bytes=totals[1],model="Демо-роутер")
        route.fulfill(headers={'Cache-Control':'no-store'}, json=data[key[4:]])
    elif Path(key).is_file():
        route.fulfill(path=key,content_type=mimetypes.guess_type(key)[0])
    else:
        route.abort()

OUTPUT.mkdir(parents=True, exist_ok=True)
with sync_playwright() as pw:
    browser=launch(pw)
    page=browser.new_page(is_mobile=True,has_touch=True,color_scheme="dark",service_workers="block")
    page.route("**/*",mock)
    page.set_default_timeout(6000)
    page.clock.install(time=1700000000)
    page.clock.pause_at(1700000010)
    page.goto("https://network.invalid/")
    page.wait_for_selector("#dot[data-state=ok]")
    for i,rate in enumerate([110,180,145,320,270,420,310,350,240,470,380,500,310,450,390,487]):
        totals[0]+=rate*500000
        totals[1]+=(20+i*3)*500000
        page.clock.fast_forward(4000)
        page.locator("#tx",has_text=str(20+i*3)).wait_for()
    assert page.inner_text("#count")=="4 онлайн"
    page.wait_for_selector("li")
    for width in [320,360,390,430]:
        page.set_viewport_size({"width":width,"height":844})
        for theme in ["dark","light"]:
            for tab in range(4):
                page.locator("nav button").nth(tab).click()
                assert page.evaluate("document.documentElement.scrollWidth===innerWidth && document.querySelector('main').scrollWidth<=document.querySelector('main').clientWidth")
                page.screenshot(animations="disabled",path=f"{OUTPUT}/{width}-{theme}-{tab}.png")
                if tab == 0:
                    assert page.evaluate("""() => {
                        const box = s => document.querySelector(s).getBoundingClientRect()
                        const left = box('.speed div'), right = box('.speed div:last-child')
                        const order=['header','.router','.list','.game']
                        return left.top===right.top && Math.abs(left.width-right.width)<1 &&
                            box('#chartCanvas').height>0 && box('#chartCanvas').top>=left.bottom &&
                            order.every((s,i)=>!i||box(s).top>=box(order[i-1]).bottom) &&
                            box('main').bottom<=box('nav').top+1
                    }""")
                    page.locator('main').evaluate('node => node.scrollTop=node.scrollHeight')
                    assert page.evaluate("document.querySelector('.game').getBoundingClientRect().bottom<=document.querySelector('nav').getBoundingClientRect().top")
                    page.screenshot(animations="disabled",path=f"{OUTPUT}/{width}-{theme}-bottom.png")
            page.click("#quick")
    page.locator("nav button").first.click()
    page.evaluate("() => {for(let i=0;i<100;i++)document.querySelector(\"#quick\").click()}")
    assert page.evaluate("document.querySelector(\"#mode\").selectedIndex === 2")
    page.locator("summary").first.click()
    page.locator("details[open] small").last.wait_for()
    page.click("#settings")
    page.locator("#palette").wait_for()
    page.locator("nav button").first.click()
    page.check("#gaming")
    page.clock.fast_forward(1000)  # Apply the preference at the next scheduled poll.
    page.get_by_text("Интервал опроса · 3 с",exact=False).wait_for(timeout=2000)
    page.goto("http://network.invalid/")
    page.get_by_text("Требуется HTTPS").wait_for(timeout=2000)
    browser.close()
    print("PASS 32 views + 8 scrolled, layout, details, settings, gaming, HTTP refusal")
