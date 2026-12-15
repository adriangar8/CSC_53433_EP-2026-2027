using EvoSim;
using UnityEngine;

/// <summary>
/// The Lab 1 movement (<see cref="KinematicLocomotion"/>: straight, sliding along what blocks it), going round the capitals'
/// walls by their gates: when an action walks or runs to a point on the other side of a wall, the soldier heads for the
/// near end of the best gate, goes through it, and then on to the point. On that way, a tree or a rock in front of it is
/// gone round (the least turn that is clear) rather than pushed into.
/// </summary>
/// <remarks>
/// <para>The brains are not changed: they choose the same actions (hide, attack, eat...), and only how the soldier gets
/// there changes near a walled capital. The walls themselves are in <see cref="KingdomGround"/>. A wander or a run away
/// from something is not steered (it has no point to reach): it slides along the wall like along any other obstacle.</para>
/// <para>No random numbers are drawn here, so a run stays reproducible.</para>
/// </remarks>
public class KingdomLocomotion : KinematicLocomotion
{
    const float LookAhead = 0.6f;                                // meters checked ahead when going round a tree to a gate

    /// <inheritdoc/>
    public override float Move(Animal a, Intent intent, float staminaBudget, MoveContext c)
    {
        if (!intent.IsStay && !intent.Wandering && c.Ground is KingdomGround ground && ground.Walls && Toward(a.Position, intent)
            && ground.Waypoint(a.Position, intent.Target, out var w))
        {
            var d = w - a.Position;
            d.y = 0f;
            float far = d.magnitude;
            if (far > 1e-4f)
            {
                float step = Mathf.Min(LookAhead, far);
                var way = ground.AroundObstacles(a.Position, d / far, step);
                intent = new Intent(way, intent.Run, Mathf.Min(intent.MaxDistance, far), intent.Target, false);
            }
        }
        return base.Move(a, intent, staminaBudget, c);
    }

    // True when the intent heads for its target (walk to, run to), not away from it (run away) or anywhere (wander).
    static bool Toward(Vector3 p, Intent intent)
    {
        var d = intent.Target - p;
        d.y = 0f;
        return d.sqrMagnitude > 1e-6f && Vector3.Dot(d.normalized, intent.Direction) > 0.98f;
    }
}
