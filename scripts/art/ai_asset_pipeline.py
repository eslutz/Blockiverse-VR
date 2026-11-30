"""Development-only AI mode for generate-art-assets.py."""

import argparse
import json
import os
import re
import sqlite3
import sys
from decimal import Decimal, InvalidOperation
from pathlib import Path
from uuid import uuid4

from ai_asset_catalog import build_catalog
from ai_image_jobs import (
    ImageRequestError, Ledger, PILOT_BUDGET, PRICES, QUALITIES, SIZES,
    digest, image_library, json_text, load_key, read_reference, request_key, reservation,
)


REPOSITORY = Path(__file__).resolve().parents[2]
WORK = REPOSITORY / ".blockiverse-art"
DIRECTION = Path(__file__).with_name("ai-art-direction.json")
CATEGORIES = ("environment", "tools", "icons")
NAME = r"[a-z0-9_]+"
PROFILES = ("environment_cutout", "inventory_icon", "concept", "tool_albedo")
PILOT_MAX_CANDIDATES = 12


def dollars(microusd):
    return f"${Decimal(microusd) / 1_000_000:.4f}"


def budget_in_microusd(value):
    try:
        amount = Decimal(value)
        if amount.is_finite() and 0 < amount <= 10_000 and amount.as_tuple().exponent >= -2:
            return int(amount * 1_000_000)
    except InvalidOperation:
        pass
    raise argparse.ArgumentTypeError("Use a positive USD amount with at most two decimal places.")


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def check_local_path(path):
    if path.resolve() != path:
        raise ValueError(f"Asset pipeline output must stay in its own directory: {path}")
    return path


def unique_path(path, content):
    check_local_path(path)
    if path.exists():
        if path.read_bytes() != content:
            raise ValueError(f"Candidate cache file differs from the ledger: {path}")
        return
    path.parent.mkdir(parents=True, exist_ok=True)
    scratch = path.parent / f".{uuid4().hex}.tmp"
    try:
        scratch.write_bytes(content)
        try:
            if os.name == "nt":
                scratch.rename(path)  # Windows rename fails if the destination already exists.
            else:
                os.link(scratch, path)
        except FileExistsError:
            if path.read_bytes() != content:
                raise ValueError(f"Candidate cache file differs from the ledger: {path}")
    finally:
        scratch.unlink(missing_ok=True)


def materialize(ledger, job, work):
    record, raw = ledger.candidate(job)
    spec = record["spec"]
    if digest(raw) != record["sha256"]:
        raise ValueError(f"Corrupt ledger image: {job}")
    path = work / "candidates" / spec["category"] / spec["asset_id"] / f"{job}.png"
    unique_path(path, raw)
    unique_path(path.with_suffix(".json"), (json_text(record) + "\n").encode("utf-8"))
    return path, record


def catalog_entries():
    return {(asset["category"], asset["id"]): asset for asset in build_catalog(REPOSITORY)["assets"]}


def asset_for(entries, selector):
    category, separator, asset_id = selector.partition(":")
    if not separator or (category, asset_id) not in entries:
        raise ValueError(f"Unknown asset {selector!r}. Use the manifest and category:canonical_id.")
    return entries[category, asset_id]


def asset_target(asset, profile):
    if asset["category"] == "tools" and profile == "tool_albedo":
        return f"Assets/Blockiverse/Art/Textures/Tools/{asset['id']}.png"
    return asset.get("target")


def selected_assets(args, entries, direction):
    if args.asset:
        return [(asset_for(entries, selector), {}) for selector in dict.fromkeys(args.asset)]
    if args.batch or args.preset:
        batch = read_json(args.batch) if args.batch else direction["presets"][args.preset]
        if not isinstance(batch, list) or not batch:
            raise ValueError("A batch must contain a nonempty JSON array.")
        for item in batch:
            if not isinstance(item, dict) or "asset" not in item or item.keys() - {
                "asset", "prompt", "references", "profile", "catalog_references",
            }:
                raise ValueError("Batch rows require asset and may add prompt, references, profile, or catalog_references.")
            if not isinstance(item["asset"], str):
                raise ValueError("Batch asset must be a category:canonical_id string.")
        return [(asset_for(entries, item["asset"]), item) for item in batch]
    return [
        (asset, {}) for (category, _), asset in entries.items()
        if category == args.category
        and asset.get("selectable", True)
        and (not args.missing_only or asset["missing"])
    ]


def spec_for(asset, options, args, direction, variant, parent):
    category, asset_id = asset["category"], asset["id"]
    if category not in CATEGORIES or not re.fullmatch(NAME, asset_id):
        raise ValueError("Catalog contains an invalid asset identifier.")
    if not asset.get("selectable", True):
        raise ValueError(f"{category}:{asset_id} requires a separate integration or art decision. See the manifest.")
    requested_profile = options.get("profile", args.profile)
    profile = requested_profile or asset["profile"]
    if profile not in PROFILES or (profile != asset["profile"] and not (category == "tools" and profile == "tool_albedo")):
        raise ValueError(f"Unsupported image profile for {category}:{asset_id}: {profile}")
    if profile == "tool_albedo" and args.size != "1024x1024":
        raise ValueError("Tool albedo preparation requires a square image.")
    target = asset_target(asset, profile)
    references = options.get("references", [])
    if not isinstance(references, list) or any(not isinstance(ref, str) for ref in references):
        raise ValueError("Batch references must be an array of path strings.")
    approved = asset.get("references", []) if options.get("catalog_references", args.catalog_references) else []
    paths = [Path(path) for path in approved] + [Path(path) for path in references] + args.reference
    paths = list(dict.fromkeys((REPOSITORY / path).resolve() for path in paths))
    if len(paths) + bool(parent) > 4:
        raise ValueError("Use at most four image references per request.")
    contents = [read_reference(path, REPOSITORY) for path in paths]
    if parent:
        record, raw = parent
        if digest(raw) != record["sha256"]:
            raise ValueError(f"Corrupt ledger image: {record['job']}")
        if max(int(value) for value in record["spec"]["size"].split("x")) > 1536:
            raise ValueError("The saved candidate is too large to use as a reference.")
        contents.insert(0, ({"path": f"candidate:{record['job']}", "sha256": record["sha256"],
                             "media_type": "image/png"}, raw))
    details = options.get("prompt", "")
    if not isinstance(details, str):
        raise ValueError("Batch prompt must be a string.")
    recipe = direction["profiles"][profile]
    prompt_parts = [
        direction["shared"], recipe["prompt"], f"Subject: {asset['name']} ({asset_id}).",
        asset.get("description", ""), details, args.prompt,
        direction["variants"][variant - 1], direction["exclusions"],
    ]
    if parent:
        prompt_parts.append("Refine the first attached image according to the new direction. Preserve the approved design language.")
    prompt = "\n\n".join(str(part) for part in prompt_parts if part)
    if len(prompt.encode("utf-8")) > 4000:
        raise ValueError("The combined prompt must fit within 4000 UTF-8 bytes.")
    return {
        "category": category, "asset_id": asset_id, "profile": profile, "target": target,
        "operation": "edit" if contents else "generate", "parent_job": parent[0]["job"] if parent else None,
        "model": args.model, "quality": args.quality, "size": args.size, "output_format": "png",
        "background": recipe["background"], "round": args.round, "variant": variant, "prompt": prompt,
        "references": [metadata for metadata, _ in contents],
    }, [data for _, data in contents]


def check_job(value):
    if not re.fullmatch(r"[0-9a-f]{64}", value):
        raise argparse.ArgumentTypeError("Use the full 64-character job ID.")
    return value


def generation_plan(args, parent=None):
    direction = read_json(DIRECTION)
    if args.model == "gpt-image-2" and args.quality in ("xhigh", "max"):
        raise ValueError("GPT Image 2 supports low, medium, and high quality.")
    if not re.fullmatch(r"[a-z0-9][a-z0-9_-]{0,39}", args.round):
        raise ValueError("Round must be a lowercase name with up to 40 letters, digits, underscores, or hyphens.")
    entries = catalog_entries()
    if parent:
        source = parent[0]["spec"]
        args.asset = [f"{source['category']}:{source['asset_id']}"]
        args.profile = args.profile or source["profile"]
    selected = selected_assets(args, entries, direction)
    if args.missing_only:
        selected = [(asset, options) for asset, options in selected if asset["missing"]]
    jobs = {}
    for asset, options in selected:
        for variant in range(1, args.variants + 1):
            spec, inputs = spec_for(asset, options, args, direction, variant, parent)
            jobs[request_key(spec)] = (spec, inputs)
    if len(jobs) > PILOT_MAX_CANDIDATES and args.execute and not args.allow_large_batch:
        raise ValueError(f"Over {PILOT_MAX_CANDIDATES} candidates requires approval and --allow-large-batch.")
    return jobs


def job_status(previous, retries):
    if previous is None:
        return "new"
    if previous["status"] == "rate_limited" and previous["attempt_count"] > retries:
        return "retry_limit"
    return previous["status"]


def show_plan(jobs, ledger, budget, retries):
    work = []
    pending = 0
    for job, (spec, _) in jobs.items():
        previous = ledger.latest(job) if ledger else None
        status = job_status(previous, retries)
        reserve = reservation(spec) if status in ("new", "rate_limited") else 0
        pending += reserve
        work.append({"job": job, "status": status, "reserve_usd": dollars(reserve), **spec})
    total = ledger.total() if ledger else 0
    print(json_text({
        "jobs": work, "budget_usd": dollars(budget), "ledger_debit_usd": dollars(total),
        "new_reservations_usd": dollars(pending), "within_budget": total + pending <= budget,
    }))
    return total + pending <= budget


def generate(args, work):
    if args.budget > PILOT_BUDGET and not args.allow_large_batch:
        raise ValueError("A budget above $10 requires approval and --allow-large-batch.")
    ledger_path = check_local_path(work / "ledger.sqlite3")
    parent = None
    if args.command == "refine":
        if not ledger_path.is_file():
            raise ValueError("No candidate ledger exists yet.")
        with Ledger(ledger_path, read_only=True) as ledger:
            # The ledger holds the original even if the preview file was deleted.
            parent = ledger.candidate(args.job)
    jobs = generation_plan(args, parent)
    if ledger_path.is_file():
        with Ledger(ledger_path, read_only=True) as ledger:
            within_budget = show_plan(jobs, ledger, args.budget, args.retries)
    else:
        within_budget = show_plan(jobs, None, args.budget, args.retries)
    if not args.execute or not jobs:
        return
    if not within_budget:
        raise ValueError("The estimated selection would exceed the remaining budget. Select fewer assets or variants.")
    image_library()
    work.mkdir(parents=True, exist_ok=True)
    blocked = []
    with Ledger(ledger_path) as ledger:
        key = None
        for job, (spec, inputs) in jobs.items():
            status = job_status(ledger.latest(job), args.retries)
            if status in ("new", "rate_limited"):
                key = key or load_key(REPOSITORY)
                ledger.generate(job, spec, inputs, key, args.budget, args.retries)
            elif status != "complete":
                blocked.append(f"{job} ({status})")
                continue
            path, record = materialize(ledger, job, work)
            print(f"{job} {dollars(record['cost_microusd'])} {path}")
    if blocked:
        raise ValueError(f"Skipped {len(blocked)} blocked candidate(s). Inspect usage before a new round: {', '.join(blocked)}")


def review(args, work):
    from asset_preparation import make_contact_sheet, stage_candidate

    ledger_path = check_local_path(work / "ledger.sqlite3")
    if not ledger_path.is_file():
        raise ValueError("No candidate ledger exists yet.")
    with Ledger(ledger_path, read_only=True) as ledger:
        if args.command == "approve":
            reviewer = args.reviewer.strip()
            if not reviewer:
                raise ValueError("Provide the name of the human reviewer.")
            path, record = materialize(ledger, args.job, work)
            spec = record["spec"]
            asset = asset_for(catalog_entries(), f"{spec['category']}:{spec['asset_id']}")
            if spec["target"] != asset_target(asset, spec["profile"]):
                raise ValueError("This candidate targets an asset path that changed in the canonical manifest.")
            if spec["profile"] == "concept":
                destination = work / "approved" / "concept" / spec["asset_id"] / args.job
                unique_path(destination / "reference.png", ledger.candidate(args.job)[1])
                receipt = destination / "approval.json"
                approval = {**record, "reviewer": reviewer, "role": "visual_reference"}
                unique_path(receipt, (json_text(approval) + "\n").encode("utf-8"))
            else:
                if not spec["target"]:
                    raise ValueError("No Unity asset path is mapped for this candidate.")
                receipt = stage_candidate(
                    path, check_local_path(work / "approved"), spec["target"], spec["profile"], reviewer, record,
                    expected_source_sha256=record["sha256"],
                )
            print(receipt)
            return
        selected = args.job or [row["job"] for row in ledger.completed_jobs()]
        candidates = []
        for job in dict.fromkeys(selected):
            path, record = materialize(ledger, job, work)
            spec = record["spec"]
            label = f"{spec['asset_id']} / {spec['profile']} / {job[:10]}"
            candidates.append((label, path, spec["profile"]))
        if not candidates:
            raise ValueError("No completed candidates to review.")
        destination = check_local_path(work / "review" / f"{args.name}.png")
        make_contact_sheet(candidates, destination)
        print(destination)
        for label, path, _ in candidates:
            print(f"{label}: {path.stem}")


def add_generation_options(parser, refining=False):
    direction = read_json(DIRECTION)
    if not refining:
        selector = parser.add_mutually_exclusive_group(required=True)
        selector.add_argument("--asset", action="append", metavar="CATEGORY:ID")
        selector.add_argument("--category", choices=CATEGORIES)
        selector.add_argument("--batch", type=Path)
        selector.add_argument("--preset", choices=sorted(direction["presets"]))
        parser.add_argument("--missing-only", action="store_true")
    else:
        parser.add_argument("job", type=check_job)
        parser.set_defaults(missing_only=False)
    parser.add_argument("--model", default=direction["default_model"], choices=PRICES)
    parser.add_argument("--quality", default=direction["default_quality"], choices=QUALITIES)
    parser.add_argument("--size", default="1024x1024", choices=SIZES)
    parser.add_argument("--profile", choices=PROFILES)
    parser.add_argument("--variants", default=1, type=int, choices=range(1, len(direction["variants"]) + 1))
    parser.add_argument("--round", default="initial", help="Reuse a round to resume or name a new round to regenerate.")
    parser.add_argument("--reference", action="append", type=Path, default=[])
    parser.add_argument("--catalog-references", action="store_true")
    parser.add_argument("--prompt", default="", required=refining)
    parser.add_argument("--budget", type=budget_in_microusd, default=PILOT_BUDGET, metavar="USD")
    parser.add_argument("--retries", type=int, choices=range(0, 3), default=1)
    execution = parser.add_mutually_exclusive_group()
    execution.add_argument("--execute", action="store_true", help="Authorize paid Images API requests for this selection.")
    execution.add_argument("--dry-run", action="store_false", dest="execute", help="Show the request plan without API calls (default).")
    parser.set_defaults(execute=False)
    parser.add_argument("--allow-large-batch", action="store_true", help="Confirm approval for a larger batch or budget.")


def main(argv=None):
    parser = argparse.ArgumentParser(prog="generate-art-assets.py ai", description=__doc__)
    commands = parser.add_subparsers(required=True, dest="command")
    manifest = commands.add_parser("manifest", help="Derive the asset manifest from the repository.")
    manifest.add_argument("--category", choices=CATEGORIES)
    manifest.add_argument("--missing-only", action="store_true")
    add_generation_options(commands.add_parser("generate", help="Plan, generate, or resume candidates."))
    add_generation_options(commands.add_parser("refine", help="Edit a saved candidate using an additional prompt."), refining=True)
    commands.add_parser("usage", help="Show local usage, reservations, and request history.")
    preview = commands.add_parser("preview", help="Build a review contact sheet.")
    preview.add_argument("--job", action="append", type=check_job)
    preview.add_argument("--name", default="contact-sheet")
    approve = commands.add_parser("approve", help="Stage one reviewed candidate for explicit Unity integration.")
    approve.add_argument("job", type=check_job)
    approve.add_argument("--reviewer", required=True)
    args = parser.parse_args(argv)

    try:
        if WORK.resolve() != WORK or not WORK.is_relative_to(REPOSITORY / ".blockiverse-art"):
            raise ValueError("The local AI artwork must stay in this checkout's .blockiverse-art directory.")
        if args.command == "manifest":
            catalog = build_catalog(REPOSITORY)
            catalog["assets"] = [
                asset for asset in catalog["assets"] if (not args.category or asset["category"] == args.category)
                and (not args.missing_only or asset["missing"])
            ]
            print(json_text(catalog))
        elif args.command == "usage":
            path = check_local_path(WORK / "ledger.sqlite3")
            report = {"debit_usd": dollars(0), "attempts": []}
            if path.is_file():
                with Ledger(path, read_only=True) as ledger:
                    report = {"debit_usd": dollars(ledger.total()), "attempts": ledger.history()}
            print(json_text(report))
        elif args.command in ("generate", "refine"):
            generate(args, WORK)
        else:
            if args.command == "preview" and not re.fullmatch(r"[a-z0-9][a-z0-9_-]{0,63}", args.name):
                raise ValueError("Contact sheet name must contain only lowercase letters, digits, underscores, or hyphens.")
            review(args, WORK)
    except (ValueError, OSError, sqlite3.Error, ImageRequestError) as error:
        print(f"Asset pipeline: {error}", file=sys.stderr)
        return 1
    return 0
