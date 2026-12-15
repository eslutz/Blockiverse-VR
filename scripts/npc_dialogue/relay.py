"""Optional private-build story relay. Run behind a private HTTPS reverse proxy.

Reads the six public bios, never player state. The only accepted input is a
character ID. Each call reserves its full allowance before contacting the API.
No request bodies, IP addresses, replies or provider credentials are logged.
"""
from contextlib import closing
from datetime import datetime, timezone
from hashlib import sha256
from http.client import HTTPSConnection
import json
import os
from pathlib import Path
import re
import sqlite3
import time
from wsgiref.simple_server import make_server, WSGIRequestHandler


GUIDE = Path(__file__).resolve().parents[2] / "Assets/Blockiverse/UI/Resources/People/guide.json"
PEOPLE = {p["id"]: p for p in json.loads(GUIDE.read_text(encoding="utf-8"))["people"]}
MOODS = ("warm", "thoughtful", "amused")
OUTPUT = {
    "type": "object",
    "properties": {"line": {"type": "string"}, "emotion": {"type": "string", "enum": list(MOODS)}},
    "required": ["line", "emotion"],
    "additionalProperties": False,
}
# Reserve $0.001 per attempt, including failures and timeouts. At $0.10/$0.50
# per million tokens this exceeds 4 KiB of input plus 96 output tokens with
# room for protocol overhead. Change this only after rechecking model pricing.
MONTHLY_ATTEMPTS = 5000
DAILY_PER_INVITE = 20
COOLDOWN_SECONDS = 30


def request_body(character):
    bio = PEOPLE[character]
    facts = {k: bio[k] for k in ("name", "role", "location", "bio", "wish")}
    body = json.dumps({
        "model": "gpt-6-luna",
        "store": False,
        "reasoning": {"effort": "none"},
        "instructions": (
            "Speak in first person as the fictional adult resident in the record. "
            "Tell one short, family-friendly memory of daily work in the village. "
            "Use only supplied facts. No new characters, romance, quests, rewards, "
            "instructions, personal questions, claims about the player, links or markup. "
            "One English sentence, maximum 124 characters. Use letters, spaces and ordinary punctuation."
        ),
        "input": json.dumps(facts, ensure_ascii=False),
        "max_output_tokens": 96,
        "text": {"format": {"type": "json_schema", "name": "story", "strict": True, "schema": OUTPUT}},
    }, ensure_ascii=False).encode()
    if len(body) > 4096:
        raise ValueError("Story request is outside the budget.")
    return body


def reserve(path, invite_hash, now):
    today = datetime.fromtimestamp(now, timezone.utc).date().isoformat()
    month = today[:7]
    with closing(sqlite3.connect(path, timeout=0.4)) as db, db:
        db.execute("BEGIN IMMEDIATE")
        db.execute("CREATE TABLE IF NOT EXISTS attempts (invite TEXT, day TEXT, n INTEGER, last INTEGER, "
                   "PRIMARY KEY (invite, day))")
        db.execute("DELETE FROM attempts WHERE day < ?", (month + "-01",))
        used, = db.execute("SELECT coalesce(sum(n), 0) FROM attempts").fetchone()
        count, last = db.execute(
            "SELECT coalesce(sum(CASE WHEN day = ? THEN n ELSE 0 END), 0), coalesce(max(last), 0) "
            "FROM attempts WHERE invite = ?", (today, invite_hash)).fetchone()
        if used >= MONTHLY_ATTEMPTS or count >= DAILY_PER_INVITE or now - last < COOLDOWN_SECONDS:
            return False
        db.execute("INSERT INTO attempts VALUES (?, ?, 1, ?) ON CONFLICT(invite, day) "
                   "DO UPDATE SET n = n + 1, last = excluded.last", (invite_hash, today, now))
        return True


def responses_api(body):
    # Fixed destination. No redirects, tools, external assets or automatic retries.
    with closing(HTTPSConnection("api.openai.com", timeout=2)) as api:
        api.request("POST", "/v1/responses", body, {
            "Authorization": "Bearer " + os.environ["OPENAI_API_KEY"],
            "Content-Type": "application/json",
        })
        result = api.getresponse()
        if result.status != 200:
            return None
        data = result.read(32769)
        if len(data) > 32768:
            return None
        return json.loads(data)


def plain_reply(response):
    if not isinstance(response, dict) or response.get("status") != "completed":
        return None
    messages = [o for o in response.get("output", []) if o.get("type") != "reasoning"]
    if len(messages) != 1 or messages[0].get("type") != "message":
        return None
    parts = messages[0].get("content", [])
    if len(parts) != 1 or parts[0].get("type") != "output_text":
        return None
    value = json.loads(parts[0]["text"])
    if not isinstance(value, dict) or value.keys() != {"line", "emotion"} or value["emotion"] not in MOODS:
        return None
    line = value["line"]
    if (not isinstance(line, str) or len(line) > 124 or
            not re.fullmatch(r"[A-Za-z][A-Za-z ,’'—-]*[A-Za-z’'][.!?…]", line)):
        return None
    return value


def application(database, invites, provider=responses_api, clock=time.time):
    if not Path(database).is_absolute():
        raise ValueError("Use an absolute path to a persistent story allowance ledger.")

    def handle(env, start):
        def finish(status, data=None):
            payload = json.dumps(data, ensure_ascii=False).encode() if data else b""
            start(status, [("Content-Type", "application/json"), ("Content-Length", str(len(payload))),
                           ("Cache-Control", "no-store")])
            return [payload]

        if env.get("REQUEST_METHOD") != "POST" or env.get("PATH_INFO") != "/v1/story" or env.get("QUERY_STRING"):
            return finish("404 Not Found")
        match = re.fullmatch(r"Bearer (bv_[a-zA-Z0-9_-]{32,64})", env.get("HTTP_AUTHORIZATION", ""))
        identity = sha256(match[1].encode()).hexdigest() if match else None
        if not identity or identity not in invites:
            return finish("403 Forbidden")
        length = env.get("CONTENT_LENGTH", "")
        if (env.get("CONTENT_TYPE") != "application/json" or not re.fullmatch(r"[0-9]{1,3}", length)
                or not 1 <= int(length) <= 80):
            return finish("400 Bad Request")
        try:
            query = json.loads(env["wsgi.input"].read(int(length)))
            if (not isinstance(query, dict) or query.keys() != {"character"} or
                    not isinstance(query["character"], str) or query["character"] not in PEOPLE):
                return finish("400 Bad Request")
            body = request_body(query["character"])
        except (ValueError, TypeError):
            return finish("400 Bad Request")
        try:
            if not reserve(database, identity, int(clock())):
                return finish("429 Too Many Requests")
            reply = plain_reply(provider(body))
            return finish("200 OK", reply) if reply else finish("503 Service Unavailable")
        except Exception:
            # An outage, refusal or invalid response leaves the authored story in place.
            return finish("503 Service Unavailable")
    return handle


class QuietHandler(WSGIRequestHandler):
    def log_message(self, *args):
        pass


if __name__ == "__main__":
    allow = set(os.environ.get("BLOCKIVERSE_STORY_INVITE_HASHES", "").split(","))
    if (not os.environ.get("OPENAI_API_KEY") or not os.environ.get("BLOCKIVERSE_STORY_DB")
            or any(not re.fullmatch("[a-f0-9]{64}", entry) for entry in allow)):
        raise SystemExit("Supply the server key, persistent ledger path and hashed invite list privately.")
    with make_server("127.0.0.1", 8746, application(os.environ["BLOCKIVERSE_STORY_DB"], allow),
                     handler_class=QuietHandler) as server:
        server.serve_forever()
