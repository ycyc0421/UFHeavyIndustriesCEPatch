using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace UFHIWeaponQA;

internal sealed partial class Trial
{
    private float beamDamage;

    private void BeamOrder()
    {
        var comp = (ThingComp)source;
        var command = comp.CompGetGizmosExtra().SingleOrDefault(g => g.GetType().Name == "Command_ActionWithCooldown");
        if (command == null || command.Disabled || Find.Targeter.IsTargeting ||
            Find.WindowStack.WindowOfType<FloatMenu>() != null)
            throw new Unavailable("orbital gizmo or targeting UI unavailable");
        var from = end - IntVec3.East * 10;
        var to = end + IntVec3.East * 10;
        ((Action)Read(command, "action"))();
        var menu = Find.WindowStack.WindowOfType<FloatMenu>() ?? throw new Unavailable("no map selector");
        try
        {
            var choice = Items(menu, "options").Cast<FloatMenuOption>().SingleOrDefault(o => o.Label == map.Parent.Label);
            if (choice?.action == null || choice.Disabled) throw new Unavailable("arena absent from map selector");
            choice.action();
            if (Find.CurrentMap != map) throw new Unavailable("wrong selected map");
            foreach (var cell in new[] { from, to })
            {
                var valid = Read(Find.Targeter, "targetValidator") as Func<LocalTargetInfo, bool>;
                var action = Read(Find.Targeter, "action") as Action<LocalTargetInfo>;
                if (valid == null || action == null || !valid(cell)) throw new Unavailable("rejected beam endpoint");
                Find.Targeter.StopTargeting();
                action(cell);
            }
        }
        finally
        {
            if (Find.Targeter.IsTargeting) Find.Targeter.StopTargeting();
            menu.Close(false);
        }
        cooldown = (int)Read(comp, "coolDowntime");
        accepted = beam is OrbitalStrike laser && laser.instigator == caster && laser.duration == 100 &&
            (IntVec3)Read(beam, "from") == from && (IntVec3)Read(beam, "to") == to && Read(beam, "lavaManager") != null;
        if (accepted != true) throw new Unavailable("missing beam, endpoints or molten flow");
        if (cooldown != 7200) Problem("unexpected beam cooldown");
    }

    private void WorldOrder()
    {
        var driver = Current.Game.GetComponent<MatrixClock>();
        bool Isolated() => destructive && driver.Exclusive(row, map) && caster.Spawned && caster.Map == map;
        int radius = (int)Read(strike, "worldRadius");
        var biome = (BiomeDef)Read(strike, "worldBiome");
        if (!Isolated() || row.Mode is not ("UFHICHE_WorldStrike" or "UFHICHE_WorldStrike_small") ||
            radius != (row.Mode.EndsWith("_small") ? 0 : 20) || biome?.defName != "Scarlands")
            throw new Unavailable("exclusive disposable world and known world strike required");
        // MakeWasteland also trims roads/rivers on the immediately adjacent ring.
        HashSet<PlanetTile> Collect(PlanetTile t, int r) =>
            (HashSet<PlanetTile>)Call(Orbital + "OrbitalWorldArea", "Collect", t, r);
        bool Vacant(HashSet<PlanetTile> area, Settlement ours = null) =>
            !Find.Maps.Any(m => area.Contains(m.Tile)) &&
            !Find.WorldObjects.AllWorldObjects.Any(o => o != ours && area.Contains(o.Tile));
        for (int i = 0; i < 256; i++)
        {
            var tile = new PlanetTile(Rand.Range(0, Find.WorldGrid.TilesCount));
            if (!tile.Valid || !tile.Layer.IsRootSurface || !TileFinder.IsValidTileForNewSettlement(tile) ||
                Find.WorldGrid[tile].PrimaryBiome == biome) continue;
            var margin = Collect(tile, radius + 1);
            if (!Vacant(margin)) continue;
            var area = Collect(tile, radius);
            if (!area.Contains(tile) || !area.IsSubsetOf(margin)) continue;
            var testBase = (Settlement)WorldObjectMaker.MakeWorldObject(WorldObjectDefOf.Settlement);
            testBase.Tile = tile;
            testBase.SetFaction(Faction.OfAncientsHostile);
            testBase.Name = "Matrix-target-" + testBase.ID;
            Find.WorldObjects.Add(testBase);
            try
            {
                if (!Isolated() || !Vacant(margin, testBase) || testBase.HasMap ||
                    !area.SetEquals(Collect(tile, radius)) || !Find.WorldObjects.AllWorldObjects.Contains(testBase))
                    throw new Unavailable("world area isolation lost");
                var others = Find.WorldObjects.AllWorldObjects.Where(o => o != testBase).ToArray();
                accepted = (bool)Call(Orbital + "OrbitalWorldTargeting", "TryOrder", source, strike,
                    new GlobalTargetInfo(testBase));
                worldChanged = testBase.Destroyed && !Find.WorldObjects.AllWorldObjects.Contains(testBase) &&
                    area.All(t => Find.WorldGrid[t].PrimaryBiome == biome) &&
                    others.All(o => !o.Destroyed && Find.WorldObjects.AllWorldObjects.Contains(o)) &&
                    Isolated();
                special = $"worldTiles={area.Count} radius={radius} removed={testBase.Destroyed} worldVerified={worldChanged}";
                return;
            }
            finally
            {
                if (!testBase.Destroyed) testBase.Destroy();
            }
        }
        throw new Unavailable("no unoccupied world target and safety ring");
    }
}
