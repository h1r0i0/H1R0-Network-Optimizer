from browser_fixture import OUTPUT, launch
from playwright.sync_api import sync_playwright
from pathlib import Path
import mimetypes

from urllib.parse import urlparse

totals=[0,0]
extra=0
def mock(route):
    key = urlparse(route.request.url).path[1:] or "index.html"
    if key.startswith("api/"):
        assert route.request.method == "GET"
        if key=="api/read_wifi":
            return route.fulfill(status=503)
        data = {"read_health":{"cpu":24,"ram":39},"read_status":{"connected":True,"scope":"lan","simulated":True}}
        data["read_devices"]=[
            dict(name=name,ip=f"192.0.2.{i}",mac=f"02:00:00:00:00:{i:02x}",type=kind,online=True)
            for i,(name,kind) in enumerate([("H1R0 PC","pc"),("iPhone 14","phone"),("Android TV","tv"),(None,None)],2)]
        data["read_devices"].extend(dict(name="Клиент "+str(i), ip=f"192.0.2.{i}",
            mac=f"02:00:00:00:00:{i:02x}") for i in range(6,6+extra))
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
                assert page.evaluate("""() => [...document.querySelectorAll('button,summary,input,select')]
                    .filter(e=>e.getClientRects().length).every(e=>e.offsetWidth>=44 && e.offsetHeight>=44)""")
                if tab == 0:
                    if width==390:
                        page.evaluate("""() => {
                            document.body.style.setProperty('--safe-top','47px')
                            document.body.style.setProperty('--safe-bottom','34px')
                        }""")
                        assert page.evaluate("""() => {
                            const box=s=>document.querySelector(s).getBoundingClientRect()
                            return !document.querySelector('main').scrollTop && box('header').top>=47 &&
                                box('.gaming').bottom<=box('nav').top && box('nav button').bottom<=810
                        }"""), page.locator('.gaming').bounding_box()
                        page.screenshot(path=f"{OUTPUT}/390-{theme}-insets.png")
                        page.evaluate("""() => {
                            document.body.style.removeProperty('--safe-top')
                            document.body.style.removeProperty('--safe-bottom')
                        }""")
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
    page.set_viewport_size(dict(width=390,height=844))
    extra=50
    page.clock.fast_forward(20000)
    page.locator("#allDevices").wait_for()
    assert page.locator("summary:visible").count()==3
    assert "онлайн неизвестно" in page.inner_text("#count")
    page.locator("nav button").first.click()
    page.screenshot(path=f"{OUTPUT}/390-preview.png")
    assert page.evaluate("document.querySelector('.gaming').getBoundingClientRect().bottom<=document.querySelector('nav').getBoundingClientRect().top")
    page.locator("#allDevices").press("Enter")
    assert page.locator("summary:visible").count()==54
    assert page.locator("summary").first.evaluate("s=>s===document.activeElement")
    page.keyboard.press("Enter")
    page.locator("summary").last.press("Space")
    assert page.locator("details").last.evaluate("e=>e.open")
    for height in (390,220):
        page.set_viewport_size(dict(width=844,height=height))
        page.evaluate("""() => {
            document.body.style.setProperty('--safe-left','47px')
            document.body.style.setProperty('--safe-right','47px')
        }""")
        page.locator('#settings').click()
        page.locator('#mode').focus()
        page.locator('#mode').scroll_into_view_if_needed()
        assert page.evaluate("""() => {
            const box=s=>document.querySelector(s).getBoundingClientRect()
            return box('main').left>=47 && box('main').right<=797 && box('nav').bottom<=innerHeight+1 &&
                box('#mode').top>=0 && box('#mode').bottom<=box('nav').top+1
        }""")
        page.screenshot(path=f"{OUTPUT}/landscape-{height}.png")
    print("PASS 44px targets, 390x844 simulated insets, 54 devices, keyboard, landscape and short viewport")
    page.goto("http://network.invalid/")
    page.get_by_text("Требуется HTTPS").wait_for(timeout=2000)
    browser.close()
    print("PASS 32 views + 8 scrolled, layout, details, settings, gaming, HTTP refusal")
