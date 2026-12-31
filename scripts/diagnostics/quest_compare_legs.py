"""Compare the legs of several route runs. Usage: quest_compare_legs.py <receipt.json>..."""
import json, sys

runs = [json.load(open(p, encoding='utf-8'))['legs'] for p in sys.argv[1:]]
if not runs:
    sys.exit(__doc__)
for i, path in enumerate(sys.argv[1:]):
    print(f'run {i + 1}: {path}')
print('each run: fps, frame interval p99 ms, strict over-budget share, longest strict over-budget run, app CPU p95 ms')
for name in [leg['name'] for leg in runs[0]]:
    row = []
    for legs in runs:
        leg = next((x for x in legs if x['name'] == name), None)
        row.append('-'.center(34) if leg is None else
                   f"{leg['fps']:5.1f} {leg['intervalMs']['p99']:5.1f} {leg['overBudget'] / leg['frames']:6.1%} "
                   f"{leg['longestMissStreak']:5} {leg['cpuFrameMs']['p95']:5.1f}  ")
    print(f'{name:17}', '| '.join(row))
