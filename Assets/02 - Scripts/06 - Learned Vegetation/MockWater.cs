using System.Collections.Generic;
using UnityEngine;

// Stand-in water until the scene has real water: a list of ponds and river pieces on the terrain.
// Coordinates are terrain grid cells, like the ones brushes receive.
// To switch to real water later, only DistanceTo has to change.
public class MockWater : MonoBehaviour {

    [System.Serializable]
    public class Segment {
        [Tooltip("Start, in terrain grid cells (x, z).")]
        public Vector2 from;
        [Tooltip("End. Same as From = a round pond.")]
        public Vector2 to;
        [Tooltip("Half width, in grid cells.")]
        public float radius = 10;
    }

    [Tooltip("Ponds and river pieces. Positions are terrain grid cells.")]
    public List<Segment> water = new List<Segment>();

    [Tooltip("Colour of the outline drawn in the Scene view.")]
    public Color gizmoColor = new Color(0.2f, 0.5f, 1f, 1f);

    // Distance in grid cells from (x, z) to the nearest water edge: 0 inside water, infinity if there is none
    public float DistanceTo(float x, float z) {
        float best = float.PositiveInfinity;
        Vector2 p = new Vector2(x, z);
        foreach (Segment s in water) {
            Vector2 ab = s.to - s.from;
            float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - s.from, ab) / ab.sqrMagnitude) : 0;
            best = Mathf.Min(best, Mathf.Max(Vector2.Distance(p, s.from + t * ab) - s.radius, 0));
        }
        return best;
    }

    // Mock water for testing: three ponds in the lowest ground, well apart from each other and from the border.
    // Runs when the component is added; also in its menu. Edit the list by hand afterwards.
    [ContextMenu("Place mock ponds in low ground")]
    private void Reset() {
        PlaceInLowGround(null);
    }

    // blocked(centre, radius), in grid cells, says where no pond may go
    public void PlaceInLowGround(System.Func<Vector2, float, bool> blocked) {
        water.Clear();
        Terrain t = GetComponent<Terrain>();
        if (t == null || t.terrainData == null) return;
        int cells = t.terrainData.heightmapResolution;
        float[,] h = t.terrainData.GetHeights(0, 0, cells, cells);
        int margin = cells / 10, step = Mathf.Max(cells / 64, 1);
        float radius = cells / 40f;
        for (int n = 0; n < 3; n++) {
            Vector2 best = Vector2.zero;
            float low = float.MaxValue;
            for (int z = margin; z < cells - margin; z += step) {
                for (int x = margin; x < cells - margin; x += step) {
                    Vector2 p = new Vector2(x, z);
                    if (h[z, x] >= low || water.Exists(s => Vector2.Distance(s.from, p) < cells / 4f)) continue;
                    if (blocked != null && blocked(p, radius)) continue;
                    low = h[z, x];
                    best = p;
                }
            }
            if (low == float.MaxValue) return;
            water.Add(new Segment { from = best, to = best, radius = radius });
        }
    }

    // Flat blue discs where the water is (Scene view; in Game view with Gizmos switched on)
    private void OnDrawGizmos() {
        Terrain t = GetComponent<Terrain>();
        if (t == null || t.terrainData == null) return;
        Mesh disc = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
        Vector3 size = t.terrainData.size;
        float cells = t.terrainData.heightmapResolution;
        Gizmos.color = gizmoColor;
        foreach (Segment s in water) {
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(s.from, s.to) / Mathf.Max(s.radius, 1)));
            for (int i = 0; i <= (s.from == s.to ? 0 : steps); i++) {
                Vector2 c = Vector2.Lerp(s.from, s.to, (float)i / steps);
                Vector3 world = t.transform.position + new Vector3(c.x / cells * size.x, 0, c.y / cells * size.z);
                world.y = t.SampleHeight(world) + t.transform.position.y + 0.3f;
                Gizmos.DrawMesh(disc, world, Quaternion.identity,
                    new Vector3(2 * s.radius / cells * size.x, 0.05f, 2 * s.radius / cells * size.z));
            }
        }
    }
}
