"""Generate a local Classic facts overlay."""

import argparse
import hashlib
import json
from pathlib import Path
import tempfile
import xml.etree.ElementTree as ET


FACTS = Path(__file__).resolve().parents[1] / "facts/violet-hold-2026-09.json"
HSDATA_254477_SHA256 = "de717fc210614be2033152cffae6052fb1cd6b85812dc598218ce75263ca9df3"
# Keep the script's aliases limited to Classic IDs whose base ID differs by more than VAN_.
HERO_POWERS = "CS2_102 CS2_049 CS2_083b CS2_101 DS1h_292 CS2_017 CS2_056 CS2_034 CS1h_001".split()
HERO_CLASSES = "WARRIOR SHAMAN ROGUE PALADIN HUNTER DRUID WARLOCK MAGE PRIEST".split()
ALIASES = {
    **{f"HERO_0{i}bp": card_id for i, card_id in enumerate(HERO_POWERS, 1)},
    **{f"HERO_0{i}bp2": f"AT_132_{hero}" for i, hero in enumerate(HERO_CLASSES, 1)},
    "CS2_102_H3": "CS2_102",
    "EX1_tk9b": "EX1_158t",
    "CS2_073_puzzle": "CS2_073",
    "CS2_103_Puzzle": "CS2_103",
    "CS2_103e2_Puzzle": "CS2_103e2",
}


def fields(row):
    values = {}
    for kind, entries in (("Tag", row["tags"]), ("ReferencedTag", row.get("refs", []))):
        for key, value in entries:
            values.setdefault((kind, key), value)
    for field, key in (("name", 185), ("text", 184)):
        if field in row:
            values.setdefault(("Tag", key), row[field])
    return values


def field_value(tag):
    if "value" in tag.attrib:
        return int(tag.get("value"))
    if tag.get("type") == "LocString":
        return tag.findtext("enUS", "")
    if tag.get("type") == "String":
        return tag.text or ""
    raise ValueError(f"Unsupported Classic cache field {tag.get('enumID')}")


def read_hsdata(path):
    root = ET.Element("ClassicCatalog", schema="2")
    with path.open("rb") as source:
        sha = hashlib.sha256()
        for chunk in iter(lambda: source.read(1024 * 1024), b""):
            sha.update(chunk)
        if sha.hexdigest() != HSDATA_254477_SHA256:
            raise ValueError("Expected the pinned HearthSim 254477 CardDefs.xml.")
        source.seek(0)
        for _, row in ET.iterparse(source, events=("end",)):
            if row.tag != "Entity":
                continue
            card_id = row.get("CardID", "")
            if card_id.startswith("VAN_"):
                card = ET.SubElement(root, "Entity", CardID=card_id, ID=row.get("ID"))
                for field in row:
                    key = field.get("enumID")
                    if field.tag in ("Tag", "ReferencedTag") and field.get("value") is not None:
                        ET.SubElement(card, field.tag, enumID=key, value=field.get("value"))
                    elif field.tag == "Tag" and key in ("184", "185") and (value := field.findtext("enUS")):
                        ET.SubElement(card, "Tag", enumID=key, type="String").text = value
                # Match the Classic cache's pre-keyword destroy-on-damage rule.
                if card_id in ("VAN_EX1_170", "VAN_EX1_522") and card.find('Tag[@enumID="363"]') is None:
                    ET.SubElement(card, "Tag", enumID="363", value="1")
            row.clear()
    return root


def build(source, output, hsdata=False):
    if source.resolve() == output.resolve():
        raise ValueError("The overlay needs a different path from its source.")
    root = read_hsdata(source) if hsdata else ET.parse(source).getroot()
    if root.tag != "ClassicCatalog" or root.get("schema") != "2":
        raise ValueError("Expected a Classic v2 cache.")
    raw_facts = FACTS.read_bytes()
    facts = json.loads(raw_facts)
    definitions = {row["id"]: row for row in facts["cards"]}
    definitions.update((row["id"], row) for row in facts["overlay"]["cards"] if not row.get("snapshot"))
    root.set("schema", "3")
    root.set("factsSha256", hashlib.sha256(raw_facts).hexdigest())
    for row in root:
        card_id = row.get("CardID", "")
        if row.tag != "Entity" or not card_id.startswith("VAN_"):
            raise ValueError("Expected only Classic entries in the cache.")
        ordinary_id = card_id[4:]
        base = definitions.get(card_id) or definitions.get(ALIASES.get(ordinary_id, ordinary_id))
        if base:
            row.set("base", base["id"])
        base_fields = fields(base) if base else {}
        for tag in row:
            key = int(tag.get("enumID"))
            if tag.tag not in ("Tag", "ReferencedTag"):
                raise ValueError(f"Unsupported Classic cache element {tag.tag}")
            if field_value(tag) == base_fields.get((tag.tag, key)):
                # The ordered field list also excludes tags specific to a later printing.
                tag.clear()
                tag.set("enumID", str(key))

    output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.NamedTemporaryFile(dir=output.parent, delete=False) as file:
        temp = Path(file.name)
    try:
        ET.ElementTree(root).write(temp, encoding="utf-8", xml_declaration=True)
        temp.replace(output)
    finally:
        temp.unlink(missing_ok=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--hsdata", action="store_true", help="read the pinned HearthSim 254477 CardDefs.xml")
    parser.add_argument("source", type=Path, help="local Classic v2 cache, or CardDefs.xml with --hsdata")
    parser.add_argument("output", type=Path, help="local output path outside tracked files")
    args = parser.parse_args()
    build(args.source, args.output, args.hsdata)
    print(args.output)
