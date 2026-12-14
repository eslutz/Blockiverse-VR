"""Regression checks for global settings after a fresh Unity import."""
from pathlib import Path
import re
import struct
import unittest

from check_urp_resources import SOURCE, check_player, runtime_resources


class UrpResources(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.text = (Path(__file__).resolve().parents[3] / SOURCE).read_text(encoding="utf-8-sig")
        cls.runtime = runtime_resources(cls.text)

    def test_empty_runtime_list_fails_even_with_all_definitions(self):
        before, rest = self.text.split("    m_RuntimeSettings:\n")
        cleared = re.sub(r"^      m_List:\n(?:      - rid: -?\d+\n)+", "      m_List: []\n", rest)
        with self.assertRaisesRegex(ValueError, "m_RuntimeSettings"):
            runtime_resources(before + "    m_RuntimeSettings:\n" + cleared)

    def test_missing_xr_or_vrs_reference_fails(self):
        for name in ("UniversalRenderPipelineRuntimeXRResources", "VrsRenderPipelineRuntimeResources"):
            with self.subTest(name=name):
                key = next(k for k, value in self.runtime.items() if value == name)
                before, rest = self.text.split("    m_RuntimeSettings:\n")
                with self.assertRaisesRegex(ValueError, name):
                    runtime_resources(before + "    m_RuntimeSettings:\n" + rest.replace(f"      - rid: {key}\n", ""))

    def test_unresolved_or_duplicate_runtime_reference_fails(self):
        before, rest = self.text.split("    m_RuntimeSettings:\n")
        for key in (-1, next(iter(self.runtime))):
            with self.subTest(key=key), self.assertRaises(ValueError):
                runtime_resources(before + "    m_RuntimeSettings:\n" +
                                  rest.replace("      m_List:\n", f"      m_List:\n      - rid: {key}\n", 1))

    def test_class_names_and_unordered_ids_cannot_stand_in_for_the_runtime_list(self):
        names = b"\0".join(name.encode() for name in self.runtime.values())
        ids = b"".join(struct.pack("<q", key) for key in self.runtime)
        count = struct.pack("<i", len(self.runtime))
        check_player(self.runtime, names + count + ids)
        for data in (names + ids, names + count + ids[8:] + ids[:8], count + ids):
            with self.assertRaises(ValueError):
                check_player(self.runtime, data)


if __name__ == "__main__":
    unittest.main()
