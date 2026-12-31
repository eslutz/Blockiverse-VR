"""Compare work on rows with long intervals against the remaining rows of a stages run.
Usage: quest_stage_frames.py <label.frames.csv> [leg...]"""
import csv
import json
from pathlib import Path
import sys

from quest_delivery import LONG_INTERVAL_MS, active_samples, validate_intervals

if len(sys.argv) < 2:
    sys.exit(__doc__)
with open(sys.argv[1], encoding='utf-8-sig') as f:
    table = list(csv.reader(f))
if len(table) < 2 or table[0][:2] != ['leg', 'interval']:
    sys.exit('Expected stage samples with leg and interval columns')
names, legs = table[0][1:], {}
current = None
for line in table[1:]:
    if len(line) != len(table[0]) or not line[0]:
        sys.exit('Incomplete stage sample')
    if line[0] != current:
        current = line[0]
        if current in legs:
            sys.exit(f'Noncontiguous stage samples for {current}')
        legs[current] = []
    legs[current].append([float(x) for x in line[1:]])
counters = ('visualQueue', 'colliderQueue', 'rebuilt', 'cooked', 'columns', 'elapsed',
            'eyeX', 'eyeY', 'eyeZ', 'immersed', 'fluidFamily', 'liveBubbles',
            'allocatedBytes', 'viewportScale', 'drawCalls', 'batches', 'setPass', 'triangles')
receipt = Path(sys.argv[1]).with_suffix('').with_suffix('.json')
reports = {}
if receipt.is_file():
    with receipt.open(encoding='utf-8-sig') as f:
        info = json.load(f)
    if info['status'] != 'complete':
        sys.exit(f'Incomplete measurement: {info["status"]}')
    if list(legs) != [x['name'] for x in info['legs']]:
        sys.exit("Missing or reordered legs in raw data")
    reports = {x['name']: x for x in info['legs']}
    for name, report in reports.items():
        validate_intervals(receipt.name, report, [row[0] for row in legs[name]])


def describe_peak(rows, report):
    # Correlate from the records. The largest PlayerLoop reading and the longest interval
    # can arrive on different rows. Neither is a promise about when a timing sample lands.
    interval = max(range(len(rows)), key=lambda i: rows[i][0])
    seconds = (rows[interval - 1][names.index("elapsed")] if interval and "elapsed" in names
               else sum(row[0] for row in rows[:interval]) / 1000)
    print(f'Longest interval {rows[interval][0]:.3f} ms at sample {interval}, about {seconds:.2f}s into leg')
    for key in ('PlayerLoop', 'cpu'):
        if key not in names:
            continue
        column = names.index(key)
        sample = max(range(len(rows)), key=lambda i: rows[i][column])
        row = dict(zip(names, rows[sample]))
        if row[key] <= 0:
            continue
        print(f'  Peak {key} {row[key]:.3f} ms at sample {sample} (offset {sample - interval:+d})')
        if key != 'PlayerLoop':
            continue
        if 'WaitForJobGroupID' in row:
            print(f'  Job wait on peak loop row {row["WaitForJobGroupID"]:.3f} ms (inclusive)')
        if 'eyeX' in row:
            print(f'  Eye ({row["eyeX"]:.2f}, {row["eyeY"]:.2f}, {row["eyeZ"]:.2f}), '
                  f'immersed {row["immersed"]:g}, fluid {row["fluidFamily"]:g}, bubbles {row["liveBubbles"]:g}')
        peak = report.get('slowestLoop')
        if not peak:
            continue
        index = peak['sample']
        if (report['frames'] != len(rows) or not 0 <= index < len(rows)
                or abs(rows[index][column] - peak['ms']) > .001 or abs(row[key] - peak['ms']) > .001):
            sys.exit('Receipt and raw loop samples disagree')
        stages = zip(peak['names'], peak['durationsMs'], strict=True)
        for name, ms in sorted(stages, key=lambda pair: -pair[1]):
            if ms >= .1:
                print(f'  sample {index} {name}: {ms:.3f} ms')


mean = lambda rows, i: sum(r[i] for r in rows) / len(rows) if rows else 0
for leg in sys.argv[2:] or legs:
    rows = legs[leg]
    long_rows = [r for r in rows if r[0] > LONG_INTERVAL_MS]
    other = [r for r in rows if r[0] <= LONG_INTERVAL_MS]
    count = reports[leg]['overBudget'] if leg in reports else 'unavailable'
    print(f'\n{leg}: {len(rows)} frames, over budget (receipt) {count}, '
          f'{len(long_rows)} long interval{"s" if len(long_rows) != 1 else ""} (>{LONG_INTERVAL_MS:.3f} ms)')
    if all(k in names for k in ('rebuilt', 'cooked', 'columns')):
        print(f'Rebuilt {rows[-1][names.index("rebuilt")]:.0f} chunks, '
              f'cooked {rows[-1][names.index("cooked")]:.0f} colliders, loaded {rows[-1][names.index("columns")]:.0f} columns')
    if 'Blockiverse.Npc.Advance' in names:
        column = names.index('Blockiverse.Npc.Advance')
        n, p95 = active_samples(r[column] for r in rows)
        if n:
            print(f'  NPC decisions p95 {p95:.3f} ms across {n} nonzero samples')
    describe_peak(rows, reports.get(leg, {}))
    for key in ('allocatedBytes', 'viewportScale', 'drawCalls', 'batches', 'setPass', 'triangles'):
        if key in names:
            values = sorted(row[names.index(key)] for row in rows if row[names.index(key)] >= 0)
            if values:
                print(f'  {key} median {values[len(values)//2]:g} p95 {values[len(values)*95//100]:g} max {values[-1]:g}')
    print(f'{"mean ms a frame":52}{"other":>9}{"long":>9}{"p95 all":>9}{"frames":>8}')
    for i, name in enumerate(names):
        if name in counters:
            continue
        values = sorted(r[i] for r in rows)
        if values[-1] > 0:
            print(f'{name:52}{mean(other, i):9.2f}{mean(long_rows, i):9.2f}{values[len(values) * 95 // 100]:9.2f}{sum(v > 0 for v in values):8}')
