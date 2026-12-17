"""Supervised pilot boundaries with inert fixtures. No real credentials or upstream."""

from concurrent.futures import ThreadPoolExecutor
from hashlib import sha256
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest import TestCase
from unittest.mock import Mock, patch

import relay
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

    def test_four_requests_across_routes_restarts_and_credit_periods(self):
        self.assertEqual(self.ledger.remaining_calls(), 4)
        self.assertTrue(self.ledger.unused_for_probe())
        self.ledger.reserve("turn", self.actor)
        self.assertEqual(self.ledger.remaining_calls(), 1)
        self.clock += 60
        with self.assertRaises(spending.Unfunded):
            self.ledger.reserve("turn", self.actor)
        self.ledger.reserve("authored")
        self.assertEqual(self.ledger.remaining_calls(), 0)
        self.clock += 80000
        self.activate()
        reopened = spending.Ledger(self.db, self.project, lambda: self.clock)
        self.assertEqual(reopened.balance(), spending.CEILING)
        with self.assertRaises(spending.Unfunded):
            reopened.reserve("story", self.actor)

    def test_explicit_batch_does_not_reset_spend_or_previous_usage(self):
        self.ledger.reserve("turn", self.actor)
        before = self.ledger.balance()
        record = spending.record_owner_approval
        with self.assertRaises(spending.Unfunded):
            record(self.ledger, "stale-approval", expected_remaining=2)
        self.assertEqual(self.ledger.remaining_calls(), 1)
        self.assertTrue(record(self.ledger, "headset-001", expected_remaining=1))
        self.assertEqual(self.ledger.remaining_calls(), 4)
        self.assertEqual(self.ledger.balance(), before)
        self.assertFalse(self.ledger.unused_for_probe())
        self.assertEqual(self.ledger.availability("local_audio", self.actor), "ready")
        self.clock += 31
        self.ledger.reserve("local_audio", self.actor)
        self.assertFalse(record(self.ledger, "headset-001", expected_remaining=1))
        reopened = spending.Ledger(self.db, self.project, lambda: self.clock)
        self.assertEqual(reopened.remaining_calls(), 3)
        self.assertEqual(reopened.balance(), before - spending.DIALOGUE)
        self.clock += 80000
        self.activate()
        self.assertEqual(reopened.remaining_calls(), 3)
        reopened.reserve("turn", self.actor)
        with self.assertRaises(spending.Unfunded):
            reopened.reserve("authored")
        self.assertEqual(reopened.remaining_calls(), 0)

    def test_approval_cannot_create_credit_or_exceed_four_under_contention(self):
        self.ledger.reserve("turn", self.actor)
        spending.record_owner_approval(
            self.ledger, "test-owner-2", expected_remaining=1
        )

        def reserve(i):
            try:
                self.ledger.reserve("local_audio", sha256(str(i).encode()).hexdigest())
                return 1
            except spending.Unfunded:
                return 0

        with ThreadPoolExecutor(max_workers=6) as pool:
            self.assertEqual(sum(pool.map(reserve, range(12))), 4)
        self.assertEqual(self.ledger.remaining_calls(), 0)
        self.clock += 80000
        with self.assertRaises(spending.Unfunded):
            spending.record_owner_approval(
                self.ledger, "expired-trial", expected_remaining=0
            )

    def test_two_local_performances_exhaust_the_same_four_upstream_calls(self):
        self.ledger.reserve("local_voice", self.actor)
        self.clock += 31
        self.assertEqual(self.ledger.remaining_calls(), 2)
        with self.assertRaises(spending.Unfunded):
            self.ledger.reserve("turn", self.actor)
        self.ledger.reserve("local_voice", self.actor)
        self.assertEqual(self.ledger.remaining_calls(), 0)
        self.assertEqual(
            self.ledger.balance(),
            spending.CEILING - 2 * (spending.TRANSCRIPTION + spending.DIALOGUE),
        )
        with self.assertRaises(spending.Unfunded):
            self.ledger.reserve("authored")

    def test_parallel_recordings_and_story_share_the_limit(self):
        self.ledger.reserve("story", self.actor)

        def reserve(_):
            try:
                self.ledger.reserve("authored")
                return 1
            except spending.Unfunded:
                return 0

        with ThreadPoolExecutor(max_workers=6) as pool:
            self.assertEqual(sum(pool.map(reserve, range(12))), 3)
        self.assertEqual(self.ledger.remaining_calls(), 0)

    def test_cloud_then_local_audio_availability_never_reopens_spent_calls(self):
        self.assertEqual(self.ledger.availability("turn", self.actor), "ready")
        self.ledger.reserve("turn", self.actor)
        self.assertEqual(self.ledger.availability("turn", self.actor), "spent")
        self.assertEqual(self.ledger.availability("local_audio", self.actor), "ready")
        self.ledger.reserve("local_audio", self.actor)
        self.assertEqual(self.ledger.availability("local_audio", self.actor), "spent")
        self.clock += 90
        with self.assertRaises(spending.Unfunded):
            self.ledger.reserve("local_audio", self.actor)
        self.assertEqual(self.ledger.remaining_calls(), 0)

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
