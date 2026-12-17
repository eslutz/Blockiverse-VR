"""Private Alpha owner review. Windows user-bound DPAPI, no raw audio."""
import ctypes as c
import json
import os
import time
from pathlib import Path


class Blob(c.Structure):
    _fields_ = [("size", c.c_uint32), ("data", c.c_void_p)]


def protect(data, decrypt=False):
    source = c.create_string_buffer(data)
    original = Blob(len(data), c.addressof(source))
    result = Blob()
    api = c.windll.crypt32
    transform = api.CryptUnprotectData if decrypt else api.CryptProtectData
    if not transform(c.byref(original), None, None, None, None, 1, c.byref(result)):
        raise c.WinError()
    try:
        return c.string_at(result.data, result.size)
    finally:
        c.windll.kernel32.LocalFree(c.c_void_p(result.data))


def recent(folder):
    for path in folder.glob("*.dpapi"):
        if path.stat().st_mtime < time.time() - 7 * 86400:
            path.unlink(missing_ok=True)
        else:
            yield path


def writer(root):
    def persist(character, player, resident, memory, timings):
        if not (root / "review.enabled").is_file():
            return
        folder = root / "review"
        folder.mkdir(exist_ok=True)
        list(recent(folder))
        record = dict(utc=time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
                      character=character, player=player, resident=resident,
                      proposed_kind=memory, recognition_ms=timings[0],
                      dialogue_ms=timings[1], voice_ms=timings[2])
        (folder / f"{time.time_ns()}.dpapi").write_bytes(protect(json.dumps(record).encode()))
    def save(*args):
        try:
            persist(*args)
        except OSError:
            print("Pilot review storage unavailable.", flush=True)
    return save


if __name__ == "__main__":
    directory = Path(os.environ["LOCALAPPDATA"]) / "BlockiverseVR" / "NpcVoicePilot" / "review"
    for entry in sorted(recent(directory)):
        print(protect(entry.read_bytes(), True).decode())
