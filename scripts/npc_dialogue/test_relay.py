"""Run with python -m unittest discover -s scripts/npc_dialogue. No network or credentials."""

import io
import json
import tempfile
import unittest
from concurrent.futures import ThreadPoolExecutor
from hashlib import sha256
from pathlib import Path
from unittest.mock import Mock, patch

import relay
import spending


def reply(line="I still carry my first lamp.", **fields):
    block = {
        "type": "output_text",
        "text": json.dumps(dict(line=line, emotion="warm", **fields)),
    }
    return {"status": "completed", "output": [{"type": "message", "content": [block]}]}


class StoryTests(unittest.TestCase):
    def setUp(self):
        # The unit-test provider is a mock. Exercise the independent budget
        # limits and full cast beyond the size of the live quality trial.
        self.enterContext(patch.object(spending, "PILOT_CALLS", 1000))
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.db = Path(directory.name) / "allowance.sqlite"
        self.clock = 1784500000
        self.invite = "bv_" + "a" * 32
        self.key = sha256(self.invite.encode()).hexdigest()
        self.provider = Mock()
        self.provider.respond.return_value = reply()
        self.ledger = spending.Ledger(self.db, "proj_testabc", lambda: self.clock)
        self.end = self.clock + 604800
        spending.open_period(
            self.db, self.ledger.project, self.end, 20000, True, now=self.clock
        )
        self.app = relay.application(self.ledger, {self.key}, self.provider)

    def request(self, message=None, **options):
        body = json.dumps(
            {"character": "nell_alder"} if message is None else message
        ).encode()
        env = {
            "CONTENT_LENGTH": str(len(body)),
            "CONTENT_TYPE": "application/json",
            "REQUEST_METHOD": "POST",
            "PATH_INFO": "/v1/story",
            "HTTP_AUTHORIZATION": "Bearer " + self.invite,
            "wsgi.input": io.BytesIO(body),
        }
        env.update(options)
        status = []
        data = self.app(env, lambda code, headers: status.append(int(code.split()[0])))
        return status[0], b"".join(data)

    def test_ten_known_people_only_and_no_invite_forwarding(self):
        self.assertEqual(len(relay.PEOPLE), 10)
        for key in relay.PEOPLE:
            self.clock += 31
            code, body = self.request({"character": key})
            self.assertEqual(code, 200)
            self.assertEqual(set(json.loads(body)), {"line", "emotion"})
            request, deadline = self.provider.respond.call_args.args
            self.assertGreater(deadline, self.clock)
            self.assertLess(len(request), 4096)
            self.assertNotIn(self.invite.encode(), request)
            self.assertFalse(json.loads(request)["store"])
            self.assertEqual(json.loads(request)["text"]["format"]["strict"], True)

    def test_allowance_cannot_be_disabled_by_an_ephemeral_database(self):
        for path in ("", ":memory:", "relative.sqlite"):
            with self.assertRaises(ValueError):
                spending.Ledger(path, self.ledger.project)
        self.assertEqual(self.provider.method_calls, [])

    def test_no_call_for_a_bad_invite_or_freeform_input(self):
        self.assertEqual(self.request(HTTP_AUTHORIZATION="")[0], 403)
        self.assertEqual(self.request(REQUEST_METHOD="GET")[0], 404)
        self.assertEqual(self.request(CONTENT_LENGTH="10000")[0], 400)
        self.assertEqual(self.request({"character": "unknown"})[0], 400)
        self.assertEqual(
            self.request({"character": "kate_rowan", "text": "hello"})[0], 400
        )
        self.assertEqual(self.request({"character": []})[0], 400)
        self.assertEqual(self.request(QUERY_STRING="private")[0], 404)
        self.assertEqual(self.provider.method_calls, [])
        self.assertEqual(self.ledger.balance(), spending.CEILING)

    def test_fail_closed_without_retries_or_effects(self):
        for result in (
            None,
            {"status": "incomplete"},
            {"status": "completed", "output": []},
            {"status": "completed", "output": [{"type": "function_call"}]},
            reply("<i>quiet</i>"),
            reply("x" * 124 + "."),
            reply("hello.world."),
            reply(reward="lamp"),
            reply("Sleep. Now go home!"),
            reply("?!"),
            reply("A story\n"),
        ):
            self.clock += 32
            self.provider.respond.return_value = result
            self.assertEqual(self.request(), (503, b""))
        self.provider.respond.side_effect = TimeoutError()
        self.clock += 32
        self.assertEqual(self.request(), (503, b""))
        # No implicit retry. A subsequent deliberate request can proceed immediately.
        self.assertEqual(self.provider.respond.call_count, 12)
        self.assertEqual(self.request(), (503, b""))
        self.assertEqual(self.provider.respond.call_count, 13)

    def test_last_reservation_is_atomic_across_workers_and_routes(self):
        def reserve(i):
            try:
                self.ledger.reserve(
                    "authored" if i % 2 else "turn",
                    None if i % 2 else sha256(str(i).encode()).hexdigest(),
                )
                return True
            except spending.Unfunded:
                return False

        # Just enough for one turn or one recording. No calendar reset.
        spending.open_period(
            self.db, self.ledger.project, self.end, 2, True, now=self.clock
        )
        with ThreadPoolExecutor(max_workers=6) as pool:
            jobs = list(pool.map(reserve, range(6)))
        self.assertEqual(sum(jobs), 1)
        self.clock += 3600
        self.assertFalse(reserve(2))
        self.clock = self.end + 5
        self.assertFalse(reserve(3))
        spending.open_period(
            self.db, self.ledger.project, self.clock + 4000, 20000, True, now=self.clock
        )
        self.assertTrue(reserve(3))

    def test_daily_and_per_tester_limits_survive_restart(self):
        with patch.object(spending, "MAX_DAILY", 2):
            self.ledger.reserve("story", self.key)
            self.ledger.reserve("turn", self.key)
            self.assertEqual(self.ledger.availability("turn", self.key), "spent")
            ledger = spending.Ledger(self.db, self.ledger.project, lambda: self.clock)
            self.clock += 31
            with self.assertRaises(spending.Unfunded):
                ledger.reserve("story", self.key)
            ledger.reserve("turn", sha256(b"other").hexdigest())
            self.clock += 86400
            ledger.reserve("story", self.key)


if __name__ == "__main__":
    unittest.main()
