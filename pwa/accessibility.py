"""Check rendered mobile layout, color pairs and motion preference using synthetic responses."""
from pathlib import Path
from browser_fixture import OUTPUT, launch
from playwright.sync_api import sync_playwright
from urllib.parse import urlparse


def route_request(route):
    key = urlparse(route.request.url).path[1:] or 'index.html'
    if key in ('index.html', 'app.js', 'style.css'):
        return route.fulfill(path=Path(key))
    return route.fulfill(status=403, json={})


def luminance(rgb):
    def linear(channel):
        c = channel / 255
        return c / 12.92 if c <= .04045 else ((c + .055) / 1.055)**2.4
    return sum(k * linear(v) for k,v in zip((.2126,.7152,.0722),rgb))


with sync_playwright() as pw:
    browser = launch(pw)
    page = browser.new_page(is_mobile=True,has_touch=True,reduced_motion='reduce', service_workers='block')
    page.route('**/*', route_request)
    page.goto('https://network.invalid/')
    page.locator('#retry').wait_for()
    OUTPUT.mkdir(parents=True, exist_ok=True)
    observed = set()
    for palette in range(3):
        for theme in (1,2):
            page.locator('nav button').last.click()
            page.select_option('#palette',index=palette)
            page.select_option('#mode',index=theme)
            for tab in range(4):
                page.locator('nav button').nth(tab).click()
                pairs = page.evaluate("""() => {
                  const rows=[]
                  for(const node of document.querySelectorAll('h1,h2,p,small,strong,b,label,button,select,li,.speed div')){
                    if(!node.getClientRects().length)continue
                    let parent=node
                    while(getComputedStyle(parent).backgroundColor==='rgba(0, 0, 0, 0)')parent=parent.parentElement
                    const color = x=>x.match(/[0-9]+/g).map(Number)
                    rows.push([color(getComputedStyle(node).color),color(getComputedStyle(parent).backgroundColor)])
                  }
                  return rows
                }""")
                for fg,bg in pairs:
                    a,b = sorted((luminance(fg),luminance(bg)))
                    ratio = (b+.05)/(a+.05)
                    assert ratio >= 4.5, (tab,fg,bg,ratio)
                    observed.add(round(ratio,3))
    assert page.evaluate("getComputedStyle(document.querySelector('input'),'::after').transitionDuration === '0s'")
    print('PASS 6 color schemes, minimum sampled contrast',min(observed),'reduced motion')
    page.evaluate("document.documentElement.style.fontSize='200%'")
    for width in [320,360,390,430]:
        page.set_viewport_size(dict(width=width,height=844))
        for tab in range(4):
            page.locator('nav button').nth(tab).click()
            assert page.evaluate("""() => ['html','main','nav','body'].every(s=>{
              const e=document.querySelector(s)
              return e.scrollWidth<=e.clientWidth+1 && (s==='main'||e.scrollHeight<=e.clientHeight+1)
            })"""), (width,tab)
            if width==320:
                page.screenshot(path=f'{OUTPUT}/large-{tab}.png')
    print('PASS 200% root text, 16 views without outer overflow')
    browser.close()
