"""Which work makes a frame late? Compares late frames with the ones on time in a stages run.
Usage: quest_stage_frames.py <label.frames.csv> [leg...]"""
import csv, sys

if len(sys.argv) < 2:
    sys.exit(__doc__)
with open(sys.argv[1], encoding='utf-8') as f:
    table = list(csv.reader(f))
names, legs = table[0][1:], {}
for line in table[1:]:
    legs.setdefault(line[0], []).append([float(x) for x in line[1:]])
counters = ('visualQueue', 'colliderQueue', 'rebuilt', 'cooked', 'columns')
mean = lambda rows, i: sum(r[i] for r in rows) / len(rows) if rows else 0
for leg in sys.argv[2:] or legs:
    rows = legs[leg]
    # A late frame shows one more display interval, so count it from halfway to the next.
    late = [r for r in rows if r[0] > 1.5 * 1000 / 72]
    fine = [r for r in rows if r[0] <= 1.5 * 1000 / 72]
    print(f'\n{leg}: {len(rows)} frames, {len(late)} late. Rebuilt {rows[-1][names.index("rebuilt")]:.0f} chunks, '
          f'cooked {rows[-1][names.index("cooked")]:.0f} colliders, loaded {rows[-1][names.index("columns")]:.0f} columns')
    print(f'{"mean ms a frame":52}{"on time":>9}{"late":>9}{"p95 all":>9}{"frames":>8}')
    for i, name in enumerate(names):
        if name in counters:
            continue
        values = sorted(r[i] for r in rows)
        if values[-1] > 0:
            print(f'{name:52}{mean(fine, i):9.2f}{mean(late, i):9.2f}{values[len(values) * 95 // 100]:9.2f}{sum(v > 0 for v in values):8}')
