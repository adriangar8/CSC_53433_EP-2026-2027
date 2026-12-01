using System.Collections.Generic;
using EvoSim;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using UnityEngine;

/// <summary>
/// An EvoSim brain whose decisions come from Unity ML-Agents: every soldier of the trained army is an ML-Agents agent, and
/// the whole army is one <see cref="SimpleMultiAgentGroup"/> trained with MA-POCA (trainer_type: poca). See
/// Docs/Kingdoms/MARL.md.
/// </summary>
/// <remarks>
/// <para><b>One step.</b> EvoSim's Ask-brains phase gives this brain the soldiers due to decide this tick. For each one the
/// brain finds (or creates) its <see cref="SoldierAgent"/>, hands it its observation and asks for a decision; then it steps
/// the Academy once by hand (<c>AutomaticSteppingEnabled = false</c>). The Academy sends the observations to the trainer
/// (Python) or to the model, receives one discrete action per soldier, and the brain answers EvoSim with a one-hot row:
/// EvoSim then plays that action as usual.</para>
/// <para><b>Observations</b> (decentralised execution: what this soldier knows): every sense token of its species, one-hot
/// (Energy, Stamina, Enemy, Other soldier, Food, Carcass, Castle, Age…), plus 5 numbers: how deep it stands in its own
/// territory, the direction (x, z) and distance of its nearest castle, and its army's share of the living soldiers.</para>
/// <para><b>Rewards.</b> Group rewards (the army's goal): +<c>killReward</c> per enemy killed by the army,
/// −<c>deathPenalty</c> per soldier of the army killed, and at the end of each episode <c>endReward</c> × (own − enemy) /
/// (own + enemy) living soldiers. Individual shaping: +<c>mealReward</c> per meal. A soldier that dies is removed from the
/// group (its agent object is destroyed, never EndEpisode): MA-POCA still credits it with what the army earns afterwards.</para>
/// <para><b>Episodes.</b> The world never resets: every <c>episodeTicks</c> ticks the group episode ends and a new one starts
/// with the soldiers alive.</para>
/// <para><b>In a scene.</b> On <c>Brains/MARL</c>, and set as the brain of the trained species
/// (Tools ▸ Kingdoms ▸ Build MARL Scene does it).</para>
/// </remarks>
public class MarlBrain : Brain
{
    [Header("Armies")]
    [SerializeField, Tooltip("Species id of the army that learns.")]
    string trainedSpecies = "red";
    [SerializeField, Tooltip("Species id of the enemy army.")]
    string enemySpecies = "blue";

    [Header("ML-Agents")]
    [SerializeField, Tooltip("Behavior name: the key of the trainer configuration (Tools/MARL/kingdoms_poca.yaml).")]
    string behaviorName = "RedArmy";
    [SerializeField, Tooltip("Inactive object with a BehaviorParameters: its Model and Behavior Type are copied to every soldier. Empty = a default one.")]
    GameObject agentTemplate;

    [Header("Rewards")]
    [SerializeField] float killReward = 1f;
    [SerializeField] float deathPenalty = 1f;
    [SerializeField] float mealReward = 0.05f;
    [SerializeField] float endReward = 1f;
    [SerializeField, Min(10)] int episodeTicks = 2000;

    readonly Dictionary<int, SoldierAgent> agents = new Dictionary<int, SoldierAgent>();   // living soldier id → its agent
    SimpleMultiAgentGroup group;
    KingdomBoard board;
    Transform agentRoot;
    int observationSize, actionCount, episodeStart;
    System.Random heuristicRng;

    /// <inheritdoc/>
    public override string Id => "ml-agents";
    /// <summary>Every answer depends on the soldier and on the policy, never only on the observation: no memo, no cache.</summary>
    public override bool Memoizable => false;
    /// <summary>The policy does not read the genes.</summary>
    public override bool ReadsGeneText => false;

    /// <summary>The episode's group rewards so far (for the overlay and the logs).</summary>
    public float EpisodeReward { get; private set; }
    /// <summary>Episodes ended since the run started.</summary>
    public int Episodes { get; private set; }

    /// <summary>Forgets the agents of an earlier run; the Academy is set up on the first decision.</summary>
    /// <inheritdoc/>
    public override void Initialize()
    {
        foreach (var a in agents.Values) if (a != null) Destroy(a.gameObject);
        agents.Clear();
        group?.Dispose();
        group = null;
        board = World.Service<KingdomBoard>();
        episodeStart = 0;
        EpisodeReward = 0f;
        Episodes = 0;
        heuristicRng = new System.Random(World.Seed);
    }

    /// <summary>One Academy step for the soldiers due to decide; one one-hot row per soldier.</summary>
    /// <inheritdoc/>
    public override BrainAnswer Ask(IReadOnlyList<DecisionQuery> batch)
    {
        if (group == null) Setup(batch);
        if (World.Tick - episodeStart >= episodeTicks) EndEpisode();

        var asked = new SoldierAgent[batch.Count];
        for (int i = 0; i < batch.Count; i++)
        {
            var q = batch[i];
            var a = Find(q.Species, q.AnimalId);
            if (a == null || q.Species.Id != trainedSpecies) continue;
            var agent = AgentFor(a);
            agent.Observe(Features(q, a));
            if (mealReward != 0f && a.Meals > agent.Meals) agent.AddReward(mealReward * (a.Meals - agent.Meals));
            agent.Meals = a.Meals;
            agent.RequestDecision();
            asked[i] = agent;
        }
        Academy.Instance.EnvironmentStep();                                      // observations out, actions in (trainer or model)

        var rows = new float[batch.Count][];
        for (int i = 0; i < batch.Count; i++)
        {
            int n = batch[i].Species.Actions.Count;
            if (asked[i] == null) { rows[i] = Uniform(n); continue; }
            rows[i] = new float[n];
            rows[i][Mathf.Clamp(asked[i].LastAction, 0, n - 1)] = 1f;
        }
        return BrainAnswer.Now(rows);
    }

    /// <summary>Group rewards for kills; a dead soldier's agent leaves the group.</summary>
    /// <inheritdoc/>
    public override void OnDied(Animal a, string cause)
    {
        if (group == null) return;
        if (a.Species.Id == trainedSpecies)
        {
            if (cause == "killed") Reward(-deathPenalty);
            if (agents.TryGetValue(a.Id, out var agent))
            {
                agents.Remove(a.Id);
                if (agent != null) Destroy(agent.gameObject);                   // removed, not EndEpisode: MA-POCA's posthumous credit
            }
        }
        else if (a.Species.Id == enemySpecies && cause == "killed" && a.KilledBy >= 0 && agents.ContainsKey(a.KilledBy))
            Reward(killReward);
    }

    // ---- set-up ----------------------------------------------------------------------------------------------

    void Setup(IReadOnlyList<DecisionQuery> batch)
    {
        Academy.Instance.AutomaticSteppingEnabled = false;                      // EvoSim's tick drives the Academy
        group = new SimpleMultiAgentGroup();
        var species = World.FindSpecies(trainedSpecies);
        actionCount = species != null ? species.Actions.Count : 1;
        observationSize = 5;
        if (species != null) foreach (var s in species.Senses) observationSize += s.Tokens.Count;
        agentRoot = new GameObject("MARL agents (runtime)") { hideFlags = HideFlags.DontSave }.transform;
        episodeStart = World.Tick;
    }

    SoldierAgent AgentFor(Animal a)
    {
        if (agents.TryGetValue(a.Id, out var agent) && agent != null) return agent;
        GameObject go;
        if (agentTemplate != null)
        {
            go = Instantiate(agentTemplate, agentRoot);
            go.SetActive(false);
        }
        else
        {
            go = new GameObject();
            go.SetActive(false);
            go.transform.SetParent(agentRoot, false);
            go.AddComponent<BehaviorParameters>();
        }
        go.name = $"{trainedSpecies} {a.Id}";
        var bp = go.GetComponent<BehaviorParameters>();
        bp.BehaviorName = behaviorName;
        bp.BrainParameters.VectorObservationSize = observationSize;
        bp.BrainParameters.NumStackedVectorObservations = 1;
        bp.BrainParameters.ActionSpec = ActionSpec.MakeDiscrete(actionCount);
        agent = go.AddComponent<SoldierAgent>();
        agent.MaxStep = 0;                                                       // groups handle the episode length
        agent.Bind(heuristicRng, actionCount);
        go.SetActive(true);                                                      // the agent initialises here
        group.RegisterAgent(agent);
        agents[a.Id] = agent;
        return agent;
    }

    void EndEpisode()
    {
        var own = World.FindSpecies(trainedSpecies);
        var enemy = World.FindSpecies(enemySpecies);
        int n = Living(own), m = Living(enemy);
        if (n + m > 0) Reward(endReward * (n - m) / (float)(n + m));
        group.EndGroupEpisode();
        Episodes++;
        EpisodeReward = 0f;
        episodeStart = World.Tick;
    }

    void Reward(float r)
    {
        group.AddGroupReward(r);
        EpisodeReward += r;
    }

    // ---- observations ----------------------------------------------------------------------------------------

    float[] Features(DecisionQuery q, Animal a)
    {
        var f = new float[observationSize];
        int k = 0;
        var senses = q.Species.Senses;
        for (int s = 0; s < senses.Count && s < q.Observation.Count; s++)
        {
            int n = senses[s].Tokens.Count;
            int t = q.Observation[s];
            if (t >= 0 && t < n && k + t < f.Length) f[k + t] = 1f;
            k += n;
        }
        if (k + 5 > f.Length) return f;
        if (board != null)
        {
            float own = a.Species.Id == board.LowerKingdom ? 1f : -1f;          // positive deep in its own territory
            f[k] = Mathf.Clamp(own * board.SignedDepth(a.Position) / 100f, -1f, 1f);
            if (board.NearestCastle(a.Position, a.Species.Id, out var castle, out float d))
            {
                var dir = new Vector2(castle.x - a.Position.x, castle.z - a.Position.z);
                if (dir.sqrMagnitude > 1e-6f) dir.Normalize();
                f[k + 1] = dir.x;
                f[k + 2] = dir.y;
                f[k + 3] = Mathf.Clamp01(d / 100f);
            }
        }
        int mine = Living(a.Species), theirs = Living(World.FindSpecies(a.Species.Id == trainedSpecies ? enemySpecies : trainedSpecies));
        f[k + 4] = mine + theirs > 0 ? mine / (float)(mine + theirs) : 0.5f;
        return f;
    }

    static Animal Find(Species s, int id)
    {
        if (s == null) return null;
        foreach (var a in s.Animals) if (a.Id == id && !a.IsGone) return a;
        return null;
    }

    static int Living(Species s)
    {
        if (s == null) return 0;
        int n = 0;
        foreach (var a in s.Animals) if (!a.IsGone) n++;
        return n;
    }

    void OnDestroy()
    {
        group?.Dispose();
        if (agentRoot != null) Destroy(agentRoot.gameObject);
    }
}
