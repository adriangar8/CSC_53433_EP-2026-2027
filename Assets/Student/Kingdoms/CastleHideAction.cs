using EvoSim;
using UnityEngine;

/// <summary>
/// "hide": go to the nearest castle of your own kingdom and stay inside; the enemy can't see or strike a soldier there.
/// </summary>
/// <remarks>
/// <para>The Lab 1 <see cref="HideAction"/> runs to any cover; this one knows whose castle it is (the
/// <see cref="KingdomBoard"/>), so a soldier never takes shelter in the enemy's castle. It is relevant when the
/// <c>Castle</c> sense reports a castle.</para>
/// <para><b>In a scene.</b> A child named <c>hide</c> of each army's <c>Actions</c> object, with a <see cref="TextGene"/>
/// (Tools ▸ Kingdoms ▸ Apply Board does it).</para>
/// </remarks>
public class CastleHideAction : AnimalAction
{
    [SerializeField, Tooltip("Run to the castle instead of walking (uses stamina).")]
    bool run = true;
    [SerializeField, Tooltip("The sense whose token says whether the kingdom has a castle.")]
    string relevantSense = "Castle";

    KingdomBoard board;

    /// <inheritdoc/>
    protected override string DefaultDescription =>
        "go to the nearest castle of your kingdom and stay inside; enemies can't see or strike a soldier in its own castle";

    /// <summary>Finds the board.</summary>
    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        board = World.Service<KingdomBoard>();
    }

    /// <inheritdoc/>
    public override void Act(Animal a, ActContext c)
    {
        if (board == null || !board.NearestCastle(a.Position, a.Species.Id, out var point, out float d)) { c.Search(); return; }
        if (d <= 0f && board.CastleAt(a.Position, out string owner) && owner == a.Species.Id) { c.Stay(); return; }
        if (run) c.RunTo(point, stopAt: 0f);
        else c.WalkTo(point, stopAt: 0f);
    }

    /// <inheritdoc/>
    public override bool IsRelevant(ObservationView o)
    {
        var t = o.Token(relevantSense);
        return t != null && t != "none";
    }
}
