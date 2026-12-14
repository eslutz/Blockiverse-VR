"""Check the committed Quest URP resource list before Unity can reserialize it.

Optionally compare a development player's globalgamemanagers.assets, extracted
with the matching Unity WebExtract tool. The binary check targets Unity 6.7.
"""
import argparse
from pathlib import Path
import re
import struct


SOURCE = Path("Assets/UniversalRenderPipelineGlobalSettings.asset")
ESSENTIAL = {
    "UniversalRenderPipelineRuntimeShaders",
    "UniversalRendererResources",
    "UniversalRenderPipelineRuntimeTextures",
    "UniversalRenderPipelineRuntimeXRResources",
    "VrsRenderPipelineRuntimeResources",
    "RenderGraphUtilsResources",
}


def resource_list(text, field):
    pattern = rf"^    {field}:\n      m_List:\n((?:      - rid: -?\d+\n)+)"
    matches = re.findall(pattern, text, re.MULTILINE)
    if len(matches) != 1:
        raise ValueError(f"Missing, ambiguous or empty URP {field}. Check the diff after import.")
    ids = [int(value) for value in re.findall(r"rid: (-?\d+)", matches[0])]
    if len(ids) != len(set(ids)):
        raise ValueError(f"Duplicate reference in {field}.")
    return ids


def runtime_resources(text):
    available = set(resource_list(text, "m_SettingsList"))
    ids = resource_list(text, "m_RuntimeSettings")
    types = {}
    for key, name in re.findall(r"^    - rid: (-?\d+)\n      type: \{class: ([^,\n]+),", text, re.M):
        if int(key) in types:
            raise ValueError(f"Ambiguous URP reference {key}.")
        types[int(key)] = name
    if set(ids) - (available & types.keys()):
        raise ValueError("Runtime settings contain a reference without a corresponding URP setting.")
    runtime = {key: types[key] for key in ids}
    missing = ESSENTIAL.difference(runtime.values())
    if missing:
        raise ValueError("Missing required URP settings: " + ", ".join(sorted(missing)))
    return runtime


def check_player(runtime, data):
    # The development player stores the count and ordered 64-bit managed IDs
    # together. Individual names and IDs can also occur in unrelated type data.
    record = struct.pack(f"<i{len(runtime)}q", len(runtime), *runtime)
    if record not in data or any(name.encode() not in data for name in runtime.values()):
        raise ValueError("The Android player does not match the source URP runtime resource list.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=SOURCE)
    parser.add_argument("--player-data", type=Path, help="Extracted Android globalgamemanagers.assets")
    args = parser.parse_args()
    try:
        runtime = runtime_resources(args.source.read_text(encoding="utf-8-sig"))
        if args.player_data:
            check_player(runtime, args.player_data.read_bytes())
    except (OSError, ValueError, struct.error) as error:
        parser.error(str(error))
    print(f"Checked {len(runtime)} URP runtime resources in " +
          ("source and Android player." if args.player_data else "source."))


if __name__ == "__main__":
    main()
