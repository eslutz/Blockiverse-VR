"""Assemble the player guide and searchable Unity pages from one game export.

Run Blockiverse.Editor.FieldGuideExport.Export first. Use --check in validation
to compare the registry and authored pages with their generated counterparts.
"""

import argparse
import hashlib
import json
import re
import sys
from collections import defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
DOC = ROOT / "docs/field-guide"
UI = ROOT / "Assets/Blockiverse/UI/Resources"
OUTPUT = UI / "People/reference.json"
MARK = "<!-- Game registry -->"
SECTIONS = {
    "people": "People",
    "villagers": "Villagers",
    "hostiles": "Hostiles",
    "land-animals": "Land animals",
    "water-animals": "Water animals",
    "air-animals": "Flying animals",
    "underwater-vegetation": "Underwater plants",
    "crops": "Crops",
    "wild-plants": "Wild plants",
    "terrain-and-fluids": "Terrain and fluids",
    "mineral-deposits": "Mining",
    "wood-and-plant-materials": "Wood and fiber",
    "raw-materials": "Raw materials",
    "crafting-materials": "Crafting materials",
    "planting-stock": "Planting stock",
    "proposed-materials": "Local materials",
    "harvests": "Harvests and ingredients",
    "crafting": "Recipes",
}

DESCRIPTIONS = {
    "reedwood_spade": "An early digging tool for soil, sand, gravel and snow. Use it to lift mature root crops.",
    "flint_spade": "A longer-lasting spade for harvesting root crops, gathering clay or clearing snow.",
    "snow_block": "Pack loose Snowpack into a full building block.",
    "garden_compost": "Apply one measure to a growing bed. The plant advances at its next suitable growth check.",
    "garden_kit": "Aim at the middle of three open, moist Tended Soil blocks to plant Copperroot, Brushbean and Loomflax together.",
    "raw_morsel": "Mash a Brushbean and a Copperroot together. Shape the mix into a portion for the fire. Owen also trades for berries.",
    "cooked_morsel": "Cook a portion from your Prep Board or Owen’s provisions over a Campfire or a lit Fireplace.",
    "reed_fiber": "Split harvested Loomflax into fiber for cords and trades.",
    "brook_ribbon": "Prepare planting stock for a shallow freshwater bed.",
    "silt_fan": "Raise a new fan from a mature clipping in still freshwater.",
    "leafmoss": "Press a harvested aquatic mat into a leafy building block.",
    "brine_glaze": "Fire the glaze in a kiln before adding it to a finished tile.",
    "glazed_tile": "Finish a fired tile with glaze at a Build Table.",
    "painted_tile": "Fire a colored tile for a wall, path or glazed finish.",
    "pond_basket": "Keep cuttings and other supplies together in storage at the water’s edge.",
    "doorleaf": "Leave the cell above clear. Use either half with an empty hand to open or close the door.",
    "trap_hatch": "Cover a shaft with a folding hatch. Use an empty hand to open or close it.",
    "bedroll": "Set one down to sleep at night or use as a respawn point.",
    "wooden_stairs": "Point uphill and follow the preview. Each piece climbs one block in four short steps. Place another one block higher to continue the flight.",
    "gravel_path": "Equip a piece and use the trigger on exposed ground or a dirt path. Each piece covers one block. A spade removes the surface.",
    "stone_path": "Pave exposed ground or upgrade a dirt path with the trigger. Each piece covers one block. A spade removes the surface.",
    "cutstone_stairs": "Build a stone flight to a cellar or hillside. Point uphill and line up the next step with the last tread. Walk either way without jumping.",
    "wooden_bed": "Place the pillow first. Leave the next cell along +Z clear for the foot of the bed.",
    "stool": "Set a stool by a table. You and the villagers can use any free seat.",
    "bench": "A seat with a backrest for one person. Villagers can sit here too.",
    "table": "Set out a work or dining table with a stool or bench beside it.",
    "shelf": "A place where villagers can put down their belongings.",
    "net_float": "Mark the edge of a brine bed with a floating marker.",
    "planting_peg": "Mark a garden bed. Use a mallet when you want to recover the peg.",
    "route_board": "Place the sign at a landing or path junction. Use it with an empty hand to cycle through familiar residents.",
    "glowwick": "A handheld or mounted torch. Its flame goes out in water and returns when dry. Raises nearby light up to level 8.",
    "lantern": "Waterproof. Burns only in darkness. Starts with one wood charge. Refill with Work Planks, Embercoal or Lantern Oil.",
    "lantern_oil": "Fill an empty Lantern. Oil lasts 3 days on Hard, 4½ on Normal and 6 on Easy. Embercoal lasts half as long, a Work Plank one sixth as long.",
    "lumen_lamp": "Mount this permanent level-18 light. Recover your own fixtures by hand. Keeper installations belong to the settlement. Clara and the garden walk can also reward one each.",
    "campfire": "Build outdoors or leave a smoke vent. Place Campfires side by side for a wider fire with more smoke.",
    "fireplace": "Set Fireplaces side by side to share a Chimney. Fuel each section for light and cooking. On Hard a Work Plank burns for three full days and Embercoal for seven.",
    "chimney": "Raise the opening with full rows of Chimneys over a wide Fireplace. Run one stack from the hood through the roof. Keep the outlet clear.",
    "lantern_post": "Orient an empty post on solid ground or a plank deck. Hang a Lantern on its hook. Retrieve the Lantern first to keep its remaining fuel.",
    "berry_cordial": "A nonalcoholic berry drink. Mara also serves it after you finish The Empty Table.",
    "spring_stew": "A hot meal made with clipped Anchor Cress.",
}
SEED = {
    "everlight_lantern": "Finish all eleven stories and visit Nell Alder. Carry or mount this permanent waterproof light. The first finisher earns it unless the host chose one per player. Later finishers in a shared world earn a Lumen Lantern. Ask Nell about lost lanterns. Creative use is unlimited.",
    "freshwater_bucket": "Fill an Empty Bucket from a freshwater source.",
    "brine_bucket": "Fill an Empty Bucket from a brine source.",
    "raw_morsel": "Trade Berry Clusters for two Raw Morsels with Owen Brook at the Copper Kettle Inn.",
}
INTRO = {
    "underwater-vegetation": "Count water blocks above the floor of the bed. Match the water, light and anchor listed on the plant page. Start at a mature wild patch, then plant the stock you gather. Water stays in the planted cells. A drained or frozen bed waits until conditions recover. A Planting Peg marks a bed. Use a mallet to lift it.",
    "crops": "Find planting stock in the wild. A Tiller prepares soil, and nearby freshwater helps a garden thrive. Soil crops grow by sunlight. Lamps and fires do not help them. Mushroom beds and saplings need different ground. Check the individual page before planting.",
    "hostiles": "At light 0–4 night creatures can appear and hunt. Light 5 interrupts attacks. At 6–15 they seek reachable darkness, or cower if cornered. Light never burns them.",
    "people": "Look for residents at their usual places and check your journal for their daily route. Adjust Captions and Voices in Settings. The English voices in this development build are generated locally. Friendship and personal quests work offline.",
    "villagers": "Follow the workers to find workshops and useful places around settlements. They keep their own schedules and leave exposed workstations when weather makes them unsafe.",
    "crafting": "Choose an output to see its ingredients, quantities, station and any additional products. The station pages below are grouped by where you work.",
}


def read(path):
    return path.read_text("utf-8-sig").strip()


def plain(text):
    text = re.sub(r"<!--.*?-->", "", text, flags=re.DOTALL)
    text = re.sub(r"!?\[([^\]]+)\]\([^)]+\)", r"\1", text)
    text = re.sub(r"^#+ |^> ", "", text, flags=re.MULTILINE)
    return re.sub(
        r"\n{3,}", "\n\n", text.replace("**", "").replace(chr(96), "")
    ).strip()


def bounds(low, high):
    return str(low) if low == high else f"{low}–{high}"


def slug(name):
    return re.sub(r"(?<!^)(?=[A-Z])", "_", name).lower()


def indexed(values):
    return {v["id"]: v for v in values}


class Guide:
    def __init__(self, snapshot):
        source = read(snapshot)
        self.data = json.loads(source)
        self.checksum = hashlib.sha256(
            source.replace("\r\n", "\n").encode()
        ).hexdigest()
        self.cast = json.loads(read(UI / "People/guide.json"))
        self.actors = indexed(self.data["actors"])
        self.items = indexed(self.data["items"])
        self.blocks = indexed(self.data["deposits"])
        self.recipes = {r["output"]["id"]: r for r in self.data["recipes"]}
        self.groups = defaultdict(list)
        self.pages = {}
        self.files = {}
        self.names = {}
        self.uses = defaultdict(list)
        for key, r in self.recipes.items():
            for i in r["ingredients"]:
                self.uses[i["id"]].append(key)
        self.from_bed = {}
        self.gardens = {}
        for g in self.data["gardens"]:
            if g["group"] == "Decoration":
                continue
            key = slug(g["kind"])
            if key == "potters_ochre":
                key = g["stock"]
            self.gardens[key] = g
            for x in ("stock", "product"):
                self.from_bed[g[x]] = key
        self.drops = defaultdict(list)
        for key, b in self.blocks.items():
            for x in b["drops"]:
                if x["id"] != key:
                    self.drops[x["id"]].append(key)
        for folder in SECTIONS:
            if folder in ("harvests", "crafting"):
                continue
            for p in sorted((DOC / folder).glob("*.md")):
                if p.stem != "README":
                    self.names[p.stem] = folder
        for key in self.items:
            if key not in self.names and key not in self.recipes:
                self.names[key] = "harvests"

    def item(self, key):
        return self.items[key]["name"]

    def route(self, key, craft=False):
        folder = "crafting" if craft or key not in self.names else self.names[key]
        return f"{folder}/{key}"

    def link(self, key, craft=False):
        return f"[{self.item(key)}](../{self.route(key, craft)}.md)"

    def portion(self, s, link=False):
        name = self.link(s["id"]) if link else self.item(s["id"])
        odds = f" ({s['chance']:.0%})" if s["chance"] < 0.99999 else ""
        return f"{name} ×{bounds(s['min'], s['max'])}{odds}"

    def tool(self, rule, garden=False):
        kind = rule["tool"]
        if kind == "Hand":
            return "By hand"
        if not rule["tier"]:
            return ("Any " + kind) if garden else f"Hand or {kind} (faster)"
        best = next(
            (
                x
                for x in self.items.values()
                if x["tool"] == kind and x["tier"] == rule["tier"]
            ),
            None,
        )
        return f"{best['name']} or better" if best else kind

    def add(
        self,
        folder,
        key,
        title,
        subtitle,
        body,
        icon="",
        related=(),
        person="",
        extra="",
    ):
        route = f"{folder}/{key}"
        if route in self.pages:
            raise ValueError(route)
        tags = SECTIONS[folder]
        self.groups[folder].append((title, key, subtitle))
        links = list(dict.fromkeys(q for q in related if q != route))
        self.pages[route] = {
            "slug": route,
            "title": title,
            "category": tags,
            "subtitle": subtitle,
            "body": plain(body),
            "icon": icon,
            "actor": person,
            "related": links,
            "keywords": extra,
        }

    def write(self, route, doc):
        self.files[DOC / (route + ".md")] = doc.strip() + "\n"

    def products(self, key):
        products = self.uses[key]
        if not products:
            return ""
        return (
            "## Used to make\n\n"
            + ", ".join(self.link(x, True) for x in products)
            + "."
        )

    def recipe(self, key, r):
        title = self.item(key)
        path = DOC / f"crafting/{key}.md"
        desc = DESCRIPTIONS.get(key)
        if not desc and path.exists():
            old = read(path).split(MARK)[0].split("\n\n")
            if len(old) > 3 and not old[3].startswith(("##", "|", "**")):
                desc = old[3]
        if not desc:
            if "dye" in key:
                desc = "Prepare a dye for marking and decorating your settlement."
            elif "trim" in key or "inlay" in key:
                desc = "A decorative detail for a path, home or workshop."
            else:
                desc = "Prepare harvested ingredients for a meal or a journey."
        station = r["station"]
        seconds = f"{r['seconds']:g} s" if r["seconds"] else "Instant"
        result = self.portion(r["output"])
        costs = ", ".join(self.portion(x, True) for x in r["ingredients"])
        extra = ", ".join(self.portion(x, True) for x in r["extras"])
        heading = f"# {title}\n\n[Field guide](../README.md) / [Recipes](README.md)\n\n**{station}**\n\n{desc}"
        md = f"## Recipe\n\n| Station | Output | Time | Ingredients |\n|---|---|---|---|\n| {station} | {result} | {seconds} | {costs} |"
        body = f"{desc}\n\nMakes {result}  ·  {seconds}\n\nIngredients\n" + "\n".join(
            self.portion(x) for x in r["ingredients"]
        )
        if extra:
            md += "\n\nAlso returns " + extra + "."
            body += "\n\nAlso returns " + extra + "."
        req = [self.route(x["id"]) for x in r["ingredients"]]
        if key in self.names:
            md += f"\n\nSee {self.link(key)} for field notes."
            req.append(self.route(key))
        products = self.products(key)
        if products:
            md += "\n\n" + products
            body += "\n\n" + products
        self.write("crafting/" + key, heading + "\n\n" + MARK + "\n\n" + md)
        self.add(
            "crafting",
            key,
            title,
            station,
            body,
            key,
            req + ["crafting/" + x for x in self.uses[key]],
        )

    def plant(self, g):
        soil = " or ".join(x for x in (g["anchor"], g["alternate"]) if x)
        water = g["group"] in ("Freshwater", "Brine")
        if g["group"] == "Deposit":
            return f"Look on {soil}. Gather {self.item(g['product'])} using the listed tool.\n\nTool · {self.tool(g, True)}"
        info = ["Planting stock · " + self.link(g["stock"]), f"Ground · {soil}"]
        if water:
            info.append(
                f"Water · Still {g['group']}, {bounds(max(g['height'], g['depth']), g['maxDepth'])} blocks deep"
            )
        else:
            info.append(
                "Moisture · Nearby freshwater "
                + ("speeds growth" if g["kind"] == "Brushbean" else "required")
            )
        info += [
            ("Sunlight · " if g["group"] == "Soil" else "Light · ") + bounds(g["light"], g["maxLight"]),
            f"Growth · {self.data['stages']} stages. In suitable conditions, growth is checked every "
            f"{self.data['interval']} seconds in new worlds or {self.data['legacyInterval']} seconds on the original calendar.",
            "Harvest · " + self.tool(g, True),
            "Yield · "
            + self.link(g["product"])
            + " and "
            + (
                "one piece of planting stock. Leave the base in place for regrowth."
                if g["regrows"]
                else "two pieces of planting stock. Replant one for the next crop."
            ),
        ]
        if g["kind"] == "GoldcapSquash":
            info += ["Leave an open patch of soil beside the vine for fruit."]
        if g["kind"] == "CrownBladderweed":
            info += ["Watch the surface for floating pods."]
        if g["kind"] == "ButtonLily":
            info += ["Keep the space above the water clear."]
        if water:
            info += ["Plant on the bottom. Water remains in the occupied cells."]
        return "\n\n".join(info)

    def ore(self, r):
        info = [f"Tool · {self.tool(r)}"]
        if r["minY"] >= 0:
            info.append(
                f"World Y · {bounds(r['minY'], r['maxY'])}, at least three blocks below the local surface"
            )
        if r["drops"]:
            info.append(
                "Drops · " + ", ".join(self.portion(x, True) for x in r["drops"])
            )
        else:
            info.append("No ordinary drop.")
        return "\n\n".join(info)

    def bio(self, i, person):
        name = person["name"]
        key = person["id"]
        people = self.cast["people"]
        peers = []
        routes = []
        for pair in self.cast["links"]:
            if i not in (pair["a"], pair["b"]):
                continue
            peer = people[pair["a"] + pair["b"] - i]
            peers.append(
                f"- [{peer['name']}]({peer['id']}.md) · **{pair['title']}.** {pair['text']}"
            )
            routes.append("people/" + peer["id"])
        if len(set(routes)) != len(people) - 1 or len(peers) != len(routes):
            raise ValueError("Pairwise relationship coverage for " + name)
        caption = f"{person['role']} · {person['gender']}, {person['age']} · {person['height']} cm"
        sections = [
            f"> {person['quote']}",
            person["bio"],
            "## Appearance",
            person["look"],
            "## Where to find them",
            person["location"] + ". " + person["schedule"],
            "## What they offer",
            person["service"],
            "## " + person["quest"],
            person["objective"],
            "**Reward** · " + person["reward"],
            "## Connections",
            "\n".join(peers),
            "## Field notes",
            "**What they want** · " + person["wish"],
            "**Tip** · " + person["tip"],
        ]
        if key in ("clara_vale", "della_fen"):
            sections.extend(
                ["## " + self.cast["joint"]["title"], self.cast["joint"]["description"]]
            )
        body = "\n\n".join(sections)
        self.write(
            "people/" + key,
            f"# {name}\n\n[Field guide](../README.md) / [People](README.md)\n\n{caption}\n\n{body}",
        )
        self.add(
            "people",
            key,
            name,
            caption,
            body,
            person=key,
            related=routes,
            extra=person["quest"],
        )

    def harvest(self, key):
        source = [SEED[key]] if key in SEED else []
        related = []
        if key in self.from_bed:
            bed = self.from_bed[key]
            route = self.route(bed)
            source.append(
                "Gather from a mature ["
                + self.files[DOC / (route + ".md")].splitlines()[0][2:]
                + "](../"
                + route
                + ".md) bed."
            )
            related.append(route)
        for b in self.drops[key]:
            drop = self.blocks[b]
            dest = re.sub(r"_s\d+$", "", b)
            if dest in self.names:
                related.append(self.route(dest))
                name = f"[{drop['name']}](../{self.route(dest)}.md)"
            else:
                name = drop["name"]
            portion = ""
            if key == "berry_cluster" and dest == "berrybush":
                fruit = next(x for x in drop["drops"] if x["id"] == key)
                portion = " ×" + str(fruit["min"])
            source.append("From " + name + portion + ". " + self.tool(drop) + ".")
        if not source:
            raise ValueError("Missing source of " + key)
        heading = self.item(key)
        body = "\n\n".join(source) + "\n\n" + self.products(key)
        self.write(
            "harvests/" + key,
            f"# {heading}\n\n[Field guide](../README.md) / [Harvests](README.md)\n\n{body}",
        )
        related.extend("crafting/" + x for x in self.uses[key])
        self.add(
            "harvests", key, heading, "Harvests and ingredients", body, key, related
        )

    def profile(self, folder, key):
        p = DOC / f"{folder}/{key}.md"
        raw = read(p).split(MARK)[0].strip()
        title = raw.splitlines()[0][2:].strip()
        intro = raw.split("\n\n", 2)[-1]
        intro = re.sub(
            r"^\*\*(?:Current development build|First NPC rollout|Expansion proposal|Development build|Development guide)[^\n]*\*\*\n+",
            "",
            intro,
        )
        body = clean(key, intro)
        links = []
        sub = SECTIONS[folder]
        icon = key if key in self.items else ""
        actor = self.actors.get(key)
        extra = []
        if actor:
            sub = actor["habitat"]
            extra.append(actor["description"])
            if actor["family"] == "Enemy":
                extra += [
                    f"Normal difficulty · {actor['health']} health, {actor['damage']} damage",
                    INTRO["hostiles"],
                ]
        if key in self.gardens:
            g = self.gardens[key]
            extra.append(
                "## "
                + ("Gathering" if g["group"] == "Deposit" else "Growing conditions")
                + "\n\n"
                + self.plant(g)
            )
            icon = g["stock"]
            links.extend(self.route(g[x]) for x in ("stock", "product"))
            if g["group"] in ("Freshwater", "Brine"):
                sub = (
                    g["group"]
                    + " · depth "
                    + bounds(g["depth"], g["maxDepth"])
                    + " · light "
                    + bounds(g["light"], g["maxLight"])
                )
        if key in self.blocks:
            b = self.blocks[key]
            if key == "berrybush":
                ripe = self.blocks["berrybush_s5"]
                extra += ["## Harvest data at S5\n\n" + self.ore(ripe)]
                links.append(self.route("berry_cluster"))
                icon = "berry_cluster"
            else:
                extra += ["## Harvest data\n\n" + self.ore(b)]
            if b["minY"] >= 0:
                sub = f"World Y {b['minY']}–{b['maxY']} · " + self.tool(b)
            if b["drops"] and not icon:
                icon = b["drops"][0]["id"]
            links.extend(self.route(x["id"]) for x in b["drops"])
        if key in self.recipes:
            links.append("crafting/" + key)
            extra.append(
                "Recipe · "
                + self.link(key, True)
                + " at "
                + self.recipes[key]["station"]
                + "."
            )
        if self.uses[key]:
            links.extend("crafting/" + x for x in self.uses[key])
            extra.append(self.products(key))
        addition = "\n\n".join(extra)
        heading = f"# {title}\n\n[Field guide](../README.md) / [{SECTIONS[folder]}](README.md)\n\n"
        written = heading + body
        if addition:
            written += "\n\n" + MARK + "\n\n" + addition
        self.write(folder + "/" + key, written)
        self.add(
            folder,
            key,
            title,
            sub,
            body + "\n\n" + addition,
            icon,
            links,
            key if actor else "",
        )

    def compile(self):
        for i, person in enumerate(self.cast["people"]):
            self.bio(i, person)
        for key, folder in sorted(self.names.items()):
            if folder not in ("people", "harvests"):
                self.profile(folder, key)
        for key, recipe in self.recipes.items():
            self.recipe(key, recipe)
        for key, folder in sorted(self.names.items()):
            if folder == "harvests":
                self.harvest(key)
        self.index()
        for k, entry in self.pages.items():
            if set(entry["related"]) - self.pages.keys():
                raise ValueError("Unresolved path in " + k)
        if set(self.actors) != {p["actor"] for p in self.pages.values() if p["actor"]}:
            raise ValueError("Missing guide entries for actors.")
        self.files[OUTPUT] = (
            json.dumps(
                {"registry": self.checksum, "entries": list(self.pages.values())},
                ensure_ascii=False,
                indent=2,
            )
            + "\n"
        )

    def index(self):
        top = [
            "# Blockiverse Field Guide",
            "Open **Journal** and use the **Guide** tab to search for a name, tool, ingredient or habitat. Open a recipe to follow ingredients back to their sources. World Y is an elevation, measured from the bottom of the world.",
            "This guide describes the development build. Features can change before release.",
            "Print editions · [People and wildlife](../living-settlements/People-of-Blockiverse.pdf) · [Gathering, mining and recipes](Blockiverse-Field-Guide.pdf)",
            "## Residents and expeditions",
            "[Friendship and shared experiences](relationships.md) · [Mining depths and tools](mining/README.md)",
        ]
        for folder, name in SECTIONS.items():
            rows = self.groups[folder]
            header = [f"# {name}", "[Field guide](../README.md)"]
            if folder in INTRO:
                header.append(INTRO[folder])
            if folder == "crafting":
                header.append(
                    f"{len(rows)} recipes. The ingredient links open the relevant field notes or recipe."
                )
                for station in sorted({r[2] for r in rows}):
                    header += [
                        "## " + station,
                        "\n".join(
                            f"- [{title}]({key}.md)"
                            for title, key, label in sorted(rows)
                            if label == station
                        ),
                    ]
            else:
                header.append(
                    "\n".join(
                        f"- [{title}]({key}.md)" + (" · " + sub if sub != name else "")
                        for title, key, sub in sorted(rows)
                    )
                )
            self.write(folder + "/README", "\n\n".join(header))
            if folder in ("underwater-vegetation", "terrain-and-fluids", "crafting"):
                top.append(
                    "## "
                    + {
                        "underwater-vegetation": "Planting and gathering",
                        "terrain-and-fluids": "Mining and materials",
                        "crafting": "Crafting",
                    }[folder]
                )
            top.append(f"- [{name}]({folder}/README.md) · {len(rows)}")
        self.write("README", "\n\n".join(top).replace("\n\n- [", "\n- ["))
        ores = [
            "# Mining",
            "[Field guide](../README.md)",
            "Find a world Y coordinate on the map. Deposits need at least three blocks of terrain overhead. Actual finds depend on the seed, terrain and caves.",
            "| Deposit | World Y | Minimum tool | Drops |\n|---|---|---|---|\n"
            + "\n".join(
                f"| [{b['name']}](../mineral-deposits/{k}.md) | {b['minY']}–{b['maxY']} | {self.tool(b)} | "
                + ", ".join(self.portion(i, True) for i in b["drops"])
                + " |"
                for k, b in sorted(self.blocks.items())
                if b["minY"] >= 0
            ),
        ]
        ores.append("## Surface materials")
        for key in (
            "shingle_gravel",
            "claybed",
            "river_silt",
            "pale_sand",
            "snowpack",
            "brightsalt_crust",
            "shellgrit_bed",
        ):
            if key not in self.blocks:
                continue
            b = self.blocks[key]
            ores.append(
                "**"
                + b["name"]
                + "** · "
                + self.tool(b)
                + ". Collect "
                + ", ".join(self.portion(x, True) for x in b["drops"])
                + "."
            )
        ores += [
            "## Digging tools",
            "Start with a [Reedwood Spade](../crafting/reedwood_spade.md) or [Flint Spade](../crafting/flint_spade.md). See [all recipes](../crafting/README.md) for higher tiers.",
        ]
        self.write("mining/README", "\n\n".join(ores))
        self.add(
            "mineral-deposits",
            "how-to-mine",
            "Mining depths",
            "Elevation and tools",
            "\n\n".join(
                [
                    ores[2],
                    *(
                        f"{b['name']}  ·  Y {b['minY']}–{b['maxY']}\n{self.tool(b)}"
                        for b in self.blocks.values()
                        if b["minY"] >= 0
                    ),
                    *ores[4:],
                ]
            ),
            "flint_pickaxe",
            ["mineral-deposits/" + k for k, b in self.blocks.items() if b["minY"] >= 0],
        )
        relation = read(DOC / "relationships.md").split("\n\n", 2)[-1]
        self.add(
            "people",
            "friendship",
            "Shared experiences",
            "Friendship and trust",
            relation,
            extra="relationships gifts tasks",
        )
        self.add(
            "underwater-vegetation",
            "starting",
            "Starting a water garden",
            "Planting and growing",
            INTRO["underwater-vegetation"],
            "planting_peg",
            [
                "underwater-vegetation/brook_ribbon",
                "crafting/planting_peg",
                "crafting/pond_basket",
                "crafting/lantern",
            ],
        )
        self.add(
            "hostiles",
            "light",
            "Finding safety at night",
            "Light and darkness",
            INTRO["hostiles"],
            "glowwick",
            ["crafting/glowwick", "crafting/lantern", "crafting/lantern_post",
             "crafting/fireplace", "crafting/chimney",
             "crafting/lumen_lamp", "harvests/everlight_lantern"],
        )


def clean(key, s):
    corrections = {
        "Saplings are registered and plantable. A repeatable source of new Saplings from ordinary foliage harvest is unverified in the current checkout.": "Harvest Leafmoss in tree crowns for a chance at a Sapling.",
        "Acquisition from the wild has not been verified in the current checkout.": SEED[
            "raw_morsel"
        ],
        "A cooking recipe exists. The baseline wildlife design does not offer hunting.": "Ask Owen for provisions at the Copper Kettle. Bring Berry Clusters and leave room for two portions.",
        "A standard Survival crafting recipe is unverified.": "Combine four Snowpack by hand to make a full block.",
        "a proposed brine": "a brine",
        "The planned Sailbill nest is": "A Sailbill nest is",
        "Brightsalt and future brine habitats.": "Gather Brightsalt and grow brine plants here.",
        "Future habitat for": "Habitat for",
        "Future underwater": "Underwater",
        "future aquatic": "aquatic",
        "Proposed substrate": "Substrate",
        "in the proposed harvest loop": "at the surface",
        "In-progress drop is": "Drops",
        "Proposed drop is": "Drops",
        "Proposed drops are": "Drops",
        "Makes Reed Fiber at the Prep Board": "Makes more Brook Ribbon Cuttings at the Prep Board",
    }
    for a, b in corrections.items():
        s = s.replace(a, b)
    s = s.replace(
        "See [the shared rules for darkness and retreat](README.md) for the common light response.",
        "",
    )
    s = re.sub(r" (?:Proposed )?Normal \d+ health and \d+ damage\.", "", s)
    s = re.sub(r"(?i)\bproposed\b ?", "", s)
    return s.strip()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--snapshot",
        type=Path,
        default=ROOT / "TestResults/Unity/FieldGuide/Registry.json",
    )
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    guide = Guide(args.snapshot)
    guide.compile()
    changed = []
    for p, body in guide.files.items():
        if not p.is_file() or p.read_text("utf-8-sig") != body:
            changed.append(p)
            if not args.check:
                p.parent.mkdir(exist_ok=True, parents=True)
                p.write_bytes(body.encode())
    print(
        f"{len(guide.pages)} entries, {len(guide.recipes)} recipes, {len(changed)} changed files"
    )
    if args.check and changed:
        print("\n".join(str(p.relative_to(ROOT)) for p in changed[:10]))
        sys.exit(1)


if __name__ == "__main__":
    main()
