using UnityEngine;

/// <summary>
/// A scenery bird gliding in a wide circle high above the land (an eagle on a thermal). Scenery only: it is not part of
/// the simulation and nothing reacts to it. It is placed at its starting point in Edit mode too, so the scene looks right
/// before Play.
/// </summary>
[ExecuteAlways, DisallowMultipleComponent]
public class KingdomBirdFlight : MonoBehaviour
{
    [SerializeField, Tooltip("Centre of the circle (x, z).")] Vector2 centre;
    [SerializeField, Min(1f)] float radius = 60f;
    [SerializeField, Tooltip("Height above the world's y = 0.")] float height = 80f;
    [SerializeField, Min(0.1f), Tooltip("Metres per second along the circle.")] float speed = 9f;
    [SerializeField, Tooltip("Where on the circle it starts, in radians.")] float phase;
    [SerializeField, Tooltip("1 = anticlockwise, -1 = clockwise.")] int direction = 1;
    [SerializeField, Tooltip("How far it rises and sinks, in metres.")] float bob = 4f;
    [SerializeField, Tooltip("Turn the model so its beak points along the flight. The eagle model faces -Z: 180.")] float yawOffset = 180f;

    /// <summary>Sets the flight path (scene builder).</summary>
    public void Configure(Vector2 circleCentre, float circleRadius, float flightHeight, float metresPerSecond, float startPhase, int turn, float modelYaw)
    {
        centre = circleCentre;
        radius = Mathf.Max(1f, circleRadius);
        height = flightHeight;
        speed = metresPerSecond;
        phase = startPhase;
        direction = turn >= 0 ? 1 : -1;
        yawOffset = modelYaw;
        Apply(0f);
    }

    void OnEnable() => Apply(Application.isPlaying ? Time.time : 0f);

    void Update()
    {
        if (Application.isPlaying) Apply(Time.time);
    }

    void Apply(float t)
    {
        float angle = phase + direction * speed / radius * t;
        var position = new Vector3(centre.x + Mathf.Cos(angle) * radius,
                                   height + Mathf.Sin(t * 0.45f + phase * 3f) * bob,
                                   centre.y + Mathf.Sin(angle) * radius);
        var tangent = new Vector3(-Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * direction;
        var look = Quaternion.LookRotation(tangent, Vector3.up);
        var lean = Quaternion.AngleAxis(-direction * 12f, tangent);            // banks into the turn
        transform.SetPositionAndRotation(position, lean * look * Quaternion.Euler(0f, yawOffset, 0f));
    }
}
