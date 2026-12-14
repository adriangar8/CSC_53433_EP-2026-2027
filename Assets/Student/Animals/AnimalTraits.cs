using System;
using UnityEngine;

/// <summary>What an animal can do with its body, beyond walking.</summary>
[Flags]
public enum AnimalAbility
{
    None = 0,
    Dash = 1,   // a short burst of extra speed while running or hunting
    Fly = 2,    // moves through the air, over every obstacle
}

/// <summary>What an animal chooses to do.</summary>
[Flags]
public enum AnimalActions
{
    None = 0,
    Roam = 1,
    Eat = 2,
    Run = 4,    // run away from a predator
    Hunt = 8,
    Breed = 16,
}

/// <summary>
/// The traits of one animal. Every placed animal has its own copy (edit it in the Inspector); species defaults are in
/// <see cref="AnimalCatalog"/>. Babies get a mix of their parents' traits, changed by mutation.
/// </summary>
[Serializable]
public class AnimalTraits
{
    [Header("Life")]
    [Min(1f), Tooltip("Age of death by old age, in seconds of Play mode.")] public float lifespan = 600f;
    [Min(1f)] public float maxHealth = 100f;
    [Min(0f), Tooltip("Age from which it is adult and may breed.")] public float maturity = 60f;
    [Min(0f), Tooltip("Hunger gained per second (0 = fed, 1 = starving).")] public float hungerRate = 0.008f;

    [Header("Body")]
    [Min(0.1f)] public float walkSpeed = 1.2f;
    [Min(0.1f)] public float runSpeed = 4f;
    [Min(1f), Tooltip("How far it notices food, predators and mates, in meters.")] public float sight = 18f;
    [Min(0.2f), Tooltip("Scale of the adult, 1 = the species' normal size.")] public float size = 1f;

    [Header("Abilities and actions")]
    public AnimalAbility abilities = AnimalAbility.None;
    public AnimalActions actions = AnimalActions.Roam | AnimalActions.Eat | AnimalActions.Run | AnimalActions.Breed;

    [Header("Mutation")]
    [Range(0f, 1f), Tooltip("Chance that each trait of a baby changes.")] public float mutationRate = 0.2f;
    [Range(0f, 0.5f), Tooltip("Typical size of a change, as a share of the value.")] public float mutationStrength = 0.1f;

    public bool Can(AnimalAbility a) => (abilities & a) != 0;
    public bool Does(AnimalActions a) => (actions & a) != 0;

    public AnimalTraits Clone() => (AnimalTraits)MemberwiseClone();

    /// <summary>A baby's traits: the parents' average, then mutation. Flying is never gained or lost.</summary>
    public static AnimalTraits Inherit(AnimalTraits a, AnimalTraits b, System.Random rng)
    {
        var c = a.Clone();
        float Mix(float x, float y)
        {
            float v = (x + y) * 0.5f;
            if (rng.NextDouble() < c.mutationRate) v *= Mathf.Max(0.5f, 1f + Gaussian(rng) * c.mutationStrength);
            return v;
        }
        c.lifespan = Mix(a.lifespan, b.lifespan);
        c.maxHealth = Mix(a.maxHealth, b.maxHealth);
        c.maturity = Mix(a.maturity, b.maturity);
        c.hungerRate = Mix(a.hungerRate, b.hungerRate);
        c.walkSpeed = Mix(a.walkSpeed, b.walkSpeed);
        c.runSpeed = Mix(a.runSpeed, b.runSpeed);
        c.sight = Mix(a.sight, b.sight);
        c.size = Mathf.Clamp(Mix(a.size, b.size), 0.6f, 1.6f);
        c.abilities = rng.NextDouble() < 0.5 ? a.abilities : b.abilities;
        if (!c.Can(AnimalAbility.Fly) && rng.NextDouble() < c.mutationRate * 0.25f) c.abilities ^= AnimalAbility.Dash;
        return c;
    }

    static float Gaussian(System.Random rng) =>
        (float)(Math.Sqrt(-2.0 * Math.Log(1.0 - rng.NextDouble())) * Math.Cos(2.0 * Math.PI * rng.NextDouble()));
}
