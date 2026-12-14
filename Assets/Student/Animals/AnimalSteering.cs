using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// How animals move together (crowd simulation lecture).
/// <para><b>Herds on foot: velocity-based groups</b> (parts 3 and 6; Paris et al. 2007, Karamouzas &amp; Overmars 2010 and
/// 2012). Each animal samples velocities around its preferred one and takes the cheapest allowed: close to the preferred
/// velocity, close to the current one, no collision soon (time to collision), and not away from its K nearest herd mates.
/// Velocities into blocked ground or the river are not allowed; heading towards a near soldier costs more.</para>
/// <para><b>Birds: flocking</b> (part 6; Reynolds 1987): separation, alignment and cohesion with the birds near by, plus
/// wandering, a band of heights, and steering back before the edge of the map.</para>
/// </summary>
public static class AnimalSteering
{
    const float Horizon = 3f;          // seconds ahead in which a collision counts
    const float Neighbourhood = 10f;   // meters in which others on foot are avoided
    const int K = 3;                   // herd mates an animal keeps close to

    static readonly float[] Turns = { 0f, 15f, -15f, 35f, -35f, 60f, -60f, 90f, -90f, 135f, -135f, 180f };
    static readonly float[] Speeds = { 1f, 0.66f, 0.33f };

    static readonly List<KingdomAnimal> near = new List<KingdomAnimal>(), mates = new List<KingdomAnimal>();
    static readonly List<(float cost, Vector3 velocity)> options = new List<(float, Vector3)>();

    /// <summary>The velocity an animal on foot takes now.</summary>
    /// <param name="herds">All animals and the ground.</param>
    /// <param name="self">The animal that moves.</param>
    /// <param name="preferred">Where it wants to go, at the speed it wants.</param>
    /// <param name="previous">What it chose last time, or zero.</param>
    /// <param name="ignore">An animal it means to reach (prey or mate), or null.</param>
    public static Vector3 Choose(AnimalHerds herds, KingdomAnimal self, Vector3 preferred, Vector3 previous, KingdomAnimal ignore)
    {
        float speed = preferred.magnitude;
        if (speed < 0.01f) return Vector3.zero;
        var here = self.transform.position;

        near.Clear();
        mates.Clear();
        foreach (var a in herds.Alive)
        {
            if (a == self || a.Dead || a.Flies) continue;
            if (a.herd == self.herd) mates.Add(a);
            if (a != ignore && Flat(a.transform.position - here).sqrMagnitude < Neighbourhood * Neighbourhood) near.Add(a);
        }
        mates.Sort((x, y) => (x.transform.position - here).sqrMagnitude.CompareTo((y.transform.position - here).sqrMagnitude));

        // The middle of the K nearest herd mates, now and one second ahead.
        Vector3 group = Vector3.zero;
        int count = Mathf.Min(K, mates.Count);
        for (int i = 0; i < count; i++) group += mates[i].transform.position + mates[i].Velocity;
        if (count > 0) group /= count;
        float comfort = 3f + 2f * self.Radius;
        float groupWeight = self.Current == KingdomAnimal.State.Run ? 0.3f
                          : self.Current == KingdomAnimal.State.Roam ? 0.8f : 0f;

        // Near a soldier it would rather not head towards them. (Not forbidden: that made it swing from side to side as
        // the soldier moved. The smallest distance is enforced by AnimalHerds.KeepOffSoldiers.)
        bool threatened = herds.SoldierNear(here, herds.catalog.soldierGap + self.Radius + 2f, out var at);
        var towards = threatened ? Flat(at - here).normalized : Vector3.zero;

        float Cost(Vector3 v)
        {
            float cost = (v - preferred).magnitude / speed + 0.7f * (v - self.Velocity).magnitude / speed;   // keeping its course: less dithering
            if (previous != Vector3.zero) cost += 0.6f * (v - previous).magnitude / speed;   // stick to the side it chose
            if (threatened) cost += 0.8f * Mathf.Max(0f, Vector3.Dot(v / speed, towards));
            float ttc = Horizon;
            foreach (var other in near)
                ttc = Mathf.Min(ttc, TimeToCollision(Flat(other.transform.position - here), v - other.Velocity, self.Radius + other.Radius));
            cost += 2f * (Horizon - ttc) / Horizon;
            if (count > 0)
                cost += groupWeight * Mathf.Clamp((Flat(here + v - group).magnitude - comfort) / comfort, 0f, 2f);
            return cost;
        }

        options.Clear();
        foreach (var turn in Turns)
            foreach (var share in Speeds)
            {
                var v = Quaternion.Euler(0f, turn, 0f) * preferred * share;
                options.Add((Cost(v), v));
            }
        options.Add((Cost(Vector3.zero) + 1f, Vector3.zero));   // standing still while wanting to go costs extra
        options.Sort((x, y) => x.cost.CompareTo(y.cost));

        // Cheapest first, so that the ground is checked for as few velocities as possible.
        foreach (var (_, v) in options)
            if (v == Vector3.zero || Allowed(herds, self, v)) return v;
        return Vector3.zero;
    }

    /// <summary>Whether the ground lets an animal on foot head this way.</summary>
    public static bool Allowed(AnimalHerds herds, KingdomAnimal self, Vector3 velocity)
    {
        var here = self.transform.position;
        // The path already goes round obstacles; this keeps a side step from leading into one.
        var ahead = here + velocity.normalized * (0.6f + velocity.magnitude * 0.3f);
        return herds.Inside(ahead) && herds.Navigation.Free(ahead) && !herds.RiverStops(self, ahead);
    }

    /// <summary>Seconds until two discs touch, at constant velocities; very large when they never do.</summary>
    static float TimeToCollision(Vector3 offset, Vector3 relativeVelocity, float radii)
    {
        float closing = Vector3.Dot(offset, relativeVelocity);
        float c = offset.sqrMagnitude - radii * radii;
        if (closing <= 0f) return float.MaxValue;              // moving apart
        if (c <= 0f) return 0f;                                // already touching and closing
        float a = relativeVelocity.sqrMagnitude;
        float disc = closing * closing - a * c;
        return disc < 0f ? float.MaxValue : (closing - Mathf.Sqrt(disc)) / a;
    }

    /// <summary>A bird's new velocity after <paramref name="dt"/> seconds of flocking.</summary>
    public static Vector3 Flock(AnimalHerds herds, KingdomAnimal self, Vector3 velocity, float wanderSeed, float dt)
    {
        var c = herds.catalog;
        var here = self.transform.position;
        Vector3 apart = Vector3.zero, heading = Vector3.zero, middle = Vector3.zero;
        int count = 0;
        foreach (var a in herds.Alive)
        {
            if (a == self || a.Dead || !a.Flies) continue;
            var offset = here - a.transform.position;
            float d = offset.magnitude;
            if (d > c.flockRange) continue;
            if (d < c.flockSeparation && d > 0.01f) apart += offset / d * (1f - d / c.flockSeparation);
            heading += a.Velocity;
            middle += a.transform.position;
            count++;
        }

        var force = apart * 8f;                                             // separation
        if (count > 0)
        {
            force += (heading / count - velocity) * 0.2f;                   // alignment
            force += (middle / count - here) / c.flockRange * 0.8f;         // cohesion, weak: loose flocks
        }
        float angle = Mathf.PerlinNoise(wanderSeed, Time.time * 0.08f) * Mathf.PI * 4f;
        force += new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 1.5f;   // wandering

        // Back before the edge of the map: the closer, the harder.
        var min = herds.terrain.transform.position;
        var max = min + herds.terrain.terrainData.size;
        float margin = Mathf.Max(1f, c.flightMargin);
        force.x += 12f * (Mathf.Clamp01((min.x + margin - here.x) / margin) - Mathf.Clamp01((here.x - max.x + margin) / margin));
        force.z += 12f * (Mathf.Clamp01((min.z + margin - here.z) / margin) - Mathf.Clamp01((here.z - max.z + margin) / margin));

        // Each bird has its own height within the band.
        float height = herds.Height(here) + Mathf.Lerp(c.flightMinHeight, c.flightMaxHeight, Mathf.PerlinNoise(wanderSeed + 37f, 0.5f));
        force.y = (height - here.y) * 0.3f - velocity.y * 0.8f + apart.y * 8f;

        velocity += Vector3.ClampMagnitude(force, 10f) * dt;
        var flat = Flat(velocity);
        float fast = Mathf.Clamp(flat.magnitude, self.traits.walkSpeed, self.traits.runSpeed);
        flat = flat.sqrMagnitude > 0.001f ? flat.normalized * fast : self.transform.forward * fast;
        return new Vector3(flat.x, velocity.y, flat.z);
    }

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
}
