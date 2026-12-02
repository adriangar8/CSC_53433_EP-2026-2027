using System;
using UnityEngine;

/// <summary>How the fractal deformation moves the wall line sideways.</summary>
public enum WallDeformMode { MidpointDisplacement, FractalNoise }

/// <summary>Shape of the outward projections grown on long edges before the fractal deformation.</summary>
public enum WallBastionShape { None, Koch, Square }

/// <summary>What stands on top of the towers.</summary>
public enum WallRoofStyle { Mixed, Roofed, Crenellated }

/// <summary>What happens to wall sections whose ground lies under water.</summary>
public enum WallWaterMode { Skip, WarnOnly }

/// <summary>Every parameter of a castle wall. All lengths are in metres.</summary>
[Serializable]
public class WallSettings
{
    /// <summary>Narrowest gate opening: agents walk on a 1 m grid, so openings must be generous.</summary>
    public const float MinGateWidth = 4f;

    [Header("Drawn line")]
    [Tooltip("Douglas-Peucker tolerance: how far the simplified line may stray from the drawn stroke")]
    public float simplifyTolerance = 1.5f;
    [Tooltip("Shorter edges are merged")]
    public float minEdgeLength = 3f;
    [Tooltip("The loop closes when the stroke ends this close to its start")]
    public float closeDistance = 6f;
    [Tooltip("Open walls: swap which side is outside (moat, parapet and bastions)")]
    public bool flipOutside = false;

    [Header("Fractal deformation")]
    public int seed = 1;
    public WallDeformMode deformMode = WallDeformMode.MidpointDisplacement;
    [Tooltip("Largest sideways deviation from the drawn line; 0 gives a straight wall")]
    public float amplitude = 2f;
    [Tooltip("0 = gentle (Hurst exponent 1), 1 = jagged (Hurst exponent 0)")]
    [Range(0f, 1f)] public float roughness = 0.5f;
    [Tooltip("Recursion levels (midpoint) or octaves (noise)")]
    [Range(0, 6)] public int depth = 3;
    [Tooltip("The line is never subdivided below this length")]
    public float minSegment = 2.5f;
    [Tooltip("Largest wavelength of the noise mode")]
    public float noiseWavelength = 16f;
    public WallBastionShape bastionShape = WallBastionShape.None;
    [Range(1, 2)] public int bastionIterations = 1;
    [Tooltip("1 = true Koch triangle (equilateral); smaller = flatter")]
    [Range(0f, 1.2f)] public float bastionSize = 0.7f;
    [Tooltip("Only edges at least this long grow a bastion")]
    public float bastionMinEdge = 14f;

    [Header("Wall body")]
    public float height = 5f;
    public float thickness = 1.6f;
    [Tooltip("Extra half thickness at the foot of the wall")]
    public float batter = 0.2f;
    [Tooltip("How far the wall reaches below the lowest ground")]
    public float footing = 0.8f;
    [Tooltip("Wall tops move in steps of this height on slopes; 0 = tops follow the ground")]
    public float stepHeight = 0.5f;
    public float panelLength = 2.4f;
    [Tooltip("Size of the flat facets of the weathered stone")]
    public float facetSize = 1.2f;

    [Header("Crenellations")]
    public float parapetHeight = 0.55f;
    public float parapetThickness = 0.4f;
    public float merlonWidth = 0.7f;
    public float merlonGap = 0.5f;
    public float merlonHeight = 0.6f;

    [Header("Weathering")]
    [Tooltip("Fractal displacement of the stone surface")]
    [Range(0f, 0.25f)] public float weathering = 0.07f;
    [Tooltip("Ruin: broken merlons and ragged tops")]
    [Range(0f, 1f)] public float damage = 0.15f;

    [Header("Towers")]
    public bool towers = true;
    [Tooltip("Radius of a tower at its foot")]
    public float towerRadius = 2.2f;
    public float towerExtraHeight = 2.2f;
    [Range(4, 12)] public int towerSides = 8;
    public float towerSpacing = 22f;
    [Tooltip("Drawn corners sharper than this get a tower (degrees of turn)")]
    public float cornerAngle = 30f;
    public bool endTowers = true;
    public WallRoofStyle roofStyle = WallRoofStyle.Mixed;
    public float roofHeight = 2.8f;

    [Header("Gates")]
    [Tooltip("Gates added automatically to a closed loop (at least 1, or the town would be sealed)")]
    [Range(1, 4)] public int autoGates = 1;
    [Tooltip("Clear opening, at least 4 m")]
    public float gateWidth = 5f;
    [Tooltip("Height of the passage under the lintel")]
    public float gateHeight = 3.8f;
    [Tooltip("Place the first automatic gate on the side facing the target point")]
    public bool gatesFaceTarget = true;
    [Tooltip("World (x, z) the gates face, e.g. the river or the battlefield")]
    public Vector2 gateTarget = new Vector2(96f, 96f);

    [Header("Earthworks")]
    public bool shapeTerrain = true;
    [Tooltip("Half width of the level band under the wall")]
    public float foundationHalfWidth = 2.8f;
    public float foundationBlend = 4f;
    [Range(0f, 1f)] public float foundationStrength = 1f;
    public bool moat = false;
    public float moatDepth = 1.2f;
    [Tooltip("Level ground between the wall foot and the moat")]
    public float moatBerm = 1.5f;
    public float moatBottomWidth = 1.5f;
    [Tooltip("Horizontal width of each sloping bank; slope = pi * depth / (2 * width)")]
    public float moatBankWidth = 3.2f;
    public bool rampart = false;
    public float rampartHeight = 1f;
    public float rampartTopWidth = 1.5f;
    public float rampartBankWidth = 2.8f;
    [Tooltip("Remove terrain trees under the wall, the moat and the gates")]
    public bool clearTrees = true;

    [Header("Water and walkability")]
    public WallWaterMode waterMode = WallWaterMode.Skip;
    [Tooltip("World height of the water surface (use the TerrainGround value); below it is water")]
    public float waterLevel = -1f;
    public float waterMargin = 0.15f;
    [Tooltip("Steeper ground is not walkable in the simulation, in degrees")]
    public float maxWalkableSteepness = 35f;
    [Tooltip("Radius used for the walkability check")]
    public float agentRadius = 0.5f;

    /// <summary>Half thickness of the wall at its foot.</summary>
    public float HalfBase => thickness * 0.5f + batter;

    public WallSettings Clone() => (WallSettings)MemberwiseClone();

    /// <summary>A copy with every value brought into its legal range.</summary>
    public WallSettings Sanitized()
    {
        var c = Clone();
        c.simplifyTolerance = Mathf.Clamp(c.simplifyTolerance, 0.1f, 10f);
        c.minEdgeLength = Mathf.Clamp(c.minEdgeLength, 1f, 20f);
        c.closeDistance = Mathf.Clamp(c.closeDistance, 0f, 30f);
        c.amplitude = Mathf.Clamp(c.amplitude, 0f, 30f);
        c.roughness = Mathf.Clamp01(c.roughness);
        c.depth = Mathf.Clamp(c.depth, 0, 6);
        c.minSegment = Mathf.Clamp(c.minSegment, 1f, 20f);
        c.noiseWavelength = Mathf.Max(c.noiseWavelength, 2f);
        c.bastionIterations = Mathf.Clamp(c.bastionIterations, 1, 2);
        c.bastionSize = Mathf.Clamp(c.bastionSize, 0f, 1.2f);
        c.bastionMinEdge = Mathf.Max(c.bastionMinEdge, 6f);
        c.height = Mathf.Clamp(c.height, 2f, 30f);
        c.thickness = Mathf.Clamp(c.thickness, 0.8f, 6f);
        c.batter = Mathf.Clamp(c.batter, 0f, 1f);
        c.footing = Mathf.Clamp(c.footing, 0.1f, 5f);
        c.stepHeight = Mathf.Clamp(c.stepHeight, 0f, 3f);
        c.panelLength = Mathf.Clamp(c.panelLength, 1f, 8f);
        c.facetSize = Mathf.Clamp(c.facetSize, 0.5f, 4f);
        c.parapetHeight = Mathf.Clamp(c.parapetHeight, 0.1f, 2f);
        c.parapetThickness = Mathf.Clamp(c.parapetThickness, 0.15f, c.thickness * 0.45f);
        c.merlonWidth = Mathf.Clamp(c.merlonWidth, 0.3f, 3f);
        c.merlonGap = Mathf.Clamp(c.merlonGap, 0.2f, 3f);
        c.merlonHeight = Mathf.Clamp(c.merlonHeight, 0.1f, 2f);
        c.weathering = Mathf.Clamp(c.weathering, 0f, 0.25f);
        c.damage = Mathf.Clamp01(c.damage);
        c.towerRadius = Mathf.Clamp(c.towerRadius, c.HalfBase + 0.4f, 12f);
        c.towerExtraHeight = Mathf.Clamp(c.towerExtraHeight, 0f, 15f);
        c.towerSides = Mathf.Clamp(c.towerSides, 4, 12);
        c.towerSpacing = Mathf.Max(c.towerSpacing, c.towerRadius * 3f);
        c.cornerAngle = Mathf.Clamp(c.cornerAngle, 5f, 170f);
        c.roofHeight = Mathf.Clamp(c.roofHeight, 0.5f, 10f);
        c.autoGates = Mathf.Clamp(c.autoGates, 1, 4);
        c.gateWidth = Mathf.Clamp(c.gateWidth, MinGateWidth, 20f);
        c.gateHeight = Mathf.Clamp(c.gateHeight, 3.2f, 15f);
        c.foundationHalfWidth = Mathf.Clamp(c.foundationHalfWidth, c.HalfBase + 0.5f, 20f);
        c.foundationBlend = Mathf.Clamp(c.foundationBlend, 0.5f, 20f);
        c.foundationStrength = Mathf.Clamp01(c.foundationStrength);
        c.moatDepth = Mathf.Clamp(c.moatDepth, 0f, 8f);
        c.moatBerm = Mathf.Clamp(c.moatBerm, 0f, 10f);
        c.moatBottomWidth = Mathf.Clamp(c.moatBottomWidth, 0f, 10f);
        c.moatBankWidth = Mathf.Clamp(c.moatBankWidth, 0.5f, 15f);
        c.rampartHeight = Mathf.Clamp(c.rampartHeight, 0f, 6f);
        c.rampartTopWidth = Mathf.Clamp(c.rampartTopWidth, 0f, 10f);
        c.rampartBankWidth = Mathf.Clamp(c.rampartBankWidth, 0.5f, 15f);
        c.waterMargin = Mathf.Clamp(c.waterMargin, 0f, 3f);
        c.maxWalkableSteepness = Mathf.Clamp(c.maxWalkableSteepness, 1f, 89f);
        c.agentRadius = Mathf.Clamp(c.agentRadius, 0f, 1.5f);
        return c;
    }
}
