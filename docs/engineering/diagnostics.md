# Diagnostics

Start with the [diagnostic tools](../../scripts/diagnostics/README.md) and [logging decision](../architecture/decisions/0002-runtime-diagnostics-logging.md). Reproduce against an identified commit, record device and scene, then isolate the smallest failing check. Follow the [performance protocol](../validation/performance.md) for frame delivery. Preserve investigation changes for review before reverting. Keep raw logs and captures outside tracked documentation.
