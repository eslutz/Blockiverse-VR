"""A single development PC owns the credit-period ledger. Amounts are microdollars."""

import argparse
import os
import re
import sqlite3
import time
from contextlib import closing
from datetime import UTC, datetime
from pathlib import Path

CEILING = 25_000_000
# Charge the entire estimate, including on timeouts and refusals. No automatic
# refunds. See README for the request limits and prices behind each ceiling.
SPEECH = 13_000
DIALOGUE = 3_000
TRANSCRIPTION = 2_000
COST = {
    "authored": SPEECH,
    "turn": SPEECH + DIALOGUE + TRANSCRIPTION,
    "story": DIALOGUE,
    "local_voice": DIALOGUE + TRANSCRIPTION,
    "local_audio": DIALOGUE,
}
# A recording or story makes one upstream request. A full exchange uses
# transcription, structured dialogue and one synthesis session. Reserve all
# three even on failure. The PC cast performs the third stage locally.
# With local_audio only the structured response leaves the PC as a request.
# A supervised batch spans credit periods and every voice mode. Only a new
# owner approval starts a batch. Unused calls do not carry over.
PILOT_CALLS = 4
CALLS = {"authored": 1, "story": 1, "turn": 3, "local_voice": 2, "local_audio": 1}
MAX_DAILY = 20
MAX_PERIOD_SECONDS = 32 * 86400
MAX_TURN_SECONDS = 60


class Unfunded(Exception):
    """No permission to make a paid request."""


def utc_epoch(value):
    timestamp = datetime.fromisoformat(value)
    if timestamp.tzinfo is None or timestamp.utcoffset().total_seconds():
        raise ValueError("Supply a UTC timestamp with a Z suffix.")
    return int(timestamp.timestamp())


def ledger_path(path):
    if not Path(path).is_absolute() or Path(path).name == ":memory:":
        raise ValueError(
            "Use the absolute path to the shared persistent SQLite ledger."
        )
    return Path(path).resolve()


def verify_project(project):
    if not re.fullmatch(r"proj_[a-zA-Z0-9_-]{6,100}", project):
        raise ValueError("Supply the dedicated Blockiverse project ID.")


def open_period(path, project, expires, credit_cents, alerts_confirmed, *, now=None):
    """Operator-only activation after verifying the provider project, credit and alerts.

    A repeat activation never resets usage or increases the original limit. A
    replacement credit period cannot be opened while the current one is active.
    """
    now = int(time.time()) if now is None else int(now)
    verify_project(project)
    path = ledger_path(path)
    if (
        not alerts_confirmed
        or not isinstance(credit_cents, int)
        or credit_cents < 1
        or not MAX_TURN_SECONDS < expires - now <= MAX_PERIOD_SECONDS
    ):
        raise Unfunded("Verify remaining credit, expiration and project alerts first.")
    allowed = min(CEILING, credit_cents * 10_000)
    with closing(sqlite3.connect(path, timeout=3)) as db, db:
        db.execute("BEGIN IMMEDIATE")
        db.execute(
            "CREATE TABLE IF NOT EXISTS periods (expires INTEGER PRIMARY KEY, project TEXT NOT NULL,"
            " starts INTEGER NOT NULL, allowance INTEGER NOT NULL, used INTEGER NOT NULL DEFAULT 0,"
            " CHECK(used >= 0 AND used <= allowance AND allowance <= 25000000))"
        )
        db.execute(
            "CREATE TABLE IF NOT EXISTS usage (expires INTEGER, kind TEXT, n INTEGER, "
            " PRIMARY KEY(expires,kind))"
        )
        db.execute(
            "CREATE TABLE IF NOT EXISTS testers (invite TEXT PRIMARY KEY, day TEXT, n INTEGER, last INTEGER)"
        )
        current = db.execute(
            "SELECT project,expires,used FROM periods ORDER BY expires DESC LIMIT 1"
        ).fetchone()
        if current:
            owner, previous, charged = current
            if owner != project or (previous > now and previous != expires):
                raise Unfunded("Cannot replace a project or overlap credit periods.")
            if previous == expires:
                db.execute(
                    "UPDATE periods SET allowance=min(allowance,?) WHERE expires=?",
                    (charged + allowed, expires),
                )
                return
        db.execute(
            "INSERT INTO periods (expires,project,starts,allowance) VALUES (?,?,?,?)",
            (expires, project, now, allowed),
        )


class Ledger:
    def __init__(self, path, project, clock=time.time):
        verify_project(project)
        self.path = ledger_path(path)
        self.project = project
        self.clock = clock

    def connect(self):
        # Never create a new allowance if the configured database disappears.
        return sqlite3.connect(self.path.as_uri() + "?mode=rw", uri=True, timeout=1.5)

    @staticmethod
    def _spent_calls(db):
        spent = 0
        for kind, count in db.execute("SELECT kind,n FROM usage"):
            if kind not in CALLS or type(count) is not int or count < 0:
                raise Unfunded()
            spent += CALLS[kind] * count
        return spent

    @classmethod
    def _remaining_calls(cls, db):
        spent = cls._spent_calls(db)
        # Existing ledgers start at zero. Keep every usage row, billed amount
        # and invite rate limit, even after a new four-call approval.
        baseline = 0
        if db.execute(
            "SELECT 1 FROM sqlite_master WHERE type='table' AND name='pilot_batches'"
        ).fetchone():
            baseline = db.execute(
                "SELECT coalesce(max(spent_before), 0) FROM pilot_batches"
            ).fetchone()[0]
        if type(baseline) is not int or not 0 <= baseline <= spent:
            raise Unfunded()
        return max(0, PILOT_CALLS - (spent - baseline))

    def unused_for_probe(self):
        """The original live simulator probe may never spend a headset batch."""
        with closing(self.connect()) as db:
            return (
                self._spent_calls(db) == 0 and self._remaining_calls(db) == PILOT_CALLS
            )

    def remaining_calls(self):
        with closing(self.connect()) as db:
            return self._remaining_calls(db)

    def availability(self, kind, invite_hash):
        """A non-reserving check before asking for the microphone.

        The transactional reserve still checks every condition at the turn.
        """
        if kind not in ("turn", "local_voice", "local_audio") or not re.fullmatch(
            r"[a-f0-9]{64}", invite_hash
        ):
            raise Unfunded()
        if self.balance() < COST[kind] or self.remaining_calls() < CALLS[kind]:
            return "spent"
        with closing(self.connect()) as db:
            last = db.execute(
                "SELECT day,n,last FROM testers WHERE invite=?", (invite_hash,)
            ).fetchone()
        if last:
            now = int(self.clock())
            if (
                last[0] == datetime.fromtimestamp(now, UTC).date().isoformat()
                and last[1] >= MAX_DAILY
            ):
                return "spent"
        return "ready"

    def reserve(self, kind, invite_hash=None):
        if kind not in COST or ((invite_hash is None) != (kind == "authored")):
            raise Unfunded()
        if invite_hash is not None and not re.fullmatch(r"[a-f0-9]{64}", invite_hash):
            raise Unfunded()
        cost = COST[kind]
        with closing(self.connect()) as db, db:
            db.execute("BEGIN IMMEDIATE")
            now = int(self.clock())
            record = db.execute(
                "SELECT expires,project,starts,allowance,used FROM periods "
                "ORDER BY expires DESC LIMIT 1"
            ).fetchone()
            if record is None:
                raise Unfunded()
            expires, project, starts, allowance, used = record
            if (
                self.project != project
                or not starts <= now < expires - MAX_TURN_SECONDS
                or self._remaining_calls(db) < CALLS[kind]
                or not 0 <= used < used + cost <= allowance <= CEILING
            ):
                raise Unfunded()
            if invite_hash is not None:
                day = datetime.fromtimestamp(now, UTC).date().isoformat()
                old = db.execute(
                    "SELECT day,n,last FROM testers WHERE invite=?", (invite_hash,)
                ).fetchone()
                if old and old[0] == day and old[1] >= MAX_DAILY:
                    raise Unfunded()
                db.execute("DELETE FROM testers WHERE last < ?", (now - 2 * 86400,))
                db.execute(
                    "INSERT INTO testers VALUES (?, ?, ?, ?) ON CONFLICT(invite) DO UPDATE SET "
                    "day=excluded.day,n=excluded.n,last=excluded.last",
                    (
                        invite_hash,
                        day,
                        1 + (old[1] if old and old[0] == day else 0),
                        now,
                    ),
                )
            db.execute(
                "UPDATE periods SET used=used+? WHERE expires=?", (cost, expires)
            )
            db.execute(
                "INSERT INTO usage VALUES (?,?,1) ON CONFLICT(expires,kind) DO UPDATE SET n=n+1",
                (expires, kind),
            )
        return now + MAX_TURN_SECONDS

    def balance(self):
        with closing(self.connect()) as db:
            row = db.execute(
                "SELECT allowance-used FROM periods WHERE project=? AND starts<=? AND expires>? "
                "ORDER BY expires DESC LIMIT 1",
                (self.project, int(self.clock()), int(self.clock()) + MAX_TURN_SECONDS),
            ).fetchone()
            return row[0] if row else 0


def record_owner_approval(ledger, approval_id, *, expected_remaining):
    """Local operator only, after explicit approval. Never called by the relay.

    A retry with the same approval ID cannot renew calls a second time. Refuse
    a stale balance so a concurrent reservation cannot be silently refunded.
    """
    if not re.fullmatch(r"[a-z0-9_-]{8,80}", approval_id):
        raise ValueError("Supply a unique owner approval ID.")
    with closing(ledger.connect()) as db, db:
        db.execute("BEGIN IMMEDIATE")
        now = int(ledger.clock())
        current = db.execute(
            "SELECT expires FROM periods WHERE project=? AND starts<=? AND expires>? "
            "AND used<allowance AND allowance<=? ORDER BY expires DESC LIMIT 1",
            (ledger.project, now, now + MAX_TURN_SECONDS, CEILING),
        ).fetchone()
        if not current:
            raise Unfunded()
        db.execute(
            "CREATE TABLE IF NOT EXISTS pilot_batches (approval TEXT PRIMARY KEY,"
            " approved_at INTEGER NOT NULL, expires INTEGER NOT NULL,"
            " spent_before INTEGER NOT NULL UNIQUE CHECK(spent_before>0),"
            " calls_added INTEGER NOT NULL CHECK(calls_added BETWEEN 1 AND 4))"
        )
        if db.execute(
            "SELECT 1 FROM pilot_batches WHERE approval=?", (approval_id,)
        ).fetchone():
            return False
        remaining = ledger._remaining_calls(db)
        if remaining != expected_remaining or remaining >= PILOT_CALLS:
            raise Unfunded()
        db.execute(
            "INSERT INTO pilot_batches VALUES (?,?,?,?,?)",
            (
                approval_id,
                now,
                current[0],
                ledger._spent_calls(db),
                PILOT_CALLS - remaining,
            ),
        )
        return True


def configured_ledger():
    return Ledger(
        os.environ["BLOCKIVERSE_STORY_DB"], os.environ["BLOCKIVERSE_OPENAI_PROJECT"]
    )


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--verified-credit-cents", type=int)
    parser.add_argument("--expires-utc", type=utc_epoch)
    provider_control = parser.add_mutually_exclusive_group()
    provider_control.add_argument("--confirmed-project-alerts", action="store_true")
    provider_control.add_argument(
        "--confirmed-credit-only",
        action="store_true",
        help="Confirm available credits and that the organization has no API payment method.",
    )
    args = parser.parse_args()
    ledger = configured_ledger()
    if args.verified_credit_cents is not None:
        if args.expires_utc is None:
            parser.error("The benefit expiration is required.")
        open_period(
            ledger.path,
            ledger.project,
            args.expires_utc,
            args.verified_credit_cents,
            args.confirmed_project_alerts or args.confirmed_credit_only,
        )
    print(
        f"Unreserved project budget in the active credit period: USD {ledger.balance() / 1_000_000:.6f}"
    )

    print(f"Upstream calls left for supervised testing: {ledger.remaining_calls()}")
