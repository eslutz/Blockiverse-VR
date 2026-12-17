"""Opt-in local HTTPS integration with an ephemeral certificate and a fake voice.

The server, client, allowlist and SQLite ledger live for one test only.
No connection to a model provider. No system certificate installation.
"""

import json
import os
import shutil
import ssl
import subprocess
import tempfile
import threading
import unittest
from base64 import b64decode
from contextlib import closing
from hashlib import sha256
from http.client import HTTPSConnection
from pathlib import Path
from unittest.mock import Mock

import relay
import spending
from test_conversations import LINE, SPEECH, answer, mic_query

OPENSSL = os.environ.get("BLOCKIVERSE_TEST_OPENSSL") or shutil.which("openssl")


@unittest.skipUnless(
    OPENSSL, "Set BLOCKIVERSE_TEST_OPENSSL to enable local TLS validation."
)
class LoopbackTest(unittest.TestCase):
    def test_one_invited_nell_exchange_and_four_call_boundary(self):
        with tempfile.TemporaryDirectory() as temp:
            work = Path(temp)
            chain, key = work / "ephemeral.pem", work / "ephemeral.key"
            subprocess.run(
                [
                    OPENSSL,
                    "req",
                    "-x509",
                    "-nodes",
                    "-newkey",
                    "rsa:2048",
                    "-days",
                    "1",
                    "-subj",
                    "/CN=localhost",
                    "-addext",
                    "subjectAltName=IP:127.0.0.1",
                    "-keyout",
                    str(key),
                    "-out",
                    str(chain),
                ],
                check=True,
                capture_output=True,
                timeout=30,
            )
            now = 1800000000
            ledger = spending.Ledger(work / "test.db", "proj_not_real", lambda: now)
            spending.open_period(
                ledger.path, ledger.project, now + 8000, 20000, True, now=now
            )
            invite = "bv_" + "z" * 32
            provider = Mock()
            provider.transcribe.return_value = "I like lantern making and carving."
            provider.respond.return_value = answer()
            provider.speak.return_value = (LINE, SPEECH)
            app = relay.application(
                ledger, {sha256(invite.encode()).hexdigest()}, provider
            )
            config = {
                "BLOCKIVERSE_STORY_CERT": str(chain),
                "BLOCKIVERSE_STORY_TLS_KEY": str(key),
            }
            trust = ssl.create_default_context(cafile=str(chain))
            with relay.listener(app, config, port=0) as server:
                thread = threading.Thread(
                    target=server.serve_forever,
                    kwargs={"poll_interval": 0.03},
                    daemon=True,
                )
                thread.start()

                def post(token, context=trust, *, send_audio=True):
                    with closing(
                        HTTPSConnection(
                            "127.0.0.1", server.server_port, timeout=5, context=context
                        )
                    ) as client:
                        client.request(
                            "POST",
                            "/v1/talk",
                            json.dumps(mic_query()) if send_audio else b"",
                            {
                                "Content-Type": "application/json",
                                "Authorization": "Bearer " + token,
                            },
                        )
                        response = client.getresponse()
                        self.assertEqual(
                            response.getheader("Cache-Control"), "no-store"
                        )
                        return response.status, response.read()

                try:
                    with self.assertRaises(ssl.SSLCertVerificationError):
                        post(invite, ssl.SSLContext(ssl.PROTOCOL_TLS_CLIENT))
                    # Invalid invitations must be rejected on the headers alone.
                    # A large upload can race the rejection and reset a Windows
                    # TLS client before it can read the 403. The valid exchange
                    # and the budget check below both send the full audio.
                    self.assertEqual(post(invite + "e", send_audio=False), (403, b""))
                    self.assertFalse(provider.method_calls)
                    status, raw = post(invite)
                    self.assertEqual(status, 200)
                    result = json.loads(raw)
                    self.assertEqual(result["character"], "nell_alder")
                    self.assertEqual(b64decode(result["audio"]), SPEECH)
                    self.assertEqual(result["line"], LINE)
                    now += 60
                    self.assertEqual(post(invite), (429, b""))
                    self.assertEqual(len(provider.method_calls), 3)
                    self.assertEqual(ledger.remaining_calls(), 1)
                finally:
                    server.shutdown()
                    thread.join(timeout=5)
