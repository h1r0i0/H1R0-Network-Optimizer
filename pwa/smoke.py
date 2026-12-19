from browser_fixture import OUTPUT, launch
from playwright.sync_api import sync_playwright
from pathlib import Path
import mimetypes
import json
from urllib.parse import urlparse

def mock(route):
    key = urlparse(route.request.url).path[1:] or "index.html"
    if key.startswith("api/"):
        assert route.request.method == "GET"
        if key=="api/read_wifi":
            return route.fulfill(status=503)
        data = {"read_health":{"cpu":24,"ram":39},"read_devices":[{"name":"Телефон","ip":"192.0.2.3"}],"read_wifi":{"enabled":True},"read_status":{"connected":True,"simulated":True,"rx_bytes":10000,"tx_bytes":1000}}
        route.fulfill(json=data[key[4:]])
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
    page.goto("https://network.invalid/")
    page.wait_for_selector("li")
    for width in [320,360,390,430]:
        page.set_viewport_size({"width":width,"height":844})
        for theme in ["dark","light"]:
            for tab in range(4):
                page.locator("nav button").nth(tab).click()
                assert page.evaluate("document.documentElement.scrollWidth===innerWidth && document.querySelector('main').scrollWidth<=document.querySelector('main').clientWidth")
                page.screenshot(animations="disabled",path=f"{OUTPUT}/{width}-{theme}-{tab}.png")
            page.click("#quick")
    page.locator("nav button").first.click()
    page.evaluate("() => {for(let i=0;i<100;i++)document.querySelector(\"#quick\").click()}")
    assert page.evaluate("document.querySelector(\"#mode\").selectedIndex === 2")
    page.check("#gaming")
    page.get_by_text("Интервал опроса · 3 с",exact=False).wait_for(timeout=2000)
    page.goto("http://network.invalid/")
    page.get_by_text("Требуется HTTPS").wait_for(timeout=2000)
    browser.close()
    print("PASS 32 views, gaming, HTTP refusal")
