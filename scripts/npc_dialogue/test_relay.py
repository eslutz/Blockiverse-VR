"""Run with python -m unittest discover -s scripts/npc_dialogue. No network or credentials."""
from concurrent.futures import ThreadPoolExecutor
from hashlib import sha256
import io
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import Mock, patch

import relay


def reply(line="I still carry my first lamp.", **fields):
    block = {"type": "output_text", "text": json.dumps(dict(line=line, emotion="warm", **fields))}
    return {"status": "completed", "output": [{"type": "message", "content": [block]}]}


class StoryTests(unittest.TestCase):
    def setUp(self):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.db = Path(directory.name) / "allowance.sqlite"
        self.clock = 1784500000
        self.invite = "bv_" + "a" * 32
        self.key = sha256(self.invite.encode()).hexdigest()
        self.provider = Mock(return_value=reply())
        self.app = relay.application(self.db, {self.key}, self.provider, lambda: self.clock)

    def request(self, message=None, **options):
        body = json.dumps({"character": "nell_alder"} if message is None else message).encode()
        env = {"CONTENT_LENGTH": str(len(body)), "CONTENT_TYPE": "application/json",
               "REQUEST_METHOD": "POST", "PATH_INFO": "/v1/story",
               "HTTP_AUTHORIZATION": "Bearer " + self.invite, "wsgi.input": io.BytesIO(body)}
        env.update(options)
        status = []
        data = self.app(env, lambda code, headers: status.append(int(code.split()[0])))
        return status[0], b"".join(data)

    def test_six_known_people_only_and_no_invite_forwarding(self):
        self.assertEqual(len(relay.PEOPLE), 6)
        for key in relay.PEOPLE:
            self.clock += 31
            code, body = self.request({"character": key})
            self.assertEqual(code, 200)
            self.assertEqual(set(json.loads(body)), {"line", "emotion"})
            request, = self.provider.call_args.args
            self.assertLess(len(request), 4096)
            self.assertNotIn(self.invite.encode(), request)
            self.assertFalse(json.loads(request)["store"])
            self.assertEqual(json.loads(request)["text"]["format"]["strict"], True)

    def test_allowance_cannot_be_disabled_by_an_ephemeral_database(self):
        for path in ("", ":memory:", "relative.sqlite"):
            with self.assertRaises(ValueError):
                relay.application(path, {self.key}, self.provider)
        self.provider.assert_not_called()

    def test_no_call_for_a_bad_invite_or_freeform_input(self):
        self.assertEqual(self.request(HTTP_AUTHORIZATION="")[0], 403)
        self.assertEqual(self.request(REQUEST_METHOD="GET")[0], 404)
        self.assertEqual(self.request(CONTENT_LENGTH="10000")[0], 400)
        self.assertEqual(self.request({"character": "unknown"})[0], 400)
        self.assertEqual(self.request({"character": "kate_rowan", "text": "hello"})[0], 400)
        self.assertEqual(self.request({"character": []})[0], 400)
        self.assertEqual(self.request(QUERY_STRING="private")[0], 404)
        self.provider.assert_not_called()
        self.assertFalse(self.db.exists())

    def test_fail_closed_without_retries_or_effects(self):
        for result in (None, {"status": "incomplete"}, {"status": "completed", "output": []},
                       {"status": "completed", "output": [{"type": "function_call"}]},
                       reply("<i>quiet</i>"), reply("x" * 124 + "."), reply("hello.world."), reply(reward="lamp"),
                       reply("Sleep. Now go home!"), reply("?!"), reply("A story\n")):
            self.clock += 32
            self.provider.return_value = result
            self.assertEqual(self.request(), (503, b""))
        self.provider.side_effect = TimeoutError()
        self.clock += 32
        self.assertEqual(self.request(), (503, b""))
        self.assertEqual(self.request(), (429, b""))
        self.assertEqual(self.provider.call_count, 12)

    def test_one_monthly_reservation_even_across_workers(self):
        with patch.object(relay, "MONTHLY_ATTEMPTS", 1):
            with ThreadPoolExecutor(max_workers=4) as pool:
                jobs = list(pool.map(lambda i: relay.reserve(self.db, str(i), self.clock), range(4)))
            self.assertEqual(sum(jobs), 1)
            self.assertFalse(relay.reserve(self.db, self.key, self.clock + 3600))
            self.assertTrue(relay.reserve(self.db, self.key, self.clock + 32 * 86400))

    def test_daily_and_per_tester_limits_survive_restart(self):
        with patch.object(relay, "DAILY_PER_INVITE", 2):
            self.assertTrue(relay.reserve(self.db, self.key, self.clock))
            self.assertFalse(relay.reserve(self.db, self.key, self.clock + 5))
            self.assertTrue(relay.reserve(self.db, self.key, self.clock + 32))
            self.assertFalse(relay.reserve(self.db, self.key, self.clock + 66))
            self.assertTrue(relay.reserve(self.db, "other", self.clock + 66))
            self.assertTrue(relay.reserve(self.db, self.key, self.clock + 86400))


if __name__ == "__main__":
    unittest.main()
