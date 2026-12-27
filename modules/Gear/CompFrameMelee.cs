using RimWorld;
using Verse;

namespace UFHI.Gear;

// Pawn_MeleeVerbs looks for CompEquippable on apparel, but the equipment
// tracker that normally assigns its caster never receives a worn frame.
public sealed class CompFrameMelee : CompEquippable
{
    public override void Notify_Equipped(Pawn pawn)
    {
        base.Notify_Equipped(pawn);
        foreach (var verb in AllVerbs)
        {
            verb.caster = pawn;
            verb.Notify_PickedUp();
        }
    }

    public override void Notify_Unequipped(Pawn pawn)
    {
        base.Notify_Unequipped(pawn);
        foreach (var verb in AllVerbs)
            verb.caster = null;
    }

    public override void PostExposeData()
    {
        base.PostExposeData();
        // Frames saved before this component was added have no verbTracker node.
        verbTracker ??= new VerbTracker(this);
        if (Scribe.mode == LoadSaveMode.PostLoadInit && parent is Apparel { Wearer: { } wearer })
        {
            foreach (var verb in AllVerbs)
                verb.caster = wearer;
        }
    }
}
