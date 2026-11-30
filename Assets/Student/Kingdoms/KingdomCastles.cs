using EvoSim;
using UnityEngine;

/// <summary>
/// The castles of the <see cref="KingdomBoard"/> as cover: a soldier inside one of its own kingdom's castles is hidden from
/// the enemy army (left out of its senses, never targeted or struck). Inside an enemy castle it is not protected.
/// </summary>
/// <remarks>
/// <para>Replaces the Lab 1 thickets (<see cref="CoverLayer"/>, random noise patches): the cover cells are exactly the
/// board's castle squares, so they never change during a run and the ground view draws them as before. Food never grows
/// in them (the food layer keeps cover free of food).</para>
/// <para><b>In a scene.</b> On the World's <c>Environment/Castles</c> object, in place of the thickets' CoverLayer
/// (Tools ▸ Kingdoms ▸ Apply Board does it). It needs a <see cref="KingdomBoard"/> in the World.</para>
/// </remarks>
public class KingdomCastles : CoverLayer
{
    KingdomBoard board;

    /// <summary>Lays the cover grid without noise, then marks every castle cell of the board.</summary>
    /// <inheritdoc/>
    public override void Initialize()
    {
        SetFraction(0f);                         // no random thickets: the base only lays an empty grid
        base.Initialize();
        board = World.Service<KingdomBoard>();
        if (board == null) { Debug.LogWarning("KingdomCastles: no KingdomBoard under the World, so no castle.", this); return; }
        if (Grid == null) return;
        foreach (var (r, _) in board.Castles)
            for (int z = r.yMin; z < r.yMax; z++)
                for (int x = r.xMin; x < r.xMax; x++)
                    SetCover(new Vector3(x + 0.5f, 0f, z + 0.5f), true);
    }

    /// <summary>Hidden only inside a castle of its own kingdom, and only from the species that threaten it.</summary>
    /// <inheritdoc/>
    public override bool IsHiddenFrom(Animal a, Species from)
    {
        if (board == null || !Hides(a.Species, from) || !InCover(a.Position)) return false;
        return board.CastleAt(a.Position, out string owner) && owner == a.Species.Id;
    }
}
