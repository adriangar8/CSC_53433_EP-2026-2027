using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>One kind of animal: its model, where its herds go and the traits its members start with.</summary>
[Serializable]
public class AnimalSpecies
{
    public string name = "Deer";
    [Tooltip("Path of the model under Assets/Student/Art/Animals.")] public string model = "QuaterniusUltimateAnimals/Deer.fbx";
    [Min(0.05f), Tooltip("Height of an adult as a share of a soldier's height (measured by the builder).")] public float relativeHeight = 0.85f;
    [Tooltip("Read Relative Height as the wingspan instead of the height (birds).")] public bool byWingspan = false;
    [Tooltip("Turn of the model so that it faces the way it moves, in degrees (the eagle is modelled backwards).")] public float modelTurn = 0f;
    [Tooltip("Species it hunts (used when its actions include Hunt).")] public string[] prey = new string[0];
    [Range(0, 4)] public int herdsPerKingdom = 1;
    [Range(0, 40), Tooltip("Single animals placed on their own, per kingdom.")] public int loners = 2;
    [Range(0, 4), Tooltip("Herds per kingdom in the mainland, away from the outskirts.")] public int inlandHerds = 0;
    [Range(1, 8)] public int herdMin = 3;
    [Range(1, 8)] public int herdMax = 4;
    [Min(1), Tooltip("No more births while this many are alive.")] public int maxAlive = 14;
    public AnimalTraits traits = new AnimalTraits();
}

/// <summary>The species settings and the placement rules of the animal builder (Tools ▸ Kingdoms ▸ Animals).</summary>
public class AnimalCatalog : ScriptableObject
{
    [Header("Placement rules")]
    [Tooltip("Same seed on the same terrain = same layout.")] public int seed = 7;
    [Min(0f)] public float herdSpread = 5f;
    [Min(0f)] public float herdSpacing = 20f;
    [Min(0f), Tooltip("Smallest distance between a single animal and any herd or other single animal.")] public float loneSpacing = 8f;
    [Min(0f), Tooltip("Smallest distance between a predator herd and a herd of its prey.")] public float predatorSpacing = 40f;
    [Min(0f), Tooltip("Smallest distance between a herd and any castle.")] public float castleDistance = 20f;
    [Min(5f), Tooltip("Animals live in this strip along the edge of the map.")] public float outskirtWidth = 22f;
    [Min(5f), Tooltip("When the strip is full, herds may be placed, and may walk, this far in from the edge.")] public float outskirtMaxWidth = 34f;
    [Min(0f), Tooltip("Animals stop this far short of steep ground (the foot of the mountains).")] public float steepMargin = 4f;
    [Range(5f, 45f)] public float maxSlope = 20f;
    [Range(1f, 45f), Tooltip("Steepest ground an animal fleeing a predator may run onto, in degrees.")] public float maxFleeSlope = 8f;
    [Min(0f), Tooltip("Distance kept from the edge of the terrain.")] public float edge = 6f;

    [Header("Soldiers")]
    [Min(0f), Tooltip("Animals on foot start running from a soldier closer than this.")] public float soldierAlert = 6f;
    [Min(0f), Tooltip("They keep running until no soldier is closer than this (more than Soldier Alert, or they dither).")] public float soldierCalm = 9f;
    [Min(0f), Tooltip("No animal is ever closer to a soldier than this (plus its own size).")] public float soldierGap = 3f;

    [Header("Bites")]
    [Min(1f), Tooltip("Health a predator takes with each bite (one a second).")] public float biteDamage = 30f;
    [Range(0.1f, 1f), Tooltip("Share of its speed a bitten animal keeps.")] public float bittenSpeed = 0.5f;
    [Min(0f), Tooltip("How long a bite slows it, in seconds.")] public float bittenTime = 3f;

    [Header("Flocking (birds)")]
    [Min(0f), Tooltip("Birds closer than this push apart.")] public float flockSeparation = 8f;
    [Min(1f), Tooltip("Birds within this distance align and keep loosely together.")] public float flockRange = 25f;
    [Min(0f)] public float flightMinHeight = 18f;
    [Min(0f)] public float flightMaxHeight = 40f;
    [Min(0f), Tooltip("Birds start turning back this far from the edge of the map.")] public float flightMargin = 30f;

    [Header("Species")]
    public List<AnimalSpecies> species = new List<AnimalSpecies>();

    public AnimalSpecies Find(string name) => species.FirstOrDefault(s => s.name == name);

    /// <summary>The species a new catalog starts with.</summary>
    public static List<AnimalSpecies> Defaults()
    {
        const string ultimate = "QuaterniusUltimateAnimals/";
        var grazer = AnimalActions.Roam | AnimalActions.Eat | AnimalActions.Run | AnimalActions.Breed;
        var hunter = AnimalActions.Roam | AnimalActions.Hunt | AnimalActions.Run | AnimalActions.Breed;

        AnimalSpecies Make(string name, float relativeHeight, float walk, float run, AnimalAbility ability,
            AnimalActions actions, params string[] prey) => new AnimalSpecies
        {
            name = name, model = ultimate + name + ".fbx", relativeHeight = relativeHeight, prey = prey,
            traits = new AnimalTraits { walkSpeed = walk, runSpeed = run, abilities = ability, actions = actions },
        };

        var list = new List<AnimalSpecies>
        {
            Make("Cow", 0.85f, 0.9f, 3f, AnimalAbility.None, grazer),
            Make("Horse", 1.15f, 1.6f, 6f, AnimalAbility.Dash, grazer),
            Make("Donkey", 0.85f, 1.1f, 3.5f, AnimalAbility.None, grazer),
            Make("Deer", 0.85f, 1.4f, 5f, AnimalAbility.Dash, grazer),
            Make("Stag", 1.15f, 1.3f, 5f, AnimalAbility.Dash, grazer),
            Make("Wolf", 0.55f, 1.8f, 6.5f, AnimalAbility.Dash, hunter, "Deer", "Stag", "Cow", "Donkey"),
            // Nothing small enough to hunt is in the catalog, so the fox forages.
            Make("Fox", 0.35f, 1.3f, 4.5f, AnimalAbility.Dash, grazer),
        };
        list.Find(s => s.name == "Deer").inlandHerds = 1;   // a few deer in the mainland
        list.Add(new AnimalSpecies
        {
            name = "Eagle", model = "QuaterniusAnimalPack2/Eagle.fbx", relativeHeight = 1.2f, byWingspan = true, modelTurn = 180f, herdsPerKingdom = 0, loners = 15, maxAlive = 30,
            traits = new AnimalTraits { lifespan = 3600f, walkSpeed = 4f, runSpeed = 7f, sight = 30f, abilities = AnimalAbility.Fly, actions = grazer },
        });
        return list;
    }
}
