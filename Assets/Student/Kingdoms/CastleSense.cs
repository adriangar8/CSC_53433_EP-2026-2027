using System.Collections.Generic;
using EvoSim;
using UnityEngine;

/// <summary>
/// Where the nearest castle of the soldier's own kingdom is: inside, close, near, far, or none (no castle). A soldier
/// always knows its way home, so this sense is not limited by vision.
/// </summary>
/// <remarks>
/// <para>Tokens, in order: <c>inside</c>, <c>close</c> (within <c>closeDistance</c>), <c>near</c> (within
/// <c>nearDistance</c>), <c>far</c>, <c>none</c>. The <see cref="CastleHideAction"/> is relevant only when a castle
/// exists.</para>
/// <para><b>In a scene.</b> On a child named <c>Castle</c> of each army's <c>Senses</c> object (Tools ▸ Kingdoms ▸ Apply
/// Board does it). It needs a <see cref="KingdomBoard"/> in the World.</para>
/// </remarks>
public class CastleSense : Sense
{
    static readonly IReadOnlyList<string> tokens = System.Array.AsReadOnly(new[] { "inside", "close", "near", "far", "none" });

    [SerializeField, Min(0.5f), Tooltip("A castle within this distance is close, in meters.")]
    float closeDistance = 5f;
    [SerializeField, Min(1f), Tooltip("A castle within this distance is near, in meters (beyond: far).")]
    float nearDistance = 20f;

    KingdomBoard board;

    /// <inheritdoc/>
    public override IReadOnlyList<string> Tokens => tokens;

    /// <inheritdoc/>
    protected override string DefaultLabel => "Castle";

    /// <summary>Finds the board.</summary>
    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        board = World.Service<KingdomBoard>();
    }

    /// <inheritdoc/>
    public override int Read(Animal a, SenseContext s)
    {
        if (board == null || !board.NearestCastle(a.Position, a.Species.Id, out _, out float d)) return 4;
        if (d <= 0f) return 0;
        if (d <= closeDistance) return 1;
        return d <= nearDistance ? 2 : 3;
    }

    /// <summary>V1: <c>Castle: near.</c>; V2: a sentence such as "Our nearest castle is 5 to 20 meters away.".</summary>
    /// <inheritdoc/>
    public override string Write(int token, TextStyle style)
    {
        if (style != TextStyle.V2) return $"{Label}: {tokens[token]}.";
        string close = Bands.Number(closeDistance), near = Bands.Number(nearDistance);
        switch (token)
        {
            case 0: return "I am inside our castle: the enemy can't see or strike me here.";
            case 1: return $"Our nearest castle is less than {close} meters away.";
            case 2: return $"Our nearest castle is {close} to {near} meters away.";
            case 3: return $"Our nearest castle is more than {near} meters away.";
            default: return "Our kingdom has no castle.";
        }
    }
}
