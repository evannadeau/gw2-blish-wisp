#!/usr/bin/env python3
"""Generates src/Wisp/ref/achievement_badges.json: which achievements give a mastery point, a title or an item to keep.
From the game's public API, without a key. Pure standard library.

Run: python3 tools/make_badges.py
To use answers saved earlier, pass their files: --achievements a.json --items i.json --titles t.json"""
import argparse, collections, json, os, re, time, urllib.error, urllib.parse, urllib.request

API = "https://api.guildwars2.com/v2/"
OUT = os.path.join(os.path.dirname(__file__), "..", "src", "Wisp", "ref", "achievement_badges.json")

# Keep the same as KeptItems in src/Wisp/Services/AchievementBadges.cs, which judges achievements newer than the file.
KEPT_TYPES = {"Weapon", "Armor", "Back", "MiniPet"}
KEPT_UNLOCKS = {"Ms", "GliderSkin", "Outfit", "Minipet", "JadeBotSkin", "MagicDoorSkin"}

# Skins the API calls a plain consumable: Kryptis Skyscale.
KEPT_IDS = {100245}

def get(path):
    for attempt in range(5):
        try:
            with urllib.request.urlopen(urllib.request.Request(API + path, headers={"User-Agent": "make_badges.py"}), timeout=60) as answer:
                return json.load(answer)
        except urllib.error.HTTPError as e:
            # Not one of the ids exists for the API.
            if e.code == 404:
                return []
            problem = e
        except (urllib.error.URLError, TimeoutError, ValueError) as e:
            problem = e
        time.sleep(3 * 2 ** attempt)
    raise SystemExit(f"{path[:60]}: {problem}")

def by_ids(kind, ids):
    found = []
    ids = sorted(ids)
    for i in range(0, len(ids), 200):
        found += get(f"{kind}?lang=en&ids=" + ",".join(map(str, ids[i:i + 200])))
        time.sleep(0.5)
    return found

def saved(path):
    with open(path, encoding="utf-8") as f:
        data = json.load(f)
    return data if isinstance(data, list) else list(data.values())

def is_kept(item):
    details = item.get("details") or {}
    return (item["type"] in KEPT_TYPES or item["id"] in KEPT_IDS
            or item["type"] == "Consumable" and (details.get("type") == "Transmutation" or details.get("unlock_type") in KEPT_UNLOCKS))

def plain(name):
    return re.sub(r"</?c(=[^>]*)?>", "", name).strip()

args = argparse.ArgumentParser()
for name in ("achievements", "items", "titles"):
    args.add_argument("--" + name)
args = args.parse_args()

achievements = saved(args.achievements) if args.achievements else by_ids("achievements", get("achievements"))

def rewards(kind):
    return {r["id"] for a in achievements for r in a.get("rewards", []) if r["type"] == kind}

points = collections.Counter(r["id"] for a in achievements for r in a.get("rewards", []) if r["type"] == "Mastery")
titles = {t["id"]: plain(t["name"]) for t in (saved(args.titles) if args.titles else by_ids("titles", rewards("Title")))}
items = {i["id"]: plain(i["name"]) for i in (saved(args.items) if args.items else by_ids("items", rewards("Item"))) if is_kept(i)}

badges = {}
for achievement in sorted(achievements, key=lambda a: a["id"]):
    badge = {}
    for reward in achievement.get("rewards", []):
        if reward["type"] == "Mastery":
            badge["mastery"] = reward["region"]
            # The account gets a point once, whichever of the achievements that share it is done first.
            if points[reward["id"]] > 1:
                badge["point"] = reward["id"]
        elif reward["type"] == "Title":
            # Without a name for it the API still says there is one.
            badge["title"] = titles.get(reward["id"], "")
        elif reward["type"] == "Item" and reward["id"] in items:
            badge["item"] = items[reward["id"]]
    if badge:
        badges[achievement["id"]] = badge

# One achievement a line, so a new version shows what changed.
newest = max(a["id"] for a in achievements)
lines = ",\n".join(f'"{i}":{json.dumps(b, ensure_ascii=False, separators=(",", ":"))}' for i, b in badges.items())
with open(OUT, "w", encoding="utf-8", newline="\n") as f:
    f.write(f'{{"newest":{newest},"achievements":{{\n{lines}\n}}}}\n')

print(f"{len(badges)} of {len(achievements)} achievements, up to {newest}: " + ", ".join(f"{k} {sum(k in b for b in badges.values())}" for k in ("mastery", "title", "item")))
