# Optional private story test

The normal Quest build, public game servers and all quests use authored dialogue. This experiment adds one optional line about a resident’s daily life. It cannot set quest progress, grant items, learn about the player, enable Kate’s playful exchanges, or replace the [field guide](../../docs/living-settlements/README.md).

The [two-way voice expansion](../../docs/field-guide/expansion.md#two-way-voice-for-named-characters) builds on this experiment. Push-to-talk, spoken replies and caption bubbles are planned additions.

## Access

1. Use a separate development build with `BLOCKIVERSE_PRIVATE_DIALOGUE` defined, or use that define in the editor. Leave the define out of ordinary builds. The executable also checks that this is a solo session with a current live adult result and an entitled account.
2. Give each test player a separate random invite. Use the prefix `bv_` and e.g. 32 random bytes encoded as unpadded URL-safe base64. Keep the raw value private. Store only its lowercase SHA-256 hex digest on the service.
3. Privately provision a UTF-8 file named `story-invite.json` in `BlockiversePlayerStorage.Root` (normally `Application.persistentDataPath`). It must fit in 1 KiB. The following example uses an invalid hostname and placeholder. Never put a key, invite, or provisioned file in Assets, the repository, a build or logs.

```json
{
  "endpoint": "https://example.invalid/v1/story",
  "invite": "bv_REPLACE_WITH_THE_INDIVIDUAL_INVITE"
}
```

4. In person, open **Connections → Online story** and read the disclosure. **Ask once** sends one request. **Cancel** leaves dialogue offline. Closing the screen cancels the pending client request. Delete the file and revoke the corresponding hash for a departing tester. A change in the allowlist requires restarting the service.

## Local service

`relay.py` uses Python 3 and the standard library. Keep the repository’s six [character records](../../Assets/Blockiverse/UI/Resources/People/guide.json) available relative to the script. For a separately authorized private trial, configure the host process with the following values outside the project.

| Environment variable | Server-only setting |
| --- | --- |
| `OPENAI_API_KEY` | A key for a dedicated test project with billing controls. |
| `BLOCKIVERSE_STORY_DB` | Absolute path to a persistent SQLite file. Use one shared ledger on one host. |
| `BLOCKIVERSE_STORY_INVITE_HASHES` | Comma-separated allowlist of lowercase 64-character hex digests. |

`python scripts/npc_dialogue/relay.py` listens on loopback port 8746. Use a private HTTPS reverse proxy for the single `POST /v1/story` route, with certificate validation, a short request timeout, no redirects, small request limits, and no logging of headers, addresses, payloads or replies. The built-in server is for supervised testing only. Restrict access to the ledger, which holds per-invite usage totals and last request times. The service removes earlier months when it records a request in a new month.

The relay accepts only a known character ID in the body. Its request to the [Responses API](https://developers.openai.com/api/reference/resources/responses/methods/create/) uses selected public character facts, fixed instructions, no tools, `store: false` and [structured output](https://developers.openai.com/api/docs/guides/structured-outputs/). Neither the invite nor any player-provided story text goes into this request. The client accepts a single plain sentence of at most 124 characters with one of three allowed moods. A refused request, outage, timeout or invalid response falls back to the resident’s authored quote. Format checks do not guarantee narrative quality. Review responses during supervised trials.

## Limits and verification

Every attempted upstream call first consumes a reservation, including on failure. Allow one attempt every 30 seconds, 20 per UTC day per invite, and 5,000 per UTC month in total. With a 4 KiB request limit, 96 output tokens and the reviewed [GPT-6 Luna rates](https://developers.openai.com/api/docs/models/gpt-6-luna), the local estimate reserves $0.001 per attempt, or $5 per month. This is an estimate for this one service. Recheck model rates and provider-side spending controls before enabling it. Deleting the ledger or running multiple independent copies invalidates the shared count.

Run `python -B -m unittest discover -s scripts/npc_dialogue` without credentials. The provider in these tests is a stub. The Unity `NpcGuideTests` exercise the client’s endpoint and response checks.
