# Diagnostics

Start with the [diagnostic tools](../../scripts/diagnostics/README.md). Reproduce against an identified commit, record device and scene, then isolate the smallest failing check. Follow the [performance protocol](../validation/performance.md) for frame delivery. Preserve investigation changes for review before reverting. Keep raw logs and captures outside tracked documentation.


## Runtime logging

Use the Core `BlockiverseLog` facade for local runtime and editor logs.
Informational logs are enabled in the editor and development builds by
default. Warnings and errors go to the local player log.

Use `BlockiverseTrace` for high-volume gameplay timelines. Enable it only
in editor or development builds via `Blockiverse.Diagnostics.VerboseTraceEnabled`
or the `enable-verbose-trace` marker under the persistent data Diagnostics
directory. It writes rolling JSONL there. Keep log summaries sanitized and
exclude full save paths, device or player identifiers, join codes, voice,
chat, credentials and inventory contents. See
[Addendum I](../architecture/addenda/I-platform-services-privacy.md) for
diagnostics privacy and support exports.
