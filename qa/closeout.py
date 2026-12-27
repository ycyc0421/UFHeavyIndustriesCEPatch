"""Exact matrix selections from the signed-off 441-row review. No launcher."""
import csv
from hashlib import sha256
from io import StringIO

from evidence import QA, require

SOURCE = QA / "runs/20261227-full17-close-jBtnCuGD/active.csv"
SOURCE_SHA = "6d7daa2fc82df3adf9847590c77ddd387f0c648d653ff2179ac099ba25005d69"
POWER = dict(id="qa.ufpc.UFC_Power.instance", pack="ufpc", kind="gear", defName="UFC_Power",
             owner="", mode="instance", family="generator", status="optional", label="UFPC generator",
             expected={}, source="UFC_Power.xml")
LANCE = "ufhi.turret.KT_TurretGun_Tachyon_Lances.KT_Turret_Tachyon_Lances.verb1"
EMP = "ufhi.mech.KT_Main_battlewalker_EMPlauncher.KT_Main_battlewalker"
EXTRA = ("exposed", "bare", "emp2", "emp3", "power")
GROUPS = ("all", "gaps", "controls", "gear", "shield", "fire", "power", "emp", "salvo", "stomp")
CONTROLS = {
    "gear": [
        "ufhi.melee.KT_ChainSword.tool1", "ufhi.melee.KT_ChainSword_AOE.tool1",
        "ufhi.melee.KT_BIO_CATGIRL_Machinegun.KT_BIO_CATGIRL_fabricor.tool1",
        "ufhi.ranged.KT_Tranquilizer.verb1", "ufpc.melee.UFC_Shotgunaxe_black.tool1",
        "dragoon.melee.KTMD_25MMAC.KTMD_Apparel_25MMAC.tool1",
        "dragoon.melee.KTMD_ENERGYSword.KTMD_Apparel_ENERGYSword.tool1"],
    "emp": [EMP + "_PawnKind_main_" + name + ".verb1" for name in ("autogun", "gatling")],
    "salvo": ["ufhi.ability.KT_FlyOver_Supportship_Attack.KT_Heavy_Air_Strike.cast",
              "ufhi.strike.KT_Communication_tower.UFHICHE_Barrage_Area_heavy"],
}


def section(row):
    if row["weapon_mode"] == "reflect":
        return "shield"
    if row["kind"] in ("ability", "strike"):
        return "salvo"
    if row["defName"].endswith("war_tramples"):
        return "stomp"
    if row["kind"] != "melee" and "EMP" in row["defName"]:
        return "emp"
    return "gear"


def cases(rows, profile, group):
    raw = SOURCE.read_bytes()
    require(sha256(raw).hexdigest() == SOURCE_SHA, "closeout evidence changed")
    old = list(csv.DictReader(StringIO(raw.decode("utf-8-sig"))))
    history = {r["id"]: r for r in old}
    gaps = {r["id"] for r in old if not r["patched_pass_groups"]}
    require(len(history) == len(old) == 441 and len(gaps) == 23, "wrong closeout population")
    current = {r["id"]: r for r in rows}
    selected = set()
    excluded = set()

    def include(ident, family, scenario="basic"):
        role = "gaps" if ident in gaps and scenario == "basic" else "controls"
        if group not in ("all", role, family):
            return
        if ident == POWER["id"]:
            item = POWER
        else:
            previous = history[ident]
            item = current.get(ident)
            require(item and item["status"] == "active" and item["mode"] == previous["weapon_mode"]
                    and item.get("ownerPack", item["pack"]) == previous["ownerPack"]
                    and all(item[k] == previous[k] for k in ("pack", "kind", "family", "owner", "defName")),
                    "missing or changed closeout identity " + ident)
        if profile == "core11" and (item["pack"] != "ufhi" or item.get("ownerPack", "ufhi") != "ufhi"):
            excluded.add((ident, scenario))
        else:
            selected.add((ident, scenario))

    for ident in sorted(gaps):
        family = section(history[ident])
        include(ident, family)
        if family == "shield":
            include(ident, family, "exposed")
    for family, ids in CONTROLS.items():
        for ident in ids:
            include(ident, family)
    for scenario in ("basic", "fragile", "bare"):
        include(LANCE, "fire", scenario)
    for scenario in ("emp2", "emp3"):
        include(EMP + ".verb1", "emp", scenario)
    include(POWER["id"], "power", "power")
    require(selected, "no applicable closeout cases for " + profile)
    return selected, sorted(excluded)
