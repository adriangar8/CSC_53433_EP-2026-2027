using UnityEngine;

/// <summary>
/// Puts building models on the board's castle squares (Lab 3: objects on the terrain): a keep on each capital, a tower
/// on each other castle, and a few houses round each capital (the capitals can be left to their own walled castles). Exact places from the <see cref="KingdomBoard"/>, so they
/// always match the squares the simulation uses (a soldier in its castle's square is safe).
/// </summary>
/// <remarks>
/// <para>Put it on the "Castles" object under the World and press "Place buildings" in its inspector (Edit mode; the code is
/// in Assets/Student/Editor/KingdomCastleBuilderEditor.cs). It owns its children: every press deletes them and places the
/// buildings again (Ctrl+Z undoes a press).</para>
/// <para>Each model is measured (the box around its meshes at scale 1), scaled uniformly so its footprint's longer side is
/// fill × the square's side, centred on the square, set on the terrain (its lowest point at the ground's height at the
/// centre) and turned so that its front (+Z of the model, plus doorYaw) faces the middle of the map. Houses stand on a
/// ring round the capital, outside its square, at evenly spaced angles; a spot on a garden or off the map is skipped.</para>
/// <para>Team colour: in every placed renderer, a material whose name contains teamSlot is replaced by the kingdom's material.</para>
/// </remarks>
public class KingdomCastleBuilder : MonoBehaviour
{
    [Header("Models")]
    [Tooltip("On each capital (e.g. Art/Castle/Quaternius_UltimateFantasyRTS/Wonder_SecondAge_Level3).")]
    public GameObject keep;
    [Tooltip("On each other castle (e.g. WatchTower_SecondAge_Level3).")]
    public GameObject tower;
    [Tooltip("Round each capital (e.g. Art/Town/Quaternius_MedievalVillage/Buildings/House_1 ... House_4, Blacksmith). Empty = no houses.")]
    public GameObject[] houses = new GameObject[0];

    [Header("What to place")]
    [Tooltip("A keep and houses on each capital. Untick when the capitals have their own walled castles (Tools ▸ Kingdoms ▸ Build Capital Castles): then only the other castles get a tower.")]
    public bool capitals = true;

    [Header("Size and placement")]
    [Range(0.2f, 1f), Tooltip("Longer side of the keep's footprint, as a share of the capital's square.")]
    public float keepFill = 0.75f;
    [Range(0.2f, 1f), Tooltip("Longer side of the tower's footprint, as a share of the castle's square.")]
    public float towerFill = 0.6f;
    [Min(0.5f), Tooltip("Longer side of a house's footprint, in meters.")]
    public float houseSize = 4f;
    [Range(0, 16), Tooltip("Houses round each capital.")]
    public int housesPerCapital = 6;
    [Min(0f), Tooltip("Gap between the capital's square and the houses' centres, in meters.")]
    public float houseGap = 4f;
    [Range(-180f, 180f), Tooltip("Turn added to every building, in degrees: use 180 if the doors face away from the middle of the map.")]
    public float doorYaw = 0f;

    [Header("Team colours")]
    [Tooltip("Materials whose name contains this are recoloured (Quaternius models: \"Main\" is the coloured part). Empty = no recolouring.")]
    public string teamSlot = "Main";
    [Tooltip("Material for the lower (red) kingdom.")]
    public Material lowerKingdom;
    [Tooltip("Material for the upper (blue) kingdom.")]
    public Material upperKingdom;
}
