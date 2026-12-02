using System;
using UnityEngine;

// All the numbers of the ancient road brush. Lengths and heights are in metres, angles in degrees.
// A plain serialisable class, so the maths can run (and be tested) without a MonoBehaviour.
[Serializable]
public class AncientRoadSettings
{
    [Tooltip("Same seed + same stroke + same terrain = exactly the same road.")]
    public int seed = 1348;

    [Header("Path")]
    [Tooltip("Spacing of the final centreline samples.")]
    [Range(0.25f, 2f)] public float sampleStep = 0.5f;
    [Tooltip("Spacing of the spline control points. Larger = smoother, follows the stroke less closely.")]
    [Range(2f, 12f)] public float controlSpacing = 4f;
    [Tooltip("Sharper bends than this radius are widened.")]
    [Range(0f, 20f)] public float minRadius = 5f;
    [Tooltip("How far the road may leave your stroke to find easier ground (0 = follow the stroke exactly).")]
    [Range(0f, 15f)] public float routeCorridor = 4f;
    [Tooltip("Sideways meander of an old road.")]
    [Range(0f, 2f)] public float wanderAmplitude = 0.35f;
    [Range(4f, 40f)] public float wanderWavelength = 14f;
    [Tooltip("A stroke starting or ending this close to an existing road is joined to it (0 = off).")]
    [Range(0f, 8f)] public float junctionSnap = 3f;

    [Header("Cross-section")]
    [Tooltip("Width of the carriageway (the travelled surface).")]
    [Range(1.5f, 8f)] public float width = 3.5f;
    [Tooltip("Height of the crown (middle) above the carriageway edges.")]
    [Range(0f, 0.4f)] public float crownHeight = 0.10f;
    [Range(0f, 2f)] public float shoulderWidth = 0.6f;
    [Tooltip("Fall of the shoulder, metres per metre.")]
    [Range(0f, 0.3f)] public float shoulderSlope = 0.07f;
    [Range(0f, 3f)] public float ditchWidth = 1.4f;
    [Tooltip("Limited automatically so that the ditch sides stay walkable.")]
    [Range(0f, 1f)] public float ditchDepth = 0.25f;
    [Tooltip("Distance between the two wheel ruts (cart axle).")]
    [Range(0.8f, 2.5f)] public float rutGauge = 1.4f;
    [Tooltip("Standard deviation (sigma) of the Gaussian rut profile.")]
    [Range(0.05f, 0.5f)] public float rutSigma = 0.16f;
    [Range(0f, 0.25f)] public float rutDepth = 0.08f;

    [Header("Ancient irregularity")]
    [Tooltip("Relative width variation (0.15 = +-15 %).")]
    [Range(0f, 0.5f)] public float widthVariation = 0.15f;
    [Range(3f, 40f)] public float widthWavelength = 11f;
    [Tooltip("Ragged edges, each side independent.")]
    [Range(0f, 0.8f)] public float edgeNoise = 0.22f;
    [Range(0.5f, 10f)] public float edgeWavelength = 2.5f;
    [Range(0f, 0.15f)] public float surfaceNoise = 0.03f;
    [Range(0.5f, 8f)] public float surfaceWavelength = 2.2f;
    [Tooltip("Probability of a pothole in each square of side Pothole Spacing.")]
    [Range(0f, 1f)] public float potholeChance = 0.3f;
    [Range(1.5f, 12f)] public float potholeSpacing = 3.5f;
    [Range(0.2f, 1.5f)] public float potholeRadius = 0.6f;
    [Range(0f, 0.3f)] public float potholeDepth = 0.08f;

    [Header("Paving (cellular noise)")]
    [Tooltip("Average size of a cobble / flagstone.")]
    [Range(0.2f, 2f)] public float stoneSize = 0.8f;
    [Tooltip("Relief of the stones. Only carved if the heightmap is fine enough to show them.")]
    [Range(0f, 0.15f)] public float stoneRelief = 0.04f;
    [Range(0.02f, 0.4f)] public float jointWidth = 0.1f;
    [Tooltip("Share of the old paving that survives: 0 = dirt road, 1 = fully paved.")]
    [Range(0f, 1f)] public float paving = 0.65f;
    [Tooltip("Size of the patches where stones are missing.")]
    [Range(1f, 20f)] public float pavingPatch = 6f;
    [Tooltip("How much of the stone is worn away down to dirt inside the wheel ruts.")]
    [Range(0f, 1f)] public float rutWear = 0.85f;

    [Header("Terrain awareness")]
    [Tooltip("Steepest grade along the road (0.12 = 12 %, about what an ox cart can manage).")]
    [Range(0.02f, 0.35f)] public float maxGrade = 0.12f;
    [Tooltip("Sigma of the Gaussian smoothing of the longitudinal profile.")]
    [Range(0f, 20f)] public float profileSmoothing = 4f;
    [Tooltip("Choose the cut / fill mix so that the earth removed equals the earth added along the centreline.")]
    public bool autoCutFillBalance = true;
    [Tooltip("Used when auto balance is off: 1 = only cut, 0 = only fill.")]
    [Range(0f, 1f)] public float cutShare = 0.5f;
    [Tooltip("Deepest cutting or highest embankment. Where the maximum grade would need more, the grade is raised " +
             "locally (up to a walkable 25 degrees) and a warning is shown.")]
    [Range(1f, 15f)] public float maxEarthwork = 4f;
    [Tooltip("Slope of the banks of cuttings and embankments.")]
    [Range(10f, 34f)] public float batterAngle = 30f;
    [Tooltip("Furthest distance a bank may reach beyond the ditches.")]
    [Range(1f, 30f)] public float maxBatterWidth = 20f;
    [Tooltip("The finished surface is relaxed until no road sample is steeper than this (the simulation blocks above 35).")]
    [Range(15f, 32f)] public float maxSurfaceSlope = 30f;

    [Header("Water")]
    [Tooltip("Treat ground below the water level as river: it is never carved and becomes a bridge site.")]
    public bool useWaterLevel = true;
    [Tooltip("World height of the water surface (the same value as TerrainGround's water level).")]
    public float waterLevel = 0f;
    [Tooltip("Minimum height of a bridge deck above the water.")]
    [Range(0.2f, 5f)] public float deckClearance = 1f;
    [Tooltip("Distance kept between the end of the road and the water's edge.")]
    [Range(0f, 6f)] public float abutmentSetback = 1.5f;
    [Tooltip("Dry ground is never carved lower than this above the water.")]
    [Range(0f, 1f)] public float dryMargin = 0.15f;

    [Header("Texture layers (index in the Terrain's layer list, -1 = skip)")]
    public int stoneLayer = 2;
    public int dirtLayer = 3;
    public int vergeLayer = 0;
    [Range(0f, 1f)] public float paintStrength = 1f;
    [Range(0f, 1f)] public float vergeStrength = 0.75f;

    [Header("Vegetation clearance beyond the ditches")]
    [Range(0f, 6f)] public float treeClearance = 1f;
    [Range(0f, 3f)] public float detailClearance = 0.3f;

    // A copy with every value forced into a range where no formula divides by zero. The inspector's
    // sliders already do this; the copy protects values set from code.
    public AncientRoadSettings Sanitized()
    {
        var s = (AncientRoadSettings)MemberwiseClone();
        s.sampleStep = Mathf.Clamp(sampleStep, 0.2f, 2f);
        s.controlSpacing = Mathf.Clamp(controlSpacing, 1f, 30f);
        s.minRadius = Mathf.Max(0f, minRadius);
        s.routeCorridor = Mathf.Max(0f, routeCorridor);
        s.wanderAmplitude = Mathf.Max(0f, wanderAmplitude);
        s.wanderWavelength = Mathf.Max(1f, wanderWavelength);
        s.width = Mathf.Max(1f, width);
        s.crownHeight = Mathf.Max(0f, crownHeight);
        s.shoulderWidth = Mathf.Max(0f, shoulderWidth);
        s.shoulderSlope = Mathf.Max(0f, shoulderSlope);
        s.ditchWidth = Mathf.Max(0f, ditchWidth);
        s.ditchDepth = Mathf.Max(0f, ditchDepth);
        s.rutSigma = Mathf.Max(0.02f, rutSigma);
        s.rutDepth = Mathf.Max(0f, rutDepth);
        s.widthWavelength = Mathf.Max(0.5f, widthWavelength);
        s.edgeWavelength = Mathf.Max(0.25f, edgeWavelength);
        s.surfaceWavelength = Mathf.Max(0.25f, surfaceWavelength);
        s.potholeSpacing = Mathf.Max(0.5f, potholeSpacing);
        s.potholeRadius = Mathf.Clamp(potholeRadius, 0f, s.potholeSpacing * 0.5f);
        s.stoneSize = Mathf.Max(0.1f, stoneSize);
        s.jointWidth = Mathf.Max(0.01f, jointWidth);
        s.pavingPatch = Mathf.Max(0.5f, pavingPatch);
        s.maxGrade = Mathf.Clamp(maxGrade, 0.01f, 0.6f);
        s.profileSmoothing = Mathf.Max(0f, profileSmoothing);
        s.cutShare = Mathf.Clamp01(cutShare);
        s.maxEarthwork = Mathf.Max(0.5f, maxEarthwork);
        s.batterAngle = Mathf.Clamp(batterAngle, 5f, 34f);
        s.maxBatterWidth = Mathf.Max(0.5f, maxBatterWidth);
        s.maxSurfaceSlope = Mathf.Clamp(maxSurfaceSlope, 10f, 32f);
        s.deckClearance = Mathf.Max(0f, deckClearance);
        s.abutmentSetback = Mathf.Max(0f, abutmentSetback);
        s.dryMargin = Mathf.Max(0f, dryMargin);
        return s;
    }
}
