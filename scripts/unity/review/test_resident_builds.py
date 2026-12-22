"""Negative controls for the paired Quest recording and pilot checks."""

import struct
import tempfile
import unittest
import zipfile
from io import BytesIO
from pathlib import Path
from unittest.mock import patch

import check_resident_builds as check


def key(name):
    return struct.pack("<I", len(name)) + name + bytes(-len(name) % 4)


def entry(name, object_id):
    return key(name) + struct.pack("<iq", 4, object_id)


class PlayerLayoutTests(unittest.TestCase):
    data = "assets/bin/Data/"
    index = data + "globalgamemanagers"
    shared = data + "sharedassets0.assets"
    guid = data + "0123456789abcdef0123456789abcdef"

    def setUp(self):
        self.root = Path(self.enterContext(tempfile.TemporaryDirectory())).resolve()
        self.enterContext(patch.object(check, "GAME", self.root))
        people = self.root / "UI/Resources/People"
        people.mkdir(parents=True)
        documents = self.root / "UI/Documents"
        documents.mkdir()
        (documents / "TestScreen.uxml").touch()
        self.components = (b"NpcRelationshipState BlockiverseInputRig BlockiversePlayerBodyManipulator "
                           b"VoxelWorldRenderer PointerReticle NpcWorldPresenter")
        self.visuals = b"TestScreen bv-station-pin bv-save-list blockiverse_block_atlas"
        speech = b"speech/nell_alder/abc123"
        field = b"fieldsounds/tuftback"
        self.expected = [{speech}, {field}]
        index = entry(speech, 1) + entry(field, 2)
        assets = {}
        for i, (filename, content) in enumerate((
            ("performances.txt", b"nell_alder/abc123 Grateful nod\n"),
            ("stories.json", b'{"version":1}\n'),
            ("speech_timing.bytes", b"BVM1" + bytes(range(128))),
        ), 3):
            (people / filename).write_bytes(content)
            name = Path(filename).stem.encode()
            index += entry(b"people/" + name, i)
            assets[filename] = key(name) + struct.pack("<I", len(content)) + content
        self.files = {
            check.METADATA: self.components,
            self.index: index,
            self.index + ".assets": b"NpcStoryInvite",  # Retained MonoScript name.
            self.shared: self.visuals + assets["performances.txt"] + assets["speech_timing.bytes"],
            self.guid: assets["stories.json"],
        }

    def build(self, files):
        apk = self.root / "player.apk"
        with zipfile.ZipFile(apk, "w", zipfile.ZIP_DEFLATED) as archive:
            for path, data in files.items():
                archive.writestr(path, data)
        return apk

    def verify(self, files):
        check.check_apk(self.build(files), False, self.root / "WebExtract", self.expected)

    def test_compressed_player_still_uses_web_extract_and_checks_cast(self):
        def extract(command, **kwargs):
            bundle = Path(command[1])
            self.assertEqual(bundle.read_bytes(), b"compressed")
            player = bundle.parent / "unpacked"
            player.mkdir()
            (player / "globalgamemanagers").write_bytes(self.files[self.index])
            (player / "resources.assets").write_bytes(self.files[self.shared] + self.files[self.guid])

        files = {check.METADATA: self.components, check.PAYLOAD: b"compressed"}
        with patch.object(check.subprocess, "run", side_effect=extract) as tool:
            self.verify(files)
            tool.assert_called_once()
            self.files[self.guid] = b"stale"
            with self.assertRaisesRegex(ValueError, "stale packaged"):
                self.verify(files)

    def test_missing_pointer_component_or_document_fails(self):
        with self.assertRaisesRegex(ValueError, "Missing linked component"):
            self.verify({**self.files, check.METADATA: self.components.replace(b"PointerReticle", b"")})
        with self.assertRaisesRegex(ValueError, "Missing serialized UI"):
            self.verify({**self.files, self.shared: self.files[self.shared].replace(b"TestScreen", b"")})

    def test_loose_and_numerically_split_players_verify_without_web_extract(self):
        with patch.object(check.subprocess, "run") as extract:
            self.verify(self.files)
            files = self.files.copy()
            for name in (self.index, self.shared):
                content = files.pop(name)
                size = (len(content) + 11) // 12
                # Archive order and lexicographic order both differ from Unity order.
                for i in reversed(range(12)):
                    files[f"{name}.split{i}"] = content[i * size:(i + 1) * size]
            self.verify(files)
            extract.assert_not_called()

    def test_loose_player_requires_complete_current_cast_and_clean_resources(self):
        for name in (self.shared, self.guid):
            stale = self.files[name][:-1] + b"!"
            with self.subTest(stale=name), self.assertRaisesRegex(ValueError, "stale packaged"):
                self.verify({**self.files, name: stale})
        for name in (self.shared, self.guid, self.index + ".assets"):
            files = self.files.copy()
            original = files.pop(name)
            files[name + ".split0"] = original + b"https://127.0."
            files[name + ".split1"] = b"0.1:8746/v1/talk"
            with self.subTest(private=name), self.assertRaisesRegex(ValueError, "private dialogue data"):
                self.verify(files)

    def test_ambiguous_and_malformed_loose_layouts_fail_even_with_valid_cast(self):
        missing = self.files.copy()
        del missing[self.index]
        malformed = self.data + "sharedassets1.assets.split"
        for files in (
            missing,
            {**self.files, check.PAYLOAD: b"bundle"},
            {**self.files, self.index + ".split0": self.files[self.index]},
            {**self.files, self.shared + ".split0": b"other"},
            {**self.files, malformed + "0": b"one", malformed + "2": b"three"},
            {**self.files, malformed + "1": b"two"},
            {**self.files, malformed + "00": b"zero"},
            {**self.files, malformed + "0": b""},
        ):
            with self.subTest(names=list(files)), self.assertRaises(ValueError):
                self.verify(files)

    def test_untrusted_names_are_not_used_as_extraction_paths(self):
        destination = self.root / "extracted"
        destination.mkdir()
        files = {**self.files, self.data + "../escape.assets": b"untrusted"}
        with zipfile.ZipFile(self.build(files)) as archive:
            try:
                check.extract_player(archive, destination, self.root / "WebExtract")
            except ValueError:
                pass  # Rejecting the entry or ignoring it both keep the copy confined.
        self.assertFalse((self.root / "escape.assets").exists())
        self.assertFalse(list(destination.rglob("escape.assets")))


class ResidentBuildTests(unittest.TestCase):
    def test_a_stale_clip_with_the_same_count_fails(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            for key in ("Speech/nell_alder/abc123", "FieldSounds/tuftback"):
                path = root / (key + ".wav")
                path.parent.mkdir(parents=True)
                path.touch()
            keys = check.audio_keys(root)
        def index(old=b"", new=b""):
            return entry(b"Speech/nell_alder/abc123".replace(old, new), 1) + entry(
                b"FieldSounds/tuftback".replace(old, new), 2
            )

        check.check_index(index(), keys)
        for old, new in (
            (b"abc123", b"bc1234"),
            (b"tuftback", b"veilpaw"),
            (b"nell_alder", b"bram_holt"),
        ):
            with (
                self.subTest(key=old),
                self.assertRaisesRegex(ValueError, "Missing 1, stale 1"),
            ):
                check.check_index(index(old, new), keys)

    def test_clip_must_be_a_complete_unique_unity_key_with_a_valid_reference(self):
        clip = b"speech/nell_alder/abc123"
        field = b"fieldsounds/tuftback"
        expected = [{clip}, {field}]
        # The binary IDs 65 and 97 alias each other if case folding changes pointer bytes.
        check.check_index(entry(clip, 65) + entry(field, 97), expected)
        for bad in (
            entry(b"other" + clip, 1), entry(clip + b"-v2", 1), entry(clip + b"/extra", 1),
            entry(clip, 1) + entry(clip, 3), entry(clip, 0), entry(clip, 2),
            entry(clip, 1)[:-1], b"\xff" * 4 + entry(clip, 1)[4:],
        ):
            with self.subTest(key=bad), self.assertRaises(ValueError):
                check.check_index(entry(field, 2) + bad, expected)

    def test_all_active_cues_stories_and_motion_must_match_packed_text_assets(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder).resolve()
            files = {
                "performances.txt": b"nell_alder/abc123 Grateful nod\r\n",
                "stories.json": b'{"version":1}\n',
                "speech_timing.bytes": b"BVM1current\r\n",
            }
            speech = {b"speech/nell_alder/abc123"}
            paths, objects = set(), {}
            for filename, content in files.items():
                (root / filename).write_bytes(content)
                name = Path(filename).stem.encode()
                path = b"people/" + name
                paths.add(path)
                if filename == "performances.txt":
                    content = content.replace(b"\r\n", b"\n")
                objects[path] = key(name) + struct.pack("<I", len(content)) + content

            assets = root / "resources.assets"
            packed = b"".join(objects.values())
            assets.write_bytes(packed)
            check.check_cast_assets(root, paths, speech, root)
            with self.assertRaisesRegex(ValueError, "active speech"):
                check.check_cast_assets(root, paths, {b"speech/nell_alder/changed"}, root)
            for path, obj in objects.items():
                with self.subTest(key=path), self.assertRaisesRegex(ValueError, "Missing People"):
                    check.check_cast_assets(root, paths - {path}, speech, root)
                assets.write_bytes(packed.replace(obj, obj[:-1] + b"X"))
                with self.subTest(stale=path), self.assertRaisesRegex(ValueError, "stale packaged"):
                    check.check_cast_assets(root, paths, speech, root)
                assets.write_bytes(packed)

    def test_private_data_in_unpacked_resources_is_rejected(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder).resolve()
            (root / "resources.assets").write_bytes(b"ordinary")
            (root / "globalgamemanagers.assets").write_bytes(b"NpcStoryInvite")
            check.check_ordinary_resources(root)
            for name in ("sharedassets0.assets", "globalgamemanagers.assets"):
                path = root / name
                path.write_bytes(b"prefab\x00https://127.0.0.1:8746/v1/talk")
                with self.subTest(name=name), self.assertRaisesRegex(ValueError, "private dialogue data"):
                    check.check_ordinary_resources(root)
                path.unlink()

    def test_ordinary_rejects_isolated_invite_relay_and_microphone_residue(self):
        for name, payload in (
            ("classes2.dex", b"Ldev/blockiverse/pilot/PilotMicrophone;"),
            (check.METADATA, b"NpcStoryInvite"),
            (check.METADATA, b"https://127.0.0.1:8746/v1/talk"),
            (check.METADATA, b"https://api.openai.com"),
            (check.METADATA, b"NpcDuplexBuffer"),
            (check.METADATA, b"NpcHoldRecording"),
            ("assets/story-invite.json", b"{}"),
            ("assets/.env.npc-voice.local", b"fixture"),
            ("assets/pilot.sqlite3", b"fixture"),
            ("assets/weights.onnx", b"fixture"),
        ):
            with self.subTest(entry=name, payload=payload), zipfile.ZipFile(BytesIO(), "w") as apk:
                apk.writestr(check.PAYLOAD, b"")
                apk.writestr("classes.dex", b"normal")
                metadata = b"NpcRelationshipState"
                if name == check.METADATA:
                    metadata += payload
                else:
                    apk.writestr(name, payload)
                apk.writestr(check.METADATA, metadata)
                with self.assertRaises(ValueError):
                    check.check_code(apk, private=False)

    def test_private_code_is_complete_or_absent(self):
        for mask in range(8):
            with zipfile.ZipFile(BytesIO(), "w") as apk:
                apk.writestr(check.PAYLOAD, b"")
                apk.writestr(
                    "classes6.dex", check.VAULT.replace(b".", b"/") if mask & 1 else b""
                )
                metadata = b"NpcRelationshipState"
                if mask & 2:
                    metadata += b"NpcMemoryBook"
                if mask & 4:
                    metadata += check.VAULT
                apk.writestr(check.METADATA, metadata)
                for private in (False, True):
                    with self.subTest(mask=mask, private=private):
                        if mask == (7 if private else 0):
                            check.check_code(apk, private)
                        else:
                            with self.assertRaisesRegex(ValueError, "Mismatched"):
                                check.check_code(apk, private)
