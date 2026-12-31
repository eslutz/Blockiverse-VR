"""Say which view and look of a probe each picture from quest-pictures.sh shows.
Usage: quest_name_pictures.py <probe log> <picture folder> [--rename]
A look starts up to a second before its "map" line. Pictures near a change are listed as unclear."""
import os, re, sys

def seconds(h, m, s): return int(h) * 3600 + int(m) * 60 + float(s)

if len(sys.argv) < 3:
    sys.exit(__doc__)
looks = []
for line in open(sys.argv[1], encoding='utf-8', errors='replace'):
    m = re.search(r'(\d\d):(\d\d):(\d\d\.\d+).*\[ReviewRoute\] map (\S+/\S+) terrain', line)
    if m: looks.append((seconds(*m.groups()[:3]), m.group(4)))
if not looks:
    sys.exit('No looks in this log.')
for name in sorted(os.listdir(sys.argv[2])):
    m = re.fullmatch(r'(\d\d)(\d\d)(\d\d)\.png', name)
    if not m: continue
    at = seconds(*m.groups())
    found = 'unclear'
    for i, (start, look) in enumerate(looks):
        # The picture is taken within about two seconds after its name was chosen.
        end = looks[i + 1][0] - 1 if i + 1 < len(looks) else start + 7
        if start <= at and at + 2 <= min(end, start + 8): found = look
    print(name, found)
    if '--rename' in sys.argv and found != 'unclear':
        os.rename(os.path.join(sys.argv[2], name), os.path.join(sys.argv[2], f"{found.replace('/', '_')}_{name}"))
