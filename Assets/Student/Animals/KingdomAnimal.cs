using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

/// <summary>
/// One animal: its traits, its life and its behaviour in Play mode.
/// <para>It decides, in this order: get away from soldiers and predators; hunt or graze when hungry; breed when fed and
/// adult; a young one stays with an adult; a stray goes back to its herd; otherwise move with the herd and graze where
/// it stops. A hungry predator leaves its pack to hunt by itself and comes back after it has eaten.</para>
/// <para>It moves in three levels (crowd simulation lecture): a path round obstacles (<see cref="AnimalNavigation"/>),
/// following its way points, and avoiding others on the spot (<see cref="AnimalSteering"/>). Like a real quadruped it
/// walks where its head points: it turns, speeds up and slows down gradually, never sideways, tires when it runs and is
/// slower uphill.</para>
/// </summary>
[SelectionBase]   // clicking the model in the Scene view selects the animal, not its mesh
public class KingdomAnimal : MonoBehaviour
{
    public enum State { Idle, Roam, Eat, Run, Hunt, Breed, Dead }

    [Header("Identity")]
    public string species;
    [Tooltip("Key of the herd it was placed in.")] public string herd;
    public Vector3 home;
    [Tooltip("Lives in the mainland; the others are held to the outskirts of the map.")] public bool inland;
    public int generation;

    [Header("Traits")]
    [Tooltip("Tick after editing the traits by hand, so that Apply Species Settings leaves this animal alone.")]
    public bool customTraits;
    public AnimalTraits traits = new AnimalTraits();
    [Min(0f), Tooltip("Age when Play starts, in seconds.")] public float startAge = 100f;

    [Header("Animation (set by the builder)")]
    public AnimationClip idleClip;
    public AnimationClip walkClip, runClip, eatClip, deathClip;

    const float HungryAt = 0.55f, FedBelow = 0.4f, BreedPause = 90f;
    const float SprintSeconds = 12f, RecoverSeconds = 20f, StalkBeyond = 12f, DigestSeconds = 150f, StrayBeyond = 14f;

    public State Current { get; private set; }
    public float Age { get; private set; }
    public float Health { get; private set; }
    public float Hunger { get; private set; }
    public float Stamina { get; private set; }
    public bool Dead => Current == State.Dead;
    public bool Adult => Age >= traits.maturity;
    public bool Flies => traits.Can(AnimalAbility.Fly);
    public Vector3 Velocity { get; private set; }
    /// <summary>The disc others keep out of, in meters.</summary>
    public float Radius { get; private set; } = 0.8f;

    AnimalHerds herds;
    KingdomAnimal other;              // the prey, predator or mate of the current state
    readonly List<Vector3> way = new List<Vector3>();
    Vector3 destination, wayTo, wanted, danger, herdGoal, herdSlot, checkedAt;
    float stateTime, think, steer, replan, breedWait, huntWait, dashLeft, dashWait, biteWait, slowed, stuckTime, hold, commit;
    float yaw, speed, strideWait, wanderSeed, bank;
    bool strides, gallops, shy, winded;

    PlayableGraph graph;
    AnimationPlayableOutput output;
    AnimationClipPlayable playing;
    AnimationClip current;

    void OnEnable()
    {
        herds = GetComponentInParent<AnimalHerds>();
        if (herds == null || herds.terrain == null || herds.catalog == null) { enabled = false; return; }
        herds.Register(this);
        var animator = GetComponentInChildren<Animator>();
        if (animator != null)
        {
            animator.applyRootMotion = false;
            graph = PlayableGraph.Create(name);
            graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            output = AnimationPlayableOutput.Create(graph, "animal", animator);
            graph.Play();
        }
        Restart();
    }

    void OnDisable()
    {
        if (herds != null) herds.Unregister(this);
        if (graph.IsValid()) graph.Destroy();
        current = null;
    }

    /// <summary>Starts this animal's life from <see cref="startAge"/>.</summary>
    public void Restart()
    {
        if (herds == null) return;
        var rng = herds.Random;
        Age = startAge;
        Health = traits.maxHealth;
        Stamina = 1f;
        Hunger = (float)rng.NextDouble() * 0.4f;
        breedWait = BreedPause * (float)(0.5 + rng.NextDouble());
        other = null;
        way.Clear();
        var info = herds.catalog.Find(species);
        Radius = info != null ? Mathf.Max(0.3f, info.relativeHeight * traits.size) : 0.8f;
        wanderSeed = (float)rng.NextDouble() * 500f;
        think = (float)rng.NextDouble() * 0.25f;   // not all deciding in the same frame
        yaw = transform.eulerAngles.y;
        checkedAt = transform.position;
        Velocity = Flies ? transform.forward * traits.walkSpeed : Vector3.zero;
        if (Flies) Enter(State.Roam, 0f);
        else Enter(State.Idle, 1f + (float)rng.NextDouble() * 3f);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        LoopClip();
        stateTime -= dt;
        if (Dead)
        {
            if (stateTime <= 0f) Destroy(gameObject);
            return;
        }

        Age += dt;
        if (!Flies) Hunger = Mathf.Clamp01(Hunger + traits.hungerRate * dt);   // birds feed on the wing
        Health += (Hunger >= 1f ? -0.5f : 1f) * dt;                             // starving takes minutes
        Health = Mathf.Min(Health, traits.maxHealth);
        breedWait -= dt;
        huntWait -= dt;
        dashLeft -= dt;
        dashWait -= dt;
        biteWait -= dt;
        slowed -= dt;
        hold -= dt;
        commit -= dt;
        transform.localScale = Vector3.one * traits.size * Mathf.Lerp(0.6f, 1f, traits.maturity <= 0f ? 1f : Age / traits.maturity);
        if (Age >= traits.lifespan || Health <= 0f) { Die(); return; }

        if (Flies) { Fly(dt); return; }
        if (herds.Navigation == null) return;          // the obstacle map is made just after Play starts
        think -= dt;
        if (think <= 0f) { think = 0.25f; Decide(); }
        Move(dt);
    }

    // ---- deciding ------------------------------------------------------------------------------------------------

    void Decide()
    {
        // Soldiers: start at Soldier Alert, go on until Soldier Calm, so as not to dither on one line.
        float wary = (shy ? herds.catalog.soldierCalm : herds.catalog.soldierAlert) + Radius;
        if (herds.SoldierNear(transform.position, wary, out var soldier))
        {
            shy = true;
            other = null;
            Flee(soldier);
            return;
        }
        if (shy) { shy = false; stateTime = 0f; }

        if (traits.Does(AnimalActions.Run))
        {
            // A predator after any herd mate alarms the whole herd.
            var predator = herds.Nearest(this, traits.sight * 0.6f, a => a.Current == State.Hunt && a.other != null && a.other.herd == herd);
            if (predator != null) { other = predator; Flee(predator.transform.position); return; }
        }
        if (Current == State.Run && stateTime > 0f)
        {
            if (way.Count == 0) Flee(danger);
            return;
        }

        if (Current == State.Hunt && other != null && !other.Dead) { Chase(); return; }
        if (Hunger > HungryAt && huntWait <= 0f && traits.Does(AnimalActions.Hunt))
        {
            var info = herds.catalog.Find(species);
            var prey = herds.Nearest(this, float.MaxValue, a => info != null && System.Array.IndexOf(info.prey, a.species) >= 0
                && !herds.RiverStops(this, a.transform.position) && !herds.Beyond(this, a.transform.position));
            // It leaves the pack and goes after the prey alone: at a walk while far off, as if following its tracks.
            if (prey != null) { other = prey; Chase(); return; }
        }
        if (Current == State.Eat && stateTime > 0f) return;            // finishes its mouthful
        if (Hunger > HungryAt && traits.Does(AnimalActions.Eat)) { Enter(State.Eat, Range(6f, 10f)); return; }

        if (Current == State.Breed && other != null && !other.Dead && stateTime > 0f) { Head(State.Breed, other.transform.position, stateTime); return; }
        if (ReadyToBreed())
        {
            var mate = herds.Nearest(this, traits.sight, a => a.species == species && a.ReadyToBreed() && !herds.RiverStops(this, a.transform.position));
            var info = herds.catalog.Find(species);
            if (mate != null && info != null && herds.Count(species) < info.maxAlive) { other = mate; Head(State.Breed, mate.transform.position, 15f); return; }
        }

        if (!Adult)
        {
            var parent = herds.Nearest(this, float.MaxValue, a => a.herd == herd && a.Adult);
            if (parent != null && !Near(parent, 2f + Radius + parent.Radius)) { Head(State.Roam, parent.transform.position, 2f); return; }
        }

        // Back to the herd after a hunt or a flight.
        if (herds.Middle(herd, this, out var pack) && Flat(pack - transform.position).magnitude > StrayBeyond && !herds.Beyond(this, pack))
        {
            Head(State.Roam, pack, 2f);
            return;
        }

        if (Current == State.Idle && stateTime > 0f) return;
        if (traits.Does(AnimalActions.Roam) && herds.HerdGoal(this, out var goal))
        {
            // Its own place round the herd's goal, so that they do not all push for one spot.
            if ((goal - herdGoal).sqrMagnitude > 1f)
            {
                herdGoal = goal;
                herdSlot = new Vector3(Range(-3.5f, 3.5f), 0f, Range(-3.5f, 3.5f));
            }
            var slot = herdGoal + herdSlot;
            if (!herds.Navigation.Free(slot)) slot = herdGoal;
            if (Flat(slot - transform.position).magnitude > 1.5f + Radius) { Head(State.Roam, slot, 2f); return; }
        }
        Rest();
    }

    /// <summary>Standing where it is: mostly grazing, sometimes looking about.</summary>
    void Rest()
    {
        if (!traits.Does(AnimalActions.Hunt) && herds.Random.NextDouble() < 0.65) Enter(State.Eat, Range(4f, 9f));
        else Enter(State.Idle, Range(2f, 5f));
    }

    void Head(State state, Vector3 to, float time)
    {
        destination = to;
        if (Current != state) Enter(state, time);
        else stateTime = time;
    }

    void Chase()
    {
        // Out of breath: it gives up, as most real hunts end.
        if (winded) { GiveUp(15f, 6f); return; }
        // Prey that has got out of its reach is let go.
        if (herds.RiverStops(this, other.transform.position) || herds.Beyond(this, other.transform.position)) { GiveUp(10f, 1f); return; }
        Head(State.Hunt, other.transform.position, 8f);
    }

    void GiveUp(float notBefore, float rest)
    {
        huntWait = notBefore;
        other = null;
        Enter(State.Idle, rest);
    }

    /// <summary>Runs to a spot away from the threat that can be reached; keeps that spot unless it stops being safe.</summary>
    void Flee(Vector3 threat)
    {
        danger = threat;
        bool arrived = way.Count == 0;
        bool unsafeThere = Flat(destination - threat).magnitude < Flat(transform.position - threat).magnitude + 2f;
        // It sticks to its choice for a moment, rather than swing round each time another soldier is the nearest.
        if (Current == State.Run && !arrived && (!unsafeThere || commit > 0f)) { stateTime = 2f; return; }
        commit = 1.5f;

        var away = Flat(transform.position - threat).normalized;
        float best = float.MinValue;
        var pick = transform.position;
        for (int angle = -105; angle <= 105; angle += 15)
            for (int far = 8; far <= 16; far += 4)
            {
                var turn = Quaternion.Euler(0f, angle, 0f) * away;
                var p = transform.position + turn * far;
                if (!herds.Inside(p) || !herds.Navigation.Free(p) || herds.RiverStops(this, p) || herds.Beyond(this, p)) continue;
                // Far from the threat and from every soldier, without a needless U-turn.
                float clear = herds.SoldierNear(p, 15f, out var near) ? Flat(p - near).magnitude : 15f;
                float score = clear + 0.5f * Flat(p - threat).magnitude + Vector3.Dot(turn, transform.forward) * 5f;
                if (score > best) { best = score; pick = p; }
            }
        destination = pick;
        wayTo = Vector3.positiveInfinity;   // new path now
        replan = 0f;
        if (Current != State.Run) Enter(State.Run, 2f);
        else stateTime = 2f;
    }

    public bool ReadyToBreed() =>
        !Dead && traits.Does(AnimalActions.Breed) && Adult && breedWait <= 0f && Hunger < FedBelow && Current != State.Run;

    // ---- moving --------------------------------------------------------------------------------------------------

    bool OnTheMove => Current == State.Roam || Current == State.Run || Current == State.Hunt || Current == State.Breed;

    void Move(float dt)
    {
        var navigation = herds.Navigation;
        if (Current == State.Hunt)
        {
            if (other == null || other.Dead) { Enter(State.Idle, 1f); }
            else if (biteWait <= 0f && Near(other, 1.5f + Radius))
            {
                biteWait = 1f;
                other.Bitten(this);
                if (other.Dead)
                {
                    // The pack shares the kill, so it does not have to hunt again for each member.
                    foreach (var mate in herds.Alive)
                        if (mate != this && !mate.Dead && mate.herd == herd && Near(mate, 25f)) { mate.Hunger = 0f; mate.huntWait = DigestSeconds; }
                    Hunger = 0f;
                    huntWait = DigestSeconds;
                    other = null;
                    Enter(State.Eat, 6f);
                }
            }
        }
        if (Current == State.Eat && !traits.Does(AnimalActions.Hunt)) Hunger = Mathf.Max(0f, Hunger - 0.12f * dt);
        if (Current == State.Breed && other != null && !other.Dead && other.breedWait <= 0f && Near(other, 1f + Radius + other.Radius))
        {
            breedWait = other.breedWait = BreedPause;
            Hunger = Mathf.Min(1f, Hunger + 0.2f);
            herds.Birth(this, other);
            Enter(State.Idle, 3f);
        }

        var here = transform.position;
        bool inside = !navigation.Free(here);
        var preferred = Vector3.zero;
        float pace = Pace();
        if (inside) preferred = Flat(navigation.NearestFree(here) - here).normalized * traits.walkSpeed;   // walk out first
        else if (OnTheMove)
        {
            replan -= dt;
            if (replan <= 0f && (Current == State.Hunt || Flat(destination - wayTo).sqrMagnitude > 4f || way.Count == 0))
            {
                replan = Current == State.Hunt && other != null && Near(other, StalkBeyond) ? 0.5f : 1.5f;
                wayTo = destination;
                // No way at all to a place it wanted to stroll to: forget it and rest.
                if (!navigation.FindPath(this, destination, Current == State.Run, way) && way.Count == 0 && Current == State.Roam)
                    Enter(State.Idle, 3f);
                steer = 0f;   // choose for the new way at once
            }
            // Next way point once close enough and the one after it is in the clear.
            while (way.Count > 0)
            {
                float left = Flat(way[0] - here).magnitude;
                if (left < (way.Count > 1 ? 0.5f : 0.8f) || (way.Count > 1 && left < 1.5f && navigation.Clear(here, way[1]))) way.RemoveAt(0);
                else break;
            }
            // Pushed off the line so that a corner is in the way: go by the middle of the cell it stands in.
            if (way.Count > 0 && !navigation.Clear(here, way[0]) && Flat(navigation.CentreOf(here) - here).magnitude > 0.6f)
                way.Insert(0, navigation.CentreOf(here));
            if (way.Count > 0) preferred = Flat(way[0] - here).normalized * pace;
        }
        if (hold > 0f) preferred = Vector3.zero;

        steer -= dt;
        if (preferred == Vector3.zero) wanted = Vector3.zero;
        else if (inside) wanted = preferred;
        else if (steer <= 0f)
        {
            steer = 0.3f;
            wanted = AnimalSteering.Choose(herds, this, preferred, wanted, Current == State.Hunt || Current == State.Breed ? other : null);
        }
        Walk(dt, inside);
        WatchForStuck(dt, preferred);
    }

    /// <summary>The speed it means to move at.</summary>
    float Pace()
    {
        bool run = Current == State.Run || (Current == State.Hunt && other != null && Near(other, StalkBeyond));
        if (!run) return traits.walkSpeed;
        if (traits.Can(AnimalAbility.Dash) && dashWait <= 0f) { dashLeft = 2f; dashWait = 10f; }
        float pace = traits.runSpeed * (dashLeft > 0f && traits.Can(AnimalAbility.Dash) ? 1.6f : 1f);
        if (winded) pace *= 0.6f;
        if (slowed > 0f) pace *= herds.catalog.bittenSpeed;
        return pace;
    }

    /// <summary>Turns towards the wanted velocity and moves where it faces, speeding up and slowing down gradually.</summary>
    void Walk(float dt, bool inside)
    {
        bool urgent = Current == State.Run || Current == State.Hunt;
        float aim = 0f, off = 0f;
        if (wanted != Vector3.zero)
        {
            float heading = Mathf.Atan2(wanted.x, wanted.z) * Mathf.Rad2Deg;
            float turnRate = Mathf.Clamp(220f / Mathf.Max(0.6f, Radius), 110f, 300f);   // big animals turn slower
            off = Mathf.DeltaAngle(yaw, heading);
            yaw = Mathf.MoveTowardsAngle(yaw, heading, turnRate * dt);
            aim = wanted.magnitude * Mathf.Clamp01(Mathf.Cos(off * Mathf.Deg2Rad));     // slow down to turn
        }
        var forward = new Vector3(Mathf.Sin(yaw * Mathf.Deg2Rad), 0f, Mathf.Cos(yaw * Mathf.Deg2Rad));
        float climb = (herds.Height(transform.position + forward) - herds.Height(transform.position)) * 45f;   // about, in degrees
        aim *= Mathf.Clamp(1f - climb / 90f, 0.6f, 1f);
        speed = Mathf.MoveTowards(speed, aim, (urgent ? 8f : 2f) * dt);

        var step = forward * speed * dt;
        var p = transform.position + step;
        if (!inside && !herds.Navigation.Free(p))
        {
            // Brushing a corner: slide along it rather than stop dead.
            var alongX = transform.position + new Vector3(step.x, 0f, 0f);
            var alongZ = transform.position + new Vector3(0f, 0f, step.z);
            bool x = herds.Navigation.Free(alongX), z = herds.Navigation.Free(alongZ);
            if (x && (!z || Mathf.Abs(step.x) >= Mathf.Abs(step.z))) p = alongX;
            else if (z) p = alongZ;
            else { p = transform.position; speed = 0f; steer = 0f; }
        }
        var nudged = p + herds.Apart(this, other) * 0.5f * dt;
        if (herds.Navigation.Free(nudged)) p = nudged;
        p = herds.KeepOffSoldiers(p, Radius);        // soldiers come before everything else
        p.y = herds.Height(p);
        transform.position = p;
        Velocity = forward * speed;

        // The body follows the lie of the land.
        var normal = herds.Normal(p);
        var lean = Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, normal, 0.7f));
        transform.rotation = Quaternion.Slerp(transform.rotation, lean * Quaternion.Euler(0f, yaw, 0f), 10f * dt);

        // Running tires it; a walk or a rest gets its breath back.
        if (speed > traits.walkSpeed * 1.7f) Stamina = Mathf.Max(0f, Stamina - dt / SprintSeconds);
        else Stamina = Mathf.Min(1f, Stamina + dt / RecoverSeconds);
        if (Stamina <= 0f) winded = true;
        else if (Stamina > 0.4f) winded = false;

        Animate(dt, Mathf.Abs(off) > 35f && wanted != Vector3.zero);
    }

    /// <summary>Wanting to go and getting nowhere: stand a moment, then find another way.</summary>
    void WatchForStuck(float dt, Vector3 preferred)
    {
        if (preferred == Vector3.zero) { stuckTime = 0f; checkedAt = transform.position; return; }
        stuckTime += dt;
        if (stuckTime < 2f) return;
        if (Flat(transform.position - checkedAt).magnitude < 0.5f)
        {
            hold = 1.5f;
            way.Clear();
            herdGoal = Vector3.zero;
            if (Current == State.Hunt) GiveUp(20f, 2f);
            else if (Current != State.Run) Enter(State.Idle, 2f);
        }
        stuckTime = 0f;
        checkedAt = transform.position;
    }

    /// <summary>Legs to match the ground covered: walk or gallop by speed, stepping round when it turns on the spot.</summary>
    void Animate(float dt, bool turning)
    {
        strideWait -= dt;
        bool now = speed > 0.22f || (strides && speed > 0.1f) || turning;
        if (now != strides && strideWait <= 0f) { strides = now; strideWait = 0.6f; }
        if (!strides)
        {
            Play(Current == State.Eat ? eatClip : idleClip);
            Rate(1f);
            return;
        }
        // Two thresholds and a shortest time between changes of gait, as for starting and stopping.
        bool fast = speed > traits.walkSpeed * (gallops ? 1.4f : 1.9f);
        if (fast != gallops && strideWait <= 0f) { gallops = fast; strideWait = 0.5f; }
        Play(gallops ? runClip : walkClip);
        Rate(Mathf.Clamp(speed / (gallops ? traits.runSpeed : traits.walkSpeed), 0.6f, 1.6f));
    }

    void Fly(float dt)
    {
        var before = Velocity;
        Velocity = AnimalSteering.Flock(herds, this, Velocity, wanderSeed, dt);
        var p = transform.position + Velocity * dt;
        var min = herds.terrain.transform.position;
        var max = min + herds.terrain.terrainData.size;
        float e = herds.catalog.edge;
        p.x = Mathf.Clamp(p.x, min.x + e, max.x - e);   // never past the boundary
        p.z = Mathf.Clamp(p.z, min.z + e, max.z - e);
        transform.position = p;

        // Leans into its turns, flaps to climb and glides on the way down.
        float turn = Vector3.SignedAngle(Flat(before), Flat(Velocity), Vector3.up) / dt;
        bank = Mathf.Lerp(bank, Mathf.Clamp(-turn * 0.8f, -40f, 40f), 2f * dt);
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(Velocity) * Quaternion.Euler(0f, 0f, bank), 4f * dt);
        Play(walkClip);
        Rate(Velocity.y > 0.3f ? 1.3f : Velocity.y < -0.3f ? 0.25f : 0.8f);
    }

    // ---- life ----------------------------------------------------------------------------------------------------

    /// <summary>A predator's bite: it costs health, slows the animal and sends it running.</summary>
    public void Bitten(KingdomAnimal predator)
    {
        if (Dead) return;
        Health -= herds.catalog.biteDamage;
        slowed = herds.catalog.bittenTime;
        if (Health <= 0f) { Die(); return; }
        hold = 0f;
        other = predator;
        if (herds.Navigation != null) Flee(predator.transform.position);
    }

    /// <summary>Kills the animal: it falls, and is removed a few seconds later.</summary>
    public void Die()
    {
        if (Dead) return;
        Velocity = Vector3.zero;
        var p = transform.position;
        p.y = herds.Height(p);
        transform.position = p;
        Enter(State.Dead, 6f);
    }

    void Enter(State state, float time)
    {
        Current = state;
        stateTime = time;
        way.Clear();
        replan = 0f;
        // Animals on foot that are still moving keep their stride; Animate changes the clip as they slow down.
        if (state == State.Dead) Play(deathClip != null ? deathClip : idleClip);
        else if (!strides && !Flies) Play(state == State.Eat ? eatClip : idleClip);
    }

    void Play(AnimationClip clip)
    {
        if (clip == null) clip = idleClip;
        if (!graph.IsValid() || clip == null || clip == current) return;
        if (playing.IsValid()) playing.Destroy();
        current = clip;
        playing = AnimationClipPlayable.Create(graph, clip);
        output.SetSourcePlayable(playing);
    }

    void Rate(float rate) { if (playing.IsValid()) playing.SetSpeed(rate); }

    void LoopClip()
    {
        if (current == null || !playing.IsValid() || playing.GetTime() < current.length) return;
        playing.SetTime(Dead ? current.length : 0);
    }

    bool Near(KingdomAnimal a, float distance) => Flat(a.transform.position - transform.position).sqrMagnitude < distance * distance;
    float Range(float a, float b) => Mathf.Lerp(a, b, (float)herds.Random.NextDouble());
    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
}
