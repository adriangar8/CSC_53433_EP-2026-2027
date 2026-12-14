using UnityEditor;

/// <summary>The animal's Inspector: its traits as usual, and in Play mode what it is doing right now.</summary>
[CustomEditor(typeof(KingdomAnimal))]
[CanEditMultipleObjects]
public class KingdomAnimalEditor : Editor
{
    public override bool RequiresConstantRepaint() => EditorApplication.isPlaying;

    public override void OnInspectorGUI()
    {
        var a = (KingdomAnimal)target;
        EditorGUILayout.LabelField("Live state", EditorStyles.boldLabel);
        if (!EditorApplication.isPlaying)
            EditorGUILayout.HelpBox("Press Play to see what this animal is doing, its age, health and hunger.", MessageType.Info);
        else
        {
            EditorGUILayout.LabelField("Doing", a.Current.ToString());
            EditorGUILayout.LabelField("Age", $"{a.Age:F0} s of {a.traits.lifespan:F0} ({(a.Adult ? "adult" : "young")})");
            EditorGUILayout.LabelField("Health", $"{a.Health:F0} of {a.traits.maxHealth:F0}");
            EditorGUILayout.LabelField("Hunger", $"{a.Hunger * 100f:F0} %");
            EditorGUILayout.LabelField("Breath", $"{a.Stamina * 100f:F0} %");
        }
        EditorGUILayout.Space();
        DrawDefaultInspector();
    }
}
