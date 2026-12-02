using EvoSim;
using UnityEngine;

/// <summary>
/// Tournament only (T6b): starts the two armies next to each other. At the first tick it moves every founder of both kingdoms
/// into a contact band along the border, on its own side, so that fighting can decide the match (with the board's own placement,
/// at least 30 m from the border, an army meets the other one only after foraging).
/// </summary>
/// <remarks>
/// <para><b>Why a phase.</b> A <see cref="TickPhase"/> placed first under Phases runs at the start of tick 0, after the board's
/// <see cref="KingdomBoard.OnBorn"/> has placed the founders (at spawn) and before any other phase, hence before the first Act. A service
/// hooked on <c>OnBorn</c> would depend on its hierarchy position relative to the board; a phase does not.</para>
/// <para><b>Band.</b> A founder of the lower or upper kingdom (<see cref="KingdomBoard.LowerKingdom"/>, <see cref="KingdomBoard.UpperKingdom"/>)
/// gets a point of the ground, drawn uniformly by rejection, that is on its own side (<see cref="KingdomBoard.SignedDepth"/> has its
/// sign), at depth 0 &lt; d &lt;= <see cref="Width"/>, walkable and in no castle (the tests <see cref="KingdomBoard.OnBorn"/> applies), then snapped to
/// the ground; <c>Position</c> and <c>PreviousPosition</c> are set and the spatial index told. Species in the world's order, animals in
/// creation order. Only founders move (the tournament has no births and no immigrants). A founder for which no point is found
/// in 5000 draws stays where the board put it (counted in <see cref="Failed"/>, one warning).</para>
/// <para><b>Randomness.</b> Its own stream, <c>World.Random.Get("tournament/contact")</c>, so no other stream changes.
/// <b>Width 0 (default) is a strict no-op</b>: <see cref="Run"/> returns before reading the board or drawing a number, so a scenario
/// that does not set the width gives the same run, hash included, as a world without the component.</para>
/// <para><b>Setting.</b> Scenario path <c>ContactStart/width</c> (see <see cref="FieldPath"/>).</para>
/// </remarks>
public class ContactStart : TickPhase
{
    const int Draws = 5000;

    [SerializeField, Min(0f), Tooltip("Meters from the border, on each army's own side, within which the founders start. 0 = off (no-op).")]
    float width = 0f;

    RandomStream rng;
    bool done;

    /// <summary>The band's width in meters; 0 = off.</summary>
    public float Width => width;
    /// <summary>Founders moved by the last <see cref="Apply"/>.</summary>
    public int Moved { get; private set; }
    /// <summary>Founders for which no point was found in the last <see cref="Apply"/>.</summary>
    public int Failed { get; private set; }

    /// <summary>Sets the width from code (tests); 0 = off.</summary>
    /// <param name="meters">Band width in meters.</param>
    public void Configure(float meters) => width = meters;

    /// <inheritdoc/>
    public override void Initialize()
    {
        rng = null;
        done = false;
        Moved = Failed = 0;
    }

    /// <inheritdoc/>
    public override void Validate(ValidationReport report)
    {
        if (width > 0f && World.Service<KingdomBoard>() == null)
            report.Error("V-91", this, "ContactStart needs a KingdomBoard in the World.");
    }

    /// <inheritdoc/>
    public override void Run(TickContext t)
    {
        if (width <= 0f || done) return;
        done = true;
        Apply();
    }

    /// <summary>Moves the founders into the band now (what the first tick does).</summary>
    /// <returns>The number of founders moved.</returns>
    public int Apply()
    {
        Moved = Failed = 0;
        var board = World.Service<KingdomBoard>();
        if (width <= 0f || board == null || World.Ground == null) return 0;
        rng ??= World.Random.Get("tournament/contact");
        var b = World.Ground.Bounds;
        foreach (var s in World.AllSpecies)
        {
            bool lower = s.Id == board.LowerKingdom;
            if (!lower && s.Id != board.UpperKingdom) continue;
            foreach (var a in s.Animals)
            {
                if (a.Origin != "founder") continue;
                bool placed = false;
                for (int i = 0; i < Draws && !placed; i++)
                {
                    var p = new Vector3(rng.Range(b.xMin, b.xMax), 0f, rng.Range(b.yMin, b.yMax));
                    float d = board.SignedDepth(p);
                    if ((d > 0f) != lower || Mathf.Abs(d) > width) continue;
                    if (!World.Ground.IsWalkable(p) || board.CastleAt(p, out _)) continue;
                    p = World.Ground.OnGround(p);
                    a.Position = p;
                    a.PreviousPosition = p;
                    World.Space.Moved(a);
                    placed = true;
                }
                if (placed) Moved++; else Failed++;
            }
        }
        if (Failed > 0) Debug.LogWarning($"ContactStart: no point in the band for {Failed} founders, left where the board put them");
        return Moved;
    }
}
