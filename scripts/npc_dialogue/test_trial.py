"""Supervised pilot boundaries with inert fixtures. No real credentials or upstream."""

from contextlib import closing
from concurrent.futures import ThreadPoolExecutor
from hashlib import sha256
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest import TestCase
from unittest.mock import Mock, patch

import relay
import provider
import time
import spending


class TrialTests(TestCase):
    def setUp(self):
        root = self.enterContext(TemporaryDirectory())
        self.db = Path(root) / "ledger.sqlite"
        self.actor = sha256(b"test-invite").hexdigest()
        self.clock = 1_800_000_000
        self.project = "proj_localtest"
        self.activate()
        self.ledger = spending.Ledger(self.db, self.project, lambda: self.clock)

    def activate(self):
        spending.open_period(
            self.db, self.project, self.clock + 79000, 20000, True, now=self.clock
        )

    def test_no_automatic_retry_and_drained_connection_reuse(self):
        with patch.object(provider, "_credential", return_value="test"), \
             patch.object(provider, "HTTPSConnection") as transport, \
             patch.object(provider.select, "select", return_value=([], [], [])):
            client = provider.OpenAI(self.project)
            connection = transport.return_value
            response = connection.getresponse.return_value
            response.status, response.will_close, response.length = 200, False, 0
            response.read.return_value = b'{"status":"completed"}'
            for _ in range(2):
                self.assertEqual(client._post("/v1/responses", b"{}", "application/json", time.time()+3),
                                 {"status": "completed"})
            transport.assert_called_once()
            connection.getresponse.side_effect = ConnectionResetError()
            with self.assertRaises(ConnectionResetError):
                client._post("/v1/responses", b"{}", "application/json", time.time()+3)
            self.assertEqual(connection.request.call_count, 3)
            connection.close.assert_called_once()
            self.assertIsNone(client._api)

    def test_budget_persists_beyond_four_calls(self):
        self.assertTrue(self.ledger.unused_for_probe())
        for _ in range(8):
            self.ledger.reserve("local_audio", self.actor)
        self.ledger.reserve("authored")
        self.ledger.reserve("turn", self.actor)
        reopened = spending.Ledger(self.db, self.project, lambda: self.clock)
        self.assertFalse(reopened.unused_for_probe())
        self.assertEqual(reopened.balance(), 5_000_000 - 8 * 6000 - 13000 - 18000)
        self.activate()
        self.assertEqual(self.ledger.balance(), reopened.balance())
        self.clock += 80000
        self.assertEqual(reopened.balance(), 0)
        self.activate()
        self.assertEqual(reopened.balance(), 5_000_000)
        self.assertFalse(reopened.unused_for_probe())

    def test_simultaneous_requests_cannot_cross_cap(self):
        with closing(self.ledger.connect()) as db, db:
            db.execute("UPDATE periods SET used=4985000")
        def attempt(i):
            try:
                self.ledger.reserve("story", sha256(str(i).encode()).hexdigest())
                return True
            except spending.Unfunded:
                return False
        with ThreadPoolExecutor(max_workers=8) as pool:
            self.assertEqual(sum(pool.map(attempt, range(18))), 5)
        self.assertEqual(self.ledger.balance(), 0)
        self.assertEqual(self.ledger.availability("local_audio", self.actor), "spent")
        with self.assertRaises(spending.Unfunded):
            self.ledger.reserve("authored")

    def test_full_turn_must_fit_and_daily_safety_still_applies(self):
        with closing(self.ledger.connect()) as db, db:
            db.execute("UPDATE periods SET used=4994000")
        self.assertEqual(self.ledger.availability("turn", self.actor), "spent")
        with self.assertRaises(spending.Unfunded):
            self.ledger.reserve("turn", self.actor)
        self.ledger.reserve("local_audio", self.actor)
        self.assertEqual(self.ledger.balance(), 0)

    def test_invite_day_is_independent_of_period(self):
        for _ in range(spending.MAX_DAILY):
            self.ledger.reserve("local_audio", self.actor)
        self.assertEqual(self.ledger.availability("local_audio", self.actor), "spent")
        self.assertGreater(self.ledger.balance(), 0)
        with self.assertRaises(spending.Unfunded):
            self.ledger.reserve("story", self.actor)

    def test_plaintext_wildcard_external_and_partial_tls_bind_fail_before_listening(
        self,
    ):
        with patch.object(relay, "make_server") as listen:
            for host in (
                "192.168.2.25",
                "0.0.0.0",
                "10.1.2.3",
                "203.0.113.10",
                "::",
                "example.invalid",
            ):
                with self.subTest(host=host), self.assertRaises(ValueError):
                    relay.listener(Mock(), {"BLOCKIVERSE_STORY_BIND": host})
            with self.assertRaises(ValueError):
                relay.listener(Mock(), {"BLOCKIVERSE_STORY_CERT": str(self.db)})
            listen.assert_not_called()
            relay.listener(Mock(), {})
            self.assertEqual(listen.call_args.args[:2], ("127.0.0.1", 8746))
