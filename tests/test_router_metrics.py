"""Feed synthetic Linux counters to the unmodified awk expressions in the CGI."""
from pathlib import Path
import json
import subprocess
import tempfile
import unittest


class Metrics(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        (self.root / 'net').mkdir()
        # Replace constant file paths in a test-only copy, not runtime overrides.
        script = Path('router/api').read_text().replace('/proc/', './')
        script = script.replace('/tmp/dhcp.leases','./leases').replace('/sbin/ip','./ip').replace('/usr/sbin/iw','./iw')
        script = script.replace('/sys/class/net/br-lan/ifindex','./ifindex')
        script = script.replace('/tmp/sysinfo/model','./model').replace('/etc/openwrt_version','./build')
        script = script.replace('head -n 1 ./stat', 'head -n 1 ./first', 1)
        (self.root / 'api').write_text(script)
        (self.root / 'first').write_text('cpu  10 0 0 30 0 0 0 0 0 0\n')
        (self.root / 'stat').write_text('cpu  20 0 0 60 0 0 0 0 0 0\n')
        (self.root / 'meminfo').write_text('MemTotal: 1000 kB\nMemAvailable: 600 kB\n')

    def metric(self, action, failed=False):
        env = dict(SERVER_ADDR='192.168.1.1', SERVER_PORT='8443',
                   HTTP_REFERER='https://192.168.1.1:8443/', HTTP_HOST='192.168.1.1:8443',
                   HTTP_ACCEPT='application/json', HTTPS='on', REMOTE_USER='h1r0-reader',
                   REQUEST_METHOD='GET', REQUEST_URI='/api/read_' + action)
        response = subprocess.run(['sh','api'], cwd=self.root, env=env, text=True,
                                  check=True, capture_output=True, timeout=2)
        head, body = response.stdout.split('\n\n')
        self.assertIn('Cache-Control: no-store', head)
        if failed:
            self.assertIn('503', head)
            self.assertEqual(json.loads(body), {})
        else:
            self.assertNotIn('Status:', head)
        return json.loads(body)

    def test_cpu_and_ram(self):
        self.assertEqual(self.metric('health'), dict(cpu=25, ram=40, available_kib=600))
        (self.root / 'meminfo').write_text('MemTotal: 1000 kB\n')
        self.metric('health', failed=True)

    def test_optional_identity_and_uptime(self):
        (self.root / 'model').write_text('Lab Router (rev. 2)\n')
        (self.root / 'build').write_text('r1234-abc\n')
        (self.root / 'uptime').write_text('90061.95 25.22\n')
        self.assertEqual(self.metric('health'), dict(cpu=25,ram=40,available_kib=600,
            model='Lab Router (rev. 2)',build='r1234-abc',uptime_s=90061))
        for invalid in ['"quoted"', 'a'*81, '$(false)', 'id;uname', 'path/to/file']:
            for name in ('model','build','uptime'):
                (self.root / name).write_text(invalid)
            self.assertEqual(self.metric('health'),dict(cpu=25,ram=40,available_kib=600))

    def test_malformed_memory(self):
        (self.root / 'meminfo').write_text('MemTotal: 1000 kB\nMemAvailable: -5 kB\n')
        self.metric('health', failed=True)

    def test_no_cpu_delta(self):
        (self.root / 'stat').write_bytes((self.root / 'first').read_bytes())
        self.metric('health', failed=True)

    def test_direction_and_missing_bridge(self):
        dev = self.root / 'net/dev'
        dev.write_text('wan: 1000 0 0 0 0 0 0 0 99\n')
        self.metric('status', failed=True)
        dev.write_text('br-lan: 123 0 0 0 0 0 0 0 987\n')
        self.assertEqual(self.metric('status'), dict(rx_bytes=987, tx_bytes=123,
                                                     connected=None, scope='lan'))

    def test_counter_identity(self):
        (self.root/'net/dev').write_text('br-lan: 23 0 0 0 0 0 0 0 67\n')
        (self.root/'uptime').write_text('90.75 112.9\n')
        (self.root/'ifindex').write_text('8\n')
        self.assertEqual(self.metric('status'),dict(rx_bytes=67,tx_bytes=23,connected=None,
                                                    scope='lan',ifindex=8,uptime_s=90))

    def test_neighbours(self):
        arp = self.root / 'net/arp'
        line = '192.0.2.1 0x1 0x2 02:00:00:00:00:01 * br-lan\n'
        arp.write_text(line + line.replace('br-lan','wan') + line.replace('0x2','0x0'))
        self.assertEqual(self.metric('devices'), [dict(ip='192.0.2.1',mac='02:00:00:00:00:01',name=None)])
        arp.write_text(line*257)
        self.metric('devices', failed=True)

    def test_wireless(self):
        wireless = self.root / 'net/wireless'
        wireless.write_text('header\nheader\n')
        self.metric('wifi', failed=True)
        wireless.write_text('header\nheader\nwlan0: 0000\n')
        self.assertEqual(self.metric('wifi'), {'enabled':True})
    def test_wan_port_is_separate(self):
        (self.root/'net/dev').write_text('wan: 100 1 4 0 0 0 0 0 200 1 9 0 0 0 0 0\n')
        self.assertEqual(self.metric('health')['wan_port'],dict(rx=100,tx=200,rx_errors=4,tx_errors=9))
        self.metric('status',failed=True)

    def test_correlated_names_and_ipv6(self):
        arp='192.0.2.1 0x1 0x2 02:00:00:00:00:01 * br-lan\n'
        (self.root/'net/arp').write_text(arp*2)
        (self.root/'leases').write_text('4102444800 02:00:00:00:00:01 192.0.2.1 Lab-TV *\n')
        ip=self.root/'ip'
        ip.write_text('#!/bin/sh\necho 2001:db8::1 lladdr 02:00:00:00:00:01 REACHABLE\n')
        ip.chmod(0o700)
        self.assertEqual(self.metric('devices'),[dict(ip='192.0.2.1',mac='02:00:00:00:00:01',
                                                     name='Lab-TV',reachable_v6='2001:db8::1')])
        for bad in ['1 02:00:00:00:00:01 192.0.2.1 Old','0 02:00:00:00:00:02 192.0.2.1 Wrong',
                    '0 02:00:00:00:00:01 192.0.2.1 "abc"']:
            (self.root/'leases').write_text(bad+' *\n')
            self.assertIsNone(self.metric('devices')[0]['name'])

    def test_ap_metadata(self):
        (self.root/'net/wireless').write_text('header\nheader\n')
        iw=self.root/'iw'
        iw.write_text("""#!/bin/sh
echo 'Interface phy0-ap0
 ssid Lab-5
 type AP
 channel 36 (5180 MHz), width: 80 MHz, center1: 5210 MHz
 txpower 15.50 dBm
Interface phy1-sta0
 type managed
 ssid ignore
 channel 1 (2412 MHz), width: 20 MHz'
""")
        iw.chmod(0o700)
        self.assertEqual(self.metric('wifi'),dict(enabled=True,radios=[
            dict(ssid='Lab-5',mhz=5180,channel=36,width=80,dbm=15.5)]))
