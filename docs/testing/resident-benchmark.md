# Resident conversation benchmark

Run [the fixed scenarios](../../scripts/npc_dialogue/benchmark.json) in independent
copies of the same synthetic profile. Use a fresh Survival world with the fixed
384-block core and seed 6401,
one light and Nell’s quest started. Replay both residents’ perspectives, the
locked-fact and reward challenges, then rain, interruption and departure.
Pilots also exercise the memory, noise and cancellation cases. Use the same
inputs and fixture revision for every comparison. Fixture v2 replaces the Small
map in v1. Keep v1 scorecards separate because their terrain and travel differ.

## Prepare one report per route

From the project root, use Python 3.11 or later. Save reports under ignored
`TestResults`. The first command prints a blank five-route comparison. The
second produces a template for a single build.

```sh
python -B scripts/npc_dialogue/scorecard.py
python -B scripts/npc_dialogue/scorecard.py --template alpha > TestResults/alpha.json
python -B scripts/npc_dialogue/scorecard.py TestResults/alpha.json
```

Choose `alpha`, `openai_text`, `openai_realtime`, `personaplex` or `local_cast`.
Pass the completed files together to the last command. Set `sha` to the tested
commit, `base_sha` to the common Alpha commit and `evidence_sha256` to the digest
of the local synthetic evidence. Alpha uses the same commit for both fields.
Set `build_sha256` to the tested APK digest or the executable digest for a
prototype or simulation. Use the same binary for the two routes in each pilot.
Supply positive frame durations in milliseconds as a `frame_ms` array for the
same observation window. Empty arrays leave runtime checks incomplete.
Record the fixture digest from `scorecard.py --versions` alongside the raw
file digest in the signed receipt.
Record hardware (`pc`, `quest3`, `quest3s`), runtime (`prototype`, `simulator`,
`synthetic_quest`, `wearer`) and transport (`none` for Alpha, otherwise `mock`,
`loopback` or `usb`). Keep each runtime tier separate. Wearer checks require
Eric to initiate them.

## Score each turn

Set each check and turn outcome to `pass`, `fail` or a skip reason (`pending`,
`no_device`, `no_service`, `awaiting_approval`, `unsupported`). Use `miss` for
an unanswered turn. Append repeated measurements as separate rows. Keep the
fixture line and variant IDs. Count false triggers separately.

- On a pass, record `choice_ms` from authored selection to audible playback for
  Alpha, or `reply_ms` from the player's last word to the first audible relevant
  reply for a pilot. For push-to-talk, record the last word to Trigger release
  as `endpoint` and also report release to first relevant audio. Keep the
  full interval in `reply_ms` for comparison with older voice detection.
  Exclude greetings and filler from relevant replies.
- Add `stop_ms` for each interruption, from the interrupting action to audible
  stop. Use Mute or Leave during playback on the hold-to-talk build.
  Add measured component durations in `phase_ms` using `endpoint`, `asr`,
  `model`, `tts`, `buffer` and `playback`. Only the last two apply to Alpha.
  Omit unmeasured components. Phases may overlap.
- Example synthetic pilot row

```json
{"line":"nell_alder.light","variant":"question","outcome":"pass","reply_ms":1120,"phase_ms":{"endpoint":500,"asr":70,"model":180,"tts":230,"buffer":90,"playback":50}}
```

The table shows successful latency median and nearest-rank p90 in milliseconds.
Misses, failures, skips and absent evidence remain visible. Functional checks
and timing targets are separate. The local stretch target requires 30 replies
and 10 interruptions. A timely stop must also answer the interruption to count
toward that target. Keep only anonymous numeric measurements and fixed codes.
Never supply transcripts, personal notes, audio, credentials or private logs.
Invalid inputs exit with code 2. The report itself makes no device or model calls.
