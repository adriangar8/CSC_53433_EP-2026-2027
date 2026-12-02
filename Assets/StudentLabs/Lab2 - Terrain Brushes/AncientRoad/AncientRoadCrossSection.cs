using UnityEngine;

// The shape of the road across its width. u is the signed lateral distance from the centreline and
// Offset(u) the height relative to the design level of the carriageway edge:
//
//   |u| <= w                carriageway   c (1 - (u/w)^2)                      parabolic camber
//   w < |u| <= w + s        shoulder      -m (|u| - w)                         constant fall
//   w + s < |u| <= F        ditch         -m s - D (1 - cos(2 pi t)) / 2       raised cosine, t in [0,1]
//   inside the carriageway  ruts          -R sum over the two wheels of exp(-(u - o -+ g/2)^2 / (2 sigma^2))
//
// Resolution: features narrower than the heightmap can show are pre-filtered: a trough is widened and
// made shallower while keeping its cross-section area, so the same road looks the same at any
// resolution and does not alias into jagged holes.
public struct AncientRoadCrossSection
{
    public float halfWidth;       // w
    public float crown;           // c
    public float shoulderWidth;   // s
    public float shoulderSlope;   // m
    public float ditchWidth;      // widened for the grid
    public float ditchDepth;      // D, after pre-filtering and the walkability limit
    public float rutHalfGauge;    // g / 2
    public float rutSigma;        // widened for the grid
    public float rutDepth;        // R, after pre-filtering
    public float rutOffset;       // o, sideways wander of both ruts

    // Distance from the centreline to the outer edge of the ditch
    public float FormationHalfWidth => halfWidth + shoulderWidth + ditchWidth;

    // Widens a feature of width "width" and amplitude "amplitude" by a blur of size "blur" (Gaussian
    // convolution: widths add in quadrature), keeping width * amplitude, i.e. the area, constant.
    public static void Prefilter(float width, float amplitude, float blur, out float newWidth, out float newAmplitude)
    {
        newWidth = Mathf.Sqrt(width * width + blur * blur);
        newAmplitude = newWidth > 0 ? amplitude * width / newWidth : 0;
    }

    // cell: spacing of the grid the shape will be sampled on
    public static AncientRoadCrossSection Create(AncientRoadSettings s, float cell, float halfWidth, float ditchScale, float rutOffset)
    {
        var c = new AncientRoadCrossSection
        {
            halfWidth = Mathf.Max(0.25f, halfWidth),
            crown = s.crownHeight,
            shoulderWidth = s.shoulderWidth,
            shoulderSlope = s.shoulderSlope,
            rutHalfGauge = s.rutGauge * 0.5f,
            rutOffset = rutOffset,
        };
        c.ditchWidth = 0;
        c.ditchDepth = 0;
        if (s.ditchWidth > 0)
        {
            Prefilter(s.ditchWidth, s.ditchDepth, cell, out c.ditchWidth, out float depth);
            // Steepest slope of the raised cosine is pi D / width: limit D so it stays below the walkable slope
            float limit = c.ditchWidth * Mathf.Tan(s.maxSurfaceSlope * Mathf.Deg2Rad) / Mathf.PI;
            c.ditchDepth = Mathf.Min(depth, limit) * Mathf.Clamp01(ditchScale);
        }
        Prefilter(s.rutSigma, s.rutDepth, 0.6f * cell, out c.rutSigma, out c.rutDepth);
        return c;
    }

    public float Offset(float u)
    {
        float a = Mathf.Abs(u);
        float h;
        if (a <= halfWidth)
        {
            float t = a / halfWidth;
            h = crown * (1 - t * t);
        }
        else if (a <= halfWidth + shoulderWidth)
        {
            h = -shoulderSlope * (a - halfWidth);
        }
        else
        {
            h = -shoulderSlope * shoulderWidth;
            if (a < FormationHalfWidth)
            {
                float t = (a - halfWidth - shoulderWidth) / ditchWidth;
                h -= ditchDepth * 0.5f * (1 - Mathf.Cos(2 * Mathf.PI * t));
            }
        }
        return h - rutDepth * RutMask(u);
    }

    // 1 in the middle of a wheel rut, 0 away from the ruts; fades out at the carriageway edge
    public float RutMask(float u)
    {
        float a = Mathf.Abs(u);
        if (a >= halfWidth)
            return 0;
        float window = 1 - AncientRoadMath.SmoothStep(halfWidth - 2 * rutSigma, halfWidth, a);
        float left = (u - rutOffset + rutHalfGauge) / rutSigma;
        float right = (u - rutOffset - rutHalfGauge) / rutSigma;
        return window * Mathf.Min(1f, Mathf.Exp(-0.5f * left * left) + Mathf.Exp(-0.5f * right * right));
    }
}

// Small shared formulas
public static class AncientRoadMath
{
    // 0 below a, 1 above b, smooth Hermite curve 3t^2 - 2t^3 between (b may equal a)
    public static float SmoothStep(float a, float b, float x)
    {
        if (b - a < 1e-6f)
            return x < a ? 0 : 1;
        float t = Mathf.Clamp01((x - a) / (b - a));
        return t * t * (3 - 2 * t);
    }

    // Maximum with a rounded corner of size k (polynomial smooth max); the plain maximum when k = 0
    public static float SmoothMax(float a, float b, float k)
    {
        float m = Mathf.Max(a, b);
        if (k <= 1e-6f)
            return m;
        float h = Mathf.Max(k - Mathf.Abs(a - b), 0) / k;
        return m + h * h * k * 0.25f;
    }

    public static float SmoothMin(float a, float b, float k)
    {
        return -SmoothMax(-a, -b, k);
    }
}
