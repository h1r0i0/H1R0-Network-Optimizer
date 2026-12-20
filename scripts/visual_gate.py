"""Reject incomplete or inconsistent WPF evidence. A pass cannot grant human signoff."""
from hashlib import sha256
from pathlib import Path
import json
import sys
from PIL import Image, ImageChops

PAIRS = (('F5F4F8','111114'),('EDF5F8','0D151D'),('F1F4F2','141615'))
PAGES = ('Главная','Устройства','Wi-Fi','Оптимизация','OpenWrt','Безопасность','Настройки')


def check(ok, message):
    if not ok:
        raise ValueError(message)


def verify(folder):
    result = []
    geometry = (folder/'geometry.txt').read_text(encoding='utf-8-sig').splitlines()
    check(len(geometry)==42, 'Expected 42 geometry records')
    seen=set()
    for p,pair in enumerate(PAIRS):
        for t,background in enumerate(pair):
            for i,page in enumerate(PAGES):
                name=f'p{p}-t{t}-s{i}.png'
                row=geometry[len(result)]
                check(row.startswith(f'{p} {t} {i} {page} |') and row.endswith('horizontal 0.0'),row)
                check(i or 'scroll 0.0 |' in row,'Home does not fit')
                with Image.open(folder/name) as image:
                    w,h=image.size
                    check(abs(w/h-450/836)<.01, 'Wrong proportions '+name)
                    check(image.convert('RGBA').getpixel((0,0))[3]<20,'Opaque corner '+name)
                    rgb=image.convert('RGB')
                    digest=sha256(rgb.tobytes()).hexdigest()
                    check(digest not in seen,'Duplicate screenshot '+name)
                    seen.add(digest)
                    colors=rgb.getcolors(w*h)
                    base=tuple(bytes.fromhex(background))
                    count=sum(n for n,c in colors if max(abs(x-y) for x,y in zip(c,base))<=1)
                    check(count>w*h*.08 and len(colors)>100,'Empty or wrong palette '+name)
                    region=rgb.crop((int(w*.21),int(h*.22),int(w*.92),int(h*.80)))
                    check(len(region.getcolors(w*h))>100,'Missing content '+name)
                    result.append([name,w,h,digest])
    for label in ('synthetic-lan','missing-lan','devices-1','devices-5','devices-20','devices-50',
                  'expired','access-denied','transition-0','transition-1','transition-2'):
        with Image.open(folder/f'extra-{label}.png') as extra:
            check(extra.size==(w,h), 'Inconsistent geometry '+label)
            check(len(extra.convert('RGB').getcolors(w*h))>100,'Blank state '+label)
    with Image.open(folder/'extra-synthetic-lan.png') as lan, Image.open(folder/'extra-missing-lan.png') as empty:
        chart=(int(w*.24),int(h*.456),int(w*.89),int(h*.514))
        delta=ImageChops.difference(lan.convert('RGB').crop(chart),empty.convert('RGB').crop(chart))
        check(sum(max(pixel)>12 for pixel in (delta.get_flattened_data() if hasattr(delta,"get_flattened_data") else delta.getdata()))>w,'LAN chart did not change')
    print(json.dumps({'frames':len(result),'unique':len(seen),'decision':'STRUCTURAL_CHECKS_PASSED_REVIEW_REQUIRED'}))


if __name__=='__main__':
    verify(Path(sys.argv[1]))
