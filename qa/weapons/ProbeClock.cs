using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace UFHIWeaponQA;

public sealed class MatrixClock : GameComponent
{
    private readonly Game game;
    private readonly Observers observers = new();
    private readonly Queue<Row> pending = new();
    private readonly List<Outcome> attempts = new();
    private readonly List<Settlement> arenas = new();
    private bool fresh, running, installed;
    private string blocked;
    private int total, stalledUpdates;
    private Map home;
    private Trial trial;
    private readonly Harmony frameClock = new("rimdev.ufhi.qa.matrixclock");

    // Quicktest can advance a frame despite Pause(). The matrix owns the clock
    // until the final arena is removed. DoSingleTick itself stays native.
    private static bool AllowFrame() => Current.Game?.GetComponent<MatrixClock>()?.running != true;

    private void RemoveHooks()
    {
        if (!installed) return;
        frameClock.UnpatchAll(frameClock.Id);
        observers.Remove();
        installed = false;
    }

    public MatrixClock(Game game) { this.game = game; }

    public override void StartedNewGame() => fresh = true;
    public override void LoadedGame() => fresh = false;

    private bool Sandbox => fresh && Current.Game == game && Find.Maps.Contains(home)
        && GenCommandLine.CommandLineArgPassed("quicktest") && GenCommandLine.CommandLineArgPassed("headless")
        && GenCommandLine.TryGetCommandLineArg("savedatafolder", out string save) && save == "/work/save"
        && Environment.GetEnvironmentVariable("HOME") == "/work"
        && Environment.GetEnvironmentVariable("UFHI_MATRIX_ROWS") == "/matrix.tsv";

    internal bool Exclusive(Row row, Map arena) => Sandbox && running && total == 1 &&
        pending.Count == 1 && pending.Peek() == row && arenas.Count == 1 && arenas[0].Map == arena &&
        Find.Maps.Count == 2 && home != arena && Find.Maps.Contains(arena);

    internal void Begin(Map map, string[] lines)
    {
        if (total != 0) throw new InvalidOperationException("duplicate matrix invocation");
        home = map;
        total = lines.Length;
        foreach (string line in lines)
        {
            var f = line.Split('\t');
            pending.Enqueue(new Row(f[0], f[1], f[2], f[3], f[4], f[5], f[6], f[7] == "" ? "basic" : f[7]));
        }
        if (!Sandbox || map != Find.CurrentMap || Find.Maps.Count != 1)
            blocked = "requires isolated QA fresh single-map quicktest";
        else
        {
            installed = true;
            try
            {
                observers.Install();
                frameClock.Patch(AccessTools.DeclaredMethod(typeof(TickManager), "TickManagerUpdate"),
                    prefix: new HarmonyMethod(typeof(MatrixClock), nameof(AllowFrame)));
            }
            catch (Exception e) { blocked = "observer setup: " + Trial.Error(e); }
        }
        running = true;
    }

    public override void GameComponentTick()
    {
        if (running && trial != null && !trial.Finished && Sandbox) trial.Step();
    }

    // Map generation and removal must occur outside both map ticking and the MapUpdate loop.
    public override void GameComponentUpdate()
    {
        if (!running) return;
        try
        {
            if (blocked == null && !Sandbox) blocked = "lost isolated world";
            // Headless frames need not supply a useful deltaTime. Drive the entire
            // TickManager outside its normal frame loop, never individual payloads.
            if (blocked == null)
            {
                if (LongEventHandler.AnyEventNowOrWaiting)
                {
                    if (++stalledUpdates <= 4096) return;
                    blocked = "clock stopped or isolation lost during long event";
                }
                else
                {
                    stalledUpdates = 0;
                    Find.TickManager.Pause();
                }
            }
            if (trial != null)
            {
                if (!trial.Finished && blocked == null)
                {
                    trial.NextFrame();
                    for (int i = 0; i < 16 && !trial.Finished && Sandbox; ++i)
                    {
                        trial.AdvanceWorld();
                        if (trial.WaitingForFragments) break;
                        if (LongEventHandler.AnyEventNowOrWaiting) break;
                    }
                    if (!trial.Finished && Sandbox) return;
                }
                var result = trial.Finish();
                if (trial.Dirty) blocked = "previous fixture cleanup failed";
                trial = null;
                Release();
                Record(result);
            }
            if (pending.Count == 0)
            {
                running = false;
                RemoveHooks();
                Log.Message($"QA matrix complete rows={total}");
                return;
            }
            var row = pending.Peek();
            if (blocked != null)
            {
                Record(new Outcome("BLOCKED", "none", blocked));
                return;
            }
            bool destructive = row.Kind == "strike" && row.Mode.StartsWith("UFHICHE_WorldStrike");
            if (destructive && (total != 1 || Find.Maps.Count != 1 || !fresh))
            {
                Record(new Outcome("BLOCKED", "none", "world strike requires a new exclusive one-row world"));
                return;
            }
            try
            {
                Map arena = CreateArena(row, false);
                Map remote = row.Family == "globalBallistic" ? CreateArena(row, true) : null;
                if (arena == remote || Find.Maps.Count != 1 + arenas.Count)
                    throw new Unavailable("unexpected map ownership");
                game.CurrentMap = arena;
                trial = new Trial(arena, row, observers, remote, destructive);
                trial.Begin(attempts.Count);
            }
            catch (Exception e)
            {
                trial = null;
                Observers.Current = null;
                Release();
                Record(new Outcome("BLOCKED", "fixture", e is Unavailable ? e.Message : Trial.Error(e)));
            }
        }
        catch (Exception ex)
        {
            running = false;
            Observers.Current = null;
            string failure = Trial.Error(ex);
            if (pending.Count != 0)
            {
                blocked = "previous fixture cleanup failed";
                Record(new Outcome("FAIL", "cleanup", "runner=" + failure));
                while (pending.Count > 0) Record(new Outcome("BLOCKED", "none", blocked));
            }
            RemoveHooks();
            Log.Error("QA failed matrix " + failure);
        }
    }

    private void Record(Outcome result)
    {
        var row = pending.Peek();
        attempts.Add(result);
        int count = row.IsLance && row.Scenario == "fragile" ? 3 : 1;
        if (row.Mode == "reflect" && row.Scenario is "basic" or "exposed") count = 3;
        if (blocked == null && attempts.Count < count && result.Status != "SKIP") return;
        var worst = attempts.FirstOrDefault(o => o.Status == "FAIL")
            ?? attempts.FirstOrDefault(o => o.Status != "PASS") ?? attempts[0];
        var detail = attempts.Count == 1 ? worst.Detail :
            string.Join(" | ", attempts.Select((o, i) => $"run{i+1}={o.Status}/{o.Evidence} {o.Detail}"));
        if (row.IsLance && row.Scenario == "fragile")
        {
            var gaps = new List<string>();
            if (!attempts.Any(o => o.Attached)) gaps.Add("attached-pawn-fire");
            if (ModsConfig.IsActive("rimdev.ufhi.ce17") && !attempts.Any(o => o.Rejected))
                gaps.Add("detached-guard-rejection");
            detail += " beamMissing=" + (gaps.Count == 0 ? "none" : string.Join(",", gaps));
            if (gaps.Count > 0 && worst.Status == "PASS")
                worst = new Outcome("BLOCKED", "beam-branch-missing", detail);
        }
        WeaponMatrixProbe.Report(pending.Dequeue(), new Outcome(worst.Status, worst.Evidence, detail));
        attempts.Clear();
    }

    private Map CreateArena(Row row, bool destination)
    {
        // Only use unoccupied flat land in the disposable quicktest world.
        if (!TileFinder.TryFindPassableTileWithTraversalDistance(home.Tile, 2, 45, out var tile,
            t => t.Layer.IsRootSurface && Find.WorldGrid[t].hilliness == Hilliness.Flat &&
                !Find.WorldObjects.AnyWorldObjectAt(t) && TileFinder.IsValidTileForNewSettlement(t)))
            throw new Unavailable("no free flat surface tile");
        var parent = (Settlement)WorldObjectMaker.MakeWorldObject(WorldObjectDefOf.Settlement);
        parent.SetFaction(Faction.OfPlayer);
        parent.Tile = tile;
        parent.Name = "Matrix-" + parent.ID;
        Find.WorldObjects.Add(parent);
        arenas.Add(parent);
        int side = destination || row.Kind == "strike" || row.Family == "flyover" ? 241 : 151;
        int length = row.DefName == "Gun_KT_Massdriver" ? 561 : side;
        var map = MapGenerator.GenerateMap(new IntVec3(side, 1, length), parent, MapGeneratorDefOf.Encounter);
        if (map == null || map.Parent != parent || map.IsPocketMap || !Find.Maps.Contains(map))
            throw new Unavailable("failed dedicated surface map");
        map.weatherManager.TransitionTo(WeatherDefOf.Clear);
        map.weatherManager.lastWeather = WeatherDefOf.Clear;
        // Flatten the test lane, preserving ordinary terrain mechanics and map ticking.
        int half = side == 241 ? 100 : row.Mode == "reflect" || row.Kind == "turret" ? 62 : 18;
        // Three arguments take dimensions, unlike the two-argument radius overload.
        // Returned HE fragments can reach every edge, beyond the straight shooting lane.
        var rect = row.Mode == "reflect" ? new CellRect(0, 0, side, length)
            : CellRect.CenteredOn(map.Center, 2 * half + 1, length - 12);
        foreach (var t in map.listerThings.AllThings.ToArray())
        {
            if (t.Spawned && rect.Contains(t.Position) &&
                (t is Pawn or Plant or Building or Filth || t.def.category == ThingCategory.Item))
                t.DeSpawn();
        }
        foreach (var c in rect)
        {
            if (c.Roofed(map)) map.roofGrid.SetRoof(c, null);
            if (c.GetTerrain(map) != TerrainDefOf.Soil) map.terrainGrid.SetTerrain(c, TerrainDefOf.Soil);
            if (c.Fogged(map)) map.fogGrid.Unfog(c);
            // Terrain changes and removing plants can leave secondary things.
            // Clear the new arena before spawning any fixtures or taking measurements.
            if (row.Kind == "turret" || row.Mode is "intercept" or "reflect")
                foreach (var thing in c.GetThingList(map).ToArray())
                    if (thing.Spawned && thing.Map == map && rect.Contains(thing.Position))
                        thing.DeSpawn();
        }
        if (row.DefName == "Gun_KT_Massdriver")
            map.pathing.RecalculateAllPerceivedPathCosts();
        return map;
    }

    private void Release()
    {
        game.CurrentMap = home;
        foreach (var parent in arenas.AsEnumerable().Reverse())
        {
            if (parent.HasMap) game.DeinitAndRemoveMap(parent.Map, false);
            if (!parent.Destroyed) parent.Destroy();
        }
        arenas.Clear();
        if (Find.Maps.Count != 1 || Find.Maps[0] != home)
            throw new InvalidOperationException("arena removal incomplete");
    }
}
