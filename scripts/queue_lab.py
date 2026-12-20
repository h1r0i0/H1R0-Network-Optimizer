"""Measure only an ephemeral loopback. No interface or command supplied by the caller."""
import json
import os
import socket
import statistics
import subprocess
import sys
import threading
import time
from pathlib import Path


def run(*args, check=True):
    return subprocess.run(args, check=check, capture_output=True, text=True)


def pair():
    a,b=(socket.socket(socket.AF_INET, socket.SOCK_DGRAM) for _ in range(2))
    for sock in (a,b):
        sock.bind(('127.0.0.1',0))
        sock.settimeout(.1)
    a.connect(b.getsockname())
    b.connect(a.getsockname())
    return a,b


def trial(load):
    stop=threading.Event()
    tx,rx=pair()
    probe,peer=pair()
    delivered=0
    def receive():
        nonlocal delivered
        while not stop.is_set():
            try:
                delivered+=len(rx.recv(1500))
            except TimeoutError:
                pass
    def echo():
        while not stop.is_set():
            try:
                peer.send(peer.recv(16))
            except TimeoutError:
                pass
    workers=[threading.Thread(target=echo),threading.Thread(target=receive)]
    for worker in workers:
        worker.start()
    start=time.monotonic()
    cpu=time.process_time()
    sent=0
    times=[]
    try:
        # Fixed 1.2 MB upper bound. Independent 4-byte request/reply flow.
        for n in range(50):
            due=start+n*.02
            time.sleep(max(0,due-time.monotonic()))
            if load:
                for _ in range(20):
                    sent+=tx.send(bytes(1200))
            data=n.to_bytes(4,'big')
            when=time.monotonic()
            probe.send(data)
            while (remaining:=.05-(time.monotonic()-when))>0:
                probe.settimeout(remaining)
                try:
                    if probe.recv(16)==data:
                        times.append((time.monotonic()-when)*1000)
                        break
                except TimeoutError:
                    break
        time.sleep(max(0,start+1-time.monotonic()))
        elapsed=time.monotonic()-start
        result=dict(sent=sent,received=delivered,probe_loss=50-len(times),
                    mbps=round(delivered*8e-6/elapsed,3),
                    process_cpu_ms=round((time.process_time()-cpu)*1000,2),
                    median_ms=round(statistics.median(times),3) if times else None,
                    jitter_ms=round(statistics.mean(abs(a-b) for a,b in zip(times,times[1:])),3)
                    if len(times)>1 else None)
        if not load and len(times)<45:
            raise RuntimeError('Unusable baseline')
        return result
    finally:
        stop.set()
        for worker in workers:
            worker.join()
        for sock in (probe,peer,tx,rx):
            sock.close()


def bench():
    import ctypes
    parent=os.stat('/proc/self/ns/net').st_ino
    if ctypes.CDLL(None).unshare(0x40000000)!=0:  # Linux CLONE_NEWNET
        raise SystemExit('Cannot create isolated network')
    if os.stat('/proc/self/ns/net').st_ino==parent or socket.if_nameindex()!=[(1,'lo')]:
        raise SystemExit('Not a new loopback namespace')
    run('ip','link','set','lo','up')
    if 'noqueue' not in run('tc','qdisc','show','dev','lo').stdout:
        raise SystemExit('Not a fresh network namespace')
    for args in [(),('fq_codel',),('cake','bandwidth','5mbit'),('cake','bandwidth','10mbit'),
                 ('tbf','rate','5mbit','burst','64kb','latency','50ms')]:
        name=' '.join(args) or 'noqueue'
        if args and run('tc','qdisc','add','dev','lo','root',*args,check=False).returncode:
            print(json.dumps(dict(queue=name,available=False)))
            continue
        try:
            print(json.dumps(dict(queue=name,available=True,idle=trial(False),loaded=trial(True),
                                  stats=run('tc','-s','qdisc','show','dev','lo').stdout)))
        finally:
            if args:
                run('tc','qdisc','del','dev','lo','root')
                if 'noqueue' not in run('tc','qdisc','show','dev','lo').stdout:
                    raise RuntimeError('Failed to restore lab queue')


if __name__=='__main__':
    if len(sys.argv)==1:
        subprocess.run(['unshare','-Ur',sys.executable,str(Path(__file__).resolve()),'--isolated'],
                       check=True,timeout=70)
    elif sys.argv==[sys.argv[0],'--isolated']:
        bench()
    else:
        sys.exit('No arguments allowed')
