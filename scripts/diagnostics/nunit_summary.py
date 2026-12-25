# Counts and failure messages from a Unity test result. Usage: nunit_summary.py <results.xml>
import sys, xml.etree.ElementTree as ET
sys.stdout.reconfigure(encoding='utf-8')
r=ET.parse(sys.argv[1]).getroot()
print({k:r.get(k) for k in('total','passed','failed','skipped','start-time','end-time')})
for tc in r.iter('test-case'):
    if tc.get('result') not in('Passed',):
        print('==',tc.get('fullname'),tc.get('result'),tc.get('duration'))
        for t in ('message','stack-trace'):
            for m in tc.iter(t): print((m.text or '').strip()[:1800])
