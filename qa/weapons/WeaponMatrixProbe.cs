using System;
using System.IO;
using System.Linq;
using System.Text;
using Verse;
using UFHIWeaponQA;

// MatrixMap starts the runner once. Completion belongs to the game-level driver.
public static class WeaponMatrixProbe
{
    public static void Run(Map map)
    {
        var path = Environment.GetEnvironmentVariable("UFHI_MATRIX_ROWS");
        if (path != "/matrix.tsv" || !GenCommandLine.CommandLineArgPassed("quicktest"))
            throw new InvalidOperationException("isolated matrix runner required");
        var lines = File.ReadAllLines(path, new UTF8Encoding(false, true));
        Current.Game.GetComponent<MatrixClock>().Begin(map, lines);
    }

    internal static void Report(Row row, Outcome result)
    {
        Log.Message("UFHI_MATRIX_RESULT\t" + string.Join("\t",
            new[] { row.Id, row.Scenario, result.Status, result.Evidence, result.Detail }.Select(Clean)));
    }

    private static string Clean(string value) =>
        new string((value ?? "").Select(c => char.IsControl(c) || c is '\u2028' or '\u2029' ? ' ' : c).ToArray());
}

namespace UFHIWeaponQA
{
    internal sealed record Row(string Id, string Pack, string Kind, string DefName, string Owner,
        string Mode, string Family, string Scenario)
    {
        internal bool IsLance => DefName == "KT_TurretGun_Tachyon_Lances" || Owner == "KT_Turret_Tachyon_Lances";
    }

    internal sealed record Outcome(string Status, string Evidence, string Detail,
        bool Attached = false, bool Rejected = false);
    internal sealed class Unavailable : Exception
    {
        internal readonly string Status;
        internal Unavailable(string reason, string status = "BLOCKED") : base(reason) { Status = status; }
    }
}
