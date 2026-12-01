using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Sensors;

/// <summary>
/// The ML-Agents side of one soldier of the trained army: it carries the observation the <see cref="MarlBrain"/> gives it
/// to the policy, and keeps the action the policy chose. One object per living soldier, made and destroyed by the brain.
/// </summary>
public class SoldierAgent : Agent
{
    float[] observation = System.Array.Empty<float>();
    System.Random heuristicRng;
    int actions = 1;

    /// <summary>The action index chosen at the last decision (an index into the species' actions).</summary>
    public int LastAction { get; private set; }
    /// <summary>The soldier's meals at its last decision (for the meal reward).</summary>
    public int Meals { get; set; }

    /// <summary>Set by the brain before the agent is enabled.</summary>
    public void Bind(System.Random rng, int actionCount)
    {
        heuristicRng = rng;
        actions = actionCount;
    }

    /// <summary>The observation for the next decision.</summary>
    public void Observe(float[] features) => observation = features;

    /// <inheritdoc/>
    public override void CollectObservations(VectorSensor sensor)
    {
        foreach (float v in observation) sensor.AddObservation(v);
    }

    /// <inheritdoc/>
    public override void OnActionReceived(ActionBuffers actionBuffers)
    {
        LastAction = actionBuffers.DiscreteActions[0];
    }

    /// <summary>No trainer and no model: a uniformly random action (so that the scene still plays).</summary>
    /// <inheritdoc/>
    public override void Heuristic(in ActionBuffers actionsOut)
    {
        var d = actionsOut.DiscreteActions;
        d[0] = heuristicRng != null ? heuristicRng.Next(actions) : 0;
    }
}
