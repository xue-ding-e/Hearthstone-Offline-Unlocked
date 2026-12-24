"""Build the local numeric catalog for Classic matches (requires UnityPy)."""
import argparse
import hashlib
import os
from pathlib import Path
import tempfile
import xml.etree.ElementTree as ET

import UnityPy


def build(client, cache):
    dbf = client / "Data" / "Win" / "dbf.unity3d"
    build_id = (client / ".solostone-client").read_text().strip()
    if not build_id.isalnum():
        raise ValueError("Invalid installed client build identifier")
    digest = hashlib.sha256(dbf.read_bytes()).hexdigest()
    directory = cache / build_id / digest
    directory.mkdir(parents=True, exist_ok=True)
    target = directory / "classic-v2.xml"
    UnityPy.config.FALLBACK_UNITY_VERSION = "6000.3.11f1"
    env = UnityPy.load(str(dbf))
    tables = {o.peek_name(): o for o in env.objects if o.type.name == "MonoBehaviour"
              and o.peek_name() in {"CARD", "CARD_TAG"}}
    root = ET.Element("ClassicCatalog", schema="2", build=build_id, dbf=digest)
    rows = {}
    for card in tables["CARD"].read_typetree()["Records"]:
        name = card["m_noteMiniGuid"]
        if name and name.startswith("VAN_"):
            row = ET.SubElement(root, "Entity", CardID=name, ID=str(card["m_ID"]))
            rows[card["m_ID"]] = row
            for tag_id, key in [(185, "m_name"), (184, "m_textInHand")]:
                value = card[key]["m_locValues"][0]
                if value:
                    ET.SubElement(ET.SubElement(row, "Tag", enumID=str(tag_id), type="LocString"), "enUS").text = value
    if len(rows) != 503 or len({r.get("CardID") for r in rows.values()}) != 503:
        raise ValueError("Installed client is missing a Classic match definition")
    for tag in tables["CARD_TAG"].read_typetree()["Records"]:
        row = rows.get(tag["m_cardId"])
        if row is not None:
            kind = "ReferencedTag" if tag["m_isReferenceTag"] else "Tag"
            ET.SubElement(row, kind, enumID=str(tag["m_tagId"]), value=str(tag["m_tagValue"]))
    # CARD_TAG omits set membership. The pinned Classic catalog has one legacy enchantment.
    for row in rows.values():
        ET.SubElement(row, "Tag", enumID="183", value="3" if row.get("CardID") == "VAN_NEW1_029e" else "1646")
    if len(root.findall('Entity/Tag[@enumID="321"][@value="1"]')) != 382:
        raise ValueError("Unexpected Classic collectible count")
    # These historical prints use the pre-keyword destroy-on-damage rule.
    for card_id in ("VAN_EX1_170", "VAN_EX1_522"):
        row = root.find(f'Entity[@CardID="{card_id}"]')
        if row.find('Tag[@enumID="363"]') is None:
            ET.SubElement(row, "Tag", enumID="363", value="1")
    with tempfile.NamedTemporaryFile(dir=directory, delete=False) as out:
        temp = out.name
        ET.ElementTree(root).write(out, encoding="utf-8", xml_declaration=True)
    try:
        os.replace(temp, target)
    finally:
        Path(temp).unlink(missing_ok=True)
    return target


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("client", type=Path)
    parser.add_argument("cache", type=Path)
    args = parser.parse_args()
    print(build(args.client, args.cache))
