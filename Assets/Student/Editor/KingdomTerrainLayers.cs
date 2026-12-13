using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools ▸ Kingdoms ▸ Create Low-Poly Terrain Layers: nine terrain layers (eight flat colours and low-poly flagstones) for the low-poly look of the models
/// (Quaternius, Kenney), made by us, so they can live in the public repo. Each texture is one colour with a very faint
/// periodic value noise (±amplitude), so it tiles without seams and large areas do not look like plastic.
/// </summary>
/// <remarks>Written to Assets/Student/Terrain/Layers/. Running it again rewrites the textures and keeps the layer assets
/// (and every reference to them); change a colour here, or tint a layer in its own inspector.</remarks>
public static class KingdomTerrainLayers
{
    public const string Folder = "Assets/Student/Terrain/Layers";
    const int Size = 64;              // texture side, in pixels
    const int Cells = 8;              // noise lattice cells per side (periodic: the texture tiles)
    const float Amplitude = 0.035f;   // ± brightness of the noise
    const float TileMeters = 6f;      // one texture repeat on the terrain, in meters

    static readonly (string name, Color colour)[] Layers =
    {
        ("Grass",     new Color(0.44f, 0.64f, 0.27f)),
        ("GrassDark", new Color(0.31f, 0.53f, 0.22f)),
        ("Dirt",      new Color(0.69f, 0.55f, 0.36f)),
        ("Rock",      new Color(0.55f, 0.53f, 0.50f)),
        ("Soil",      new Color(0.47f, 0.32f, 0.20f)),
        ("Stone",     new Color(0.68f, 0.66f, 0.61f)),
        ("Water",     new Color(0.33f, 0.56f, 0.70f)),
        ("Cobble",    new Color(0.52f, 0.47f, 0.41f)),
        ("Paving",    new Color(0.62f, 0.58f, 0.50f)),                       // big flat flagstones (see Paving())
    };
    const float PavingTileMeters = 3f;        // one repeat of the paving: 11 big stones
    static readonly Color PavingJoint = new Color(0.55f, 0.47f, 0.34f);      // joints filled with the road's dirt

    [MenuItem("Tools/Kingdoms/Create Low-Poly Terrain Layers")]
    static void Create()
    {
        Directory.CreateDirectory(Folder);
        int seed = 1;
        foreach (var (name, colour) in Layers)
        {
            string png = $"{Folder}/{name}.png";
            bool paving = name == "Paving";
            File.WriteAllBytes(png, (paving ? Paving(colour, seed++) : Texture(colour, seed++)).EncodeToPNG());
            AssetDatabase.ImportAsset(png, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(png);
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Bilinear;
            importer.mipmapEnabled = true;
            importer.sRGBTexture = true;
            importer.SaveAndReimport();

            string path = $"{Folder}/{name}.terrainlayer";
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            bool isNew = layer == null;
            if (isNew) layer = new TerrainLayer();
            layer.diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(png);
            layer.tileSize = paving ? new Vector2(PavingTileMeters, PavingTileMeters) : new Vector2(TileMeters, TileMeters);
            layer.specular = Color.black;
            layer.metallic = 0f;
            layer.smoothness = 0f;
            if (isNew) AssetDatabase.CreateAsset(layer, path);
            else EditorUtility.SetDirty(layer);
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"KingdomTerrainLayers: {Layers.Length} layers in {Folder} (Grass, GrassDark, Dirt, Rock, Soil, Stone, Water, Cobble, Paving)");
        Selection.activeObject = AssetDatabase.LoadAssetAtPath<Object>(Folder);
    }

    /// <summary>
    /// Low-poly flagstones that tile: a few big polygonal stones (a periodic Voronoi diagram of 11 random points: each
    /// pixel belongs to its nearest point, the lattice wrapping round), each one flat shade of the colour (±7 %), set in
    /// joints of the road's dirt colour where two stones meet (where the nearest and second-nearest points are almost
    /// as close): flat colours and soft contrast, like the other layers.
    /// </summary>
    static Texture2D Paving(Color colour, int seed)
    {
        const int Side = 128, Stones = 11;
        var rng = new System.Random(seed);
        var points = new Vector2[Stones];
        var shade = new float[Stones];
        for (int i = 0; i < Stones; i++)
        {
            points[i] = new Vector2((float)rng.NextDouble(), (float)rng.NextDouble());
            shade[i] = 0.93f + 0.14f * (float)rng.NextDouble();
        }
        var joint = PavingJoint;
        var texture = new Texture2D(Side, Side, TextureFormat.RGBA32, false);
        var pixels = new Color[Side * Side];
        for (int y = 0; y < Side; y++)
            for (int x = 0; x < Side; x++)
            {
                var p = new Vector2((x + 0.5f) / Side, (y + 0.5f) / Side);
                float best = float.MaxValue, second = float.MaxValue;
                int nearest = 0;
                for (int i = 0; i < Stones; i++)
                {
                    var d = p - points[i];
                    d.x -= Mathf.Round(d.x);                                       // wrap: the texture tiles
                    d.y -= Mathf.Round(d.y);
                    float distance = d.magnitude;
                    if (distance < best) { second = best; best = distance; nearest = i; }
                    else if (distance < second) second = distance;
                }
                float k = shade[nearest];
                var stone = new Color(colour.r * k, colour.g * k, colour.b * k, 1f);
                pixels[y * Side + x] = Color.Lerp(joint, stone, Mathf.Clamp01((second - best - 0.02f) / 0.008f));
            }
        texture.SetPixels(pixels);
        texture.Apply(false);
        return texture;
    }

    /// <summary>One colour times (1 + periodic value noise), the noise bilinear on a Cells × Cells lattice that wraps.</summary>
    static Texture2D Texture(Color colour, int seed)
    {
        var rng = new System.Random(seed);
        var lattice = new float[Cells, Cells];
        for (int j = 0; j < Cells; j++)
            for (int i = 0; i < Cells; i++)
                lattice[j, i] = (float)rng.NextDouble() * 2f - 1f;
        var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
        var pixels = new Color[Size * Size];
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float fx = x * Cells / (float)Size, fy = y * Cells / (float)Size;
                int i0 = (int)fx, j0 = (int)fy, i1 = (i0 + 1) % Cells, j1 = (j0 + 1) % Cells;
                float tx = fx - i0, ty = fy - j0;
                float n = Mathf.Lerp(Mathf.Lerp(lattice[j0, i0], lattice[j0, i1], tx), Mathf.Lerp(lattice[j1, i0], lattice[j1, i1], tx), ty);
                float k = 1f + Amplitude * n;
                pixels[y * Size + x] = new Color(colour.r * k, colour.g * k, colour.b * k, 1f);
            }
        texture.SetPixels(pixels);
        texture.Apply(false);
        return texture;
    }
}
