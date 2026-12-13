using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools ▸ Kingdoms ▸ Add Road Brush to Scene: puts our road brush (<see cref="KingdomRoadBrush"/>) on the open scene's
/// terrain, with what the lab brushes need to work there (the lab's CustomTerrain, the "Cursor Highlight" projector, a
/// camera tagged SecondCamera that turns the mouse into a ray, and a text line for messages), adds the Paving layer to
/// the terrain and gives the brush Paving (the road) and Dirt (its banks). Running it again only adds what is missing,
/// and puts the brush's settings back to their defaults.
/// </summary>
/// <remarks>Use: Play, select Terrain, press Use on Kingdom Road Brush, drag with the left mouse button. Z undoes the last
/// stroke. The shaper's Shape and Paint buttons overwrite roads: draw them last.</remarks>
public static class KingdomRoadBrushSetup
{
    const string HighlightMaterialGuid = "f5ea8e3ac2fc54ceaa5c34f207ad28e0";   // Assets/03 - Standard Assets/Materials/ProjectorSelectionMat
    const string GrassTexture = "Assets/04 - Terrain Assets/Environment/Ground/Billboards/GrassFrond01AlbedoAlpha.psd";

    [MenuItem("Tools/Kingdoms/Add Road Brush to Scene")]
    static void Add()
    {
        if (Application.isPlaying) { Debug.LogWarning("KingdomRoadBrushSetup: stop Play mode first."); return; }
        var terrain = Object.FindFirstObjectByType<Terrain>();
        if (terrain == null) { Debug.LogError("KingdomRoadBrushSetup: no Terrain in the open scene."); return; }
        var main = Camera.main != null ? Camera.main : Object.FindFirstObjectByType<Camera>();
        if (main == null) { Debug.LogError("KingdomRoadBrushSetup: no camera in the open scene."); return; }
        Undo.SetCurrentGroupName("Add road brush");
        int group = Undo.GetCurrentGroup();
        string added = "";

        // The objects CustomTerrain looks for when Play starts.
        var rig = GameObject.Find("Brush rig");
        if (rig == null)
        {
            rig = new GameObject("Brush rig");
            Undo.RegisterCreatedObjectUndo(rig, "Add road brush");
            added += "rig, ";
        }
        var text = Object.FindFirstObjectByType<UnityEngine.UI.Text>();
        if (text == null || text.name != "Brush text")
        {
            var canvas = new GameObject("Brush canvas", typeof(Canvas), typeof(UnityEngine.UI.CanvasScaler));
            canvas.transform.SetParent(rig.transform, false);
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var go = new GameObject("Brush text", typeof(UnityEngine.UI.Text));
            go.transform.SetParent(canvas.transform, false);
            text = go.GetComponent<UnityEngine.UI.Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 16;
            text.color = Color.white;
            text.raycastTarget = false;
            text.alignment = TextAnchor.LowerCenter;
            text.text = "Select Terrain, press Use on Kingdom Road Brush, then drag with the left mouse button.";
            var rt = text.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 10f);
            rt.sizeDelta = new Vector2(760f, 90f);
            added += "message text, ";
        }
        if (GameObject.Find("Cursor Highlight") == null)
        {
            var highlight = new GameObject("Cursor Highlight");                  // CustomTerrain finds it by this name
            highlight.transform.SetParent(rig.transform, false);
            highlight.transform.SetPositionAndRotation(new Vector3(-10f, -10f, -10f), Quaternion.Euler(90f, 0f, 0f));
            var projector = highlight.AddComponent<Projector>();
            projector.orthographic = true;
            projector.orthographicSize = 0f;
            projector.nearClipPlane = 0.1f;
            projector.farClipPlane = 300f;
            projector.material = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(HighlightMaterialGuid));
            added += "cursor highlight, ";
        }
        if (GameObject.FindGameObjectWithTag("SecondCamera") == null)
        {
            var ray = new GameObject("Brush ray camera") { tag = "SecondCamera" };
            ray.transform.SetParent(main.transform, false);
            var rayCamera = ray.AddComponent<Camera>();
            rayCamera.CopyFrom(main);
            rayCamera.enabled = false;                                          // only turns the mouse into a ray
            added += "ray camera, ";
        }

        // CustomTerrain reads grass layer 0 when Play starts: a terrain without grass gets one (left empty).
        var data = terrain.terrainData;
        if (data.detailPrototypes.Length == 0)
        {
            Undo.RecordObject(data, "Add road brush");
            data.SetDetailResolution(256, 16);
            data.detailPrototypes = new[]
            {
                new DetailPrototype
                {
                    prototypeTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(GrassTexture),
                    renderMode = DetailRenderMode.GrassBillboard,
                    usePrototypeMesh = false,
                    healthyColor = new Color(0.44f, 0.64f, 0.27f),
                    dryColor = new Color(0.31f, 0.53f, 0.22f),
                }
            };
            EditorUtility.SetDirty(data);
            added += "an empty grass layer, ";
        }

        var custom = terrain.GetComponent<CustomTerrain>();
        if (custom == null)
        {
            custom = Undo.AddComponent<CustomTerrain>(terrain.gameObject);
            custom.brush_radius = 3;
            added += "Custom Terrain, ";
        }
        custom.debug = text;

        // The road's two layers: Paving (added to the terrain if missing; the shaper keeps it there) and Dirt.
        var paving = AssetDatabase.LoadAssetAtPath<TerrainLayer>("Assets/Student/Terrain/Layers/Paving.terrainlayer");
        var dirt = AssetDatabase.LoadAssetAtPath<TerrainLayer>("Assets/Student/Terrain/Layers/Dirt.terrainlayer");
        if (paving == null || dirt == null)
        {
            Debug.LogError("KingdomRoadBrushSetup: run Tools ▸ Kingdoms ▸ Create Low-Poly Terrain Layers first (Paving, Dirt).");
            return;
        }
        foreach (var layer in new[] { paving, dirt })
            if (System.Array.IndexOf(data.terrainLayers, layer) < 0)
            {
                Undo.RegisterCompleteObjectUndo(data, "Add road brush");
                var layers = new System.Collections.Generic.List<TerrainLayer>(data.terrainLayers) { layer };
                data.terrainLayers = layers.ToArray();
                EditorUtility.SetDirty(data);
                added += $"the {layer.name} layer, ";
            }
        var shaper = terrain.GetComponent<KingdomTerrainShaper>();
        if (shaper != null && (shaper.roadCentre != paving || shaper.roadBorder != null))
        {
            Undo.RecordObject(shaper, "Add road brush");
            shaper.roadCentre = paving;                                         // so Paint keeps the layer on the terrain
            shaper.roadBorder = null;                                           // (Dirt is there anyway)
            EditorUtility.SetDirty(shaper);
        }

        var road = terrain.GetComponent<KingdomRoadBrush>();
        if (road == null)
        {
            road = Undo.AddComponent<KingdomRoadBrush>(terrain.gameObject);
            added += "Kingdom Road Brush, ";
        }
        else
        {
            Undo.RecordObject(road, "Add road brush");
            var defaults = new GameObject().AddComponent<KingdomRoadBrush>();   // its settings back to the defaults
            EditorUtility.CopySerialized(defaults, road);
            Object.DestroyImmediate(defaults.gameObject);
        }
        road.centre = paving;
        road.border = dirt;
        EditorUtility.SetDirty(road);

        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(terrain.gameObject.scene);
        Selection.activeGameObject = terrain.gameObject;
        Debug.Log($"KingdomRoadBrushSetup: {(added.Length > 0 ? "added " + added.TrimEnd(',', ' ') : "everything was already there")}. " +
                  "Save the scene.");
    }
}
