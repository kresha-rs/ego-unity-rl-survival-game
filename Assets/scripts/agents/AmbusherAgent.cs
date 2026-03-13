using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Sensors;
using Unity.MLAgents.Actuators;

[RequireComponent(typeof(Rigidbody))]
public class AmbusherAgent : Agent
{
    [Header("Room Bounds")]
    public Vector2 xBounds = new Vector2(-4.5f, 4.5f);
    public Vector2 zBounds = new Vector2(-4.5f, 4.5f);

    [Header("References")]
    public Transform dummyPlayer;

    [Header("Movement Settings")]
    public float creepSpeed = 1.2f;      // Slow stalking
    public float strikeSpeed = 8f;      // Fast strike
    public float maxSpeed = 12f;

    [Header("Energy & Episode")]
    public float maxEnergy = 100f;
    public float energy = 100f;
    public float idleEnergyDrain = 0.03f;    // Very cheap to wait
    public float creepEnergyDrain = 0.1f;    // Cheap to creep
    public float strikeEnergyDrain = 1.5f;   // Expensive to sprint
    public float maxEpisodeTime = 45f;

    [Header("Ambush Behavior")]
    public float stalkDistance = 4f;         // Stay beyond this (patient waiting)
    public float strikeDistance = 2.5f;      // Attack when closer than this
    public float minEnergyToStrike = 20f;    // Need energy reserve

    private Rigidbody rb;
    private float episodeTimer = 0f;
    private float timeSittingStill = 0f;
    private bool isStriking = false;
    private int episodeCount = 0;
    private Vector3 lastPosition;

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        rb.constraints = RigidbodyConstraints.FreezeRotation | RigidbodyConstraints.FreezePositionY;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
    }

    public override void OnEpisodeBegin()
    {
        episodeCount++;
        energy = maxEnergy;
        episodeTimer = 0f;
        timeSittingStill = 0f;
        isStriking = false;

        if (episodeCount % 10 == 0)
        {
            Debug.Log($"[Ambusher] Episode {episodeCount} started");
        }

        // Spawn agent and player with decent separation
        transform.localPosition = new Vector3(
            Random.Range(-3f, 3f),
            0.5f,
            Random.Range(-3f, 3f)
        );

        if (dummyPlayer != null)
        {
            Vector3 playerPos;
            int attempts = 0;
            do {
                playerPos = new Vector3(
                    Random.Range(-3f, 3f),
                    0.5f,
                    Random.Range(-3f, 3f)
                );
                attempts++;
                if (attempts > 10) break;
            } while (Vector3.Distance(transform.localPosition, playerPos) < 2.5f);
            
            dummyPlayer.localPosition = playerPos;
        }

        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        lastPosition = transform.localPosition;
    }

    public override void CollectObservations(VectorSensor sensor)
    {
        Vector3 toPlayer = dummyPlayer.localPosition - transform.localPosition;
        sensor.AddObservation(toPlayer.normalized);         // 3
        sensor.AddObservation(toPlayer.magnitude);          // 1
        sensor.AddObservation(rb.linearVelocity.magnitude);       // 1
        sensor.AddObservation(energy / maxEnergy);          // 1
        sensor.AddObservation(isStriking ? 1f : 0f);       // 1
        sensor.AddObservation(Mathf.Min(timeSittingStill / 15f, 1f)); // 1
        
        float dot = Vector3.Dot(transform.forward, toPlayer.normalized);
        sensor.AddObservation(dot);                         // 1
        // Total: 9 observations
    }

    public override void OnActionReceived(ActionBuffers actions)
    {
        episodeTimer += Time.deltaTime;
        float dist = Vector3.Distance(transform.localPosition, dummyPlayer.localPosition);
        float speed = rb.linearVelocity.magnitude;

        // SAFETY: Escape check
        Vector3 pos = transform.localPosition;
        if (pos.x < xBounds.x || pos.x > xBounds.y ||
            pos.z < zBounds.x || pos.z > zBounds.y)

        {
            Debug.LogWarning("[Ambusher] ESCAPED BOUNDS!");
            AddReward(-5f);
            EndEpisode();
            return;
        }

        // Energy drain based on activity
        if (speed < 0.2f)
            energy -= idleEnergyDrain * Time.deltaTime;
        else if (speed < 3f)
            energy -= creepEnergyDrain * Time.deltaTime;
        else
            energy -= strikeEnergyDrain * Time.deltaTime;

        // Failure conditions
        if (energy <= 0f)
        {
            Debug.Log("[Ambusher] OUT OF ENERGY");
            AddReward(-8f);
            EndEpisode();
            return;
        }

        if (episodeTimer >= maxEpisodeTime)
        {
            Debug.Log("[Ambusher] TIMEOUT");
            AddReward(-10f);
            EndEpisode();
            return;
        }

        // ===========================
        // AMBUSH REWARDS (PROPER STEALTH PREDATOR)
        // ===========================
        
        // 1. PATIENCE: Reward sitting still when FAR from target
        if (speed < 0.2f && dist > stalkDistance)
        {
            timeSittingStill += Time.deltaTime;
            AddReward(0.008f); // INCREASED: Patience is a virtue!
        }
        else if (speed > 0.5f && dist > stalkDistance)
        {
            // Penalty for moving when should be waiting
            AddReward(-0.008f * speed); // INCREASED: Don't move!
            timeSittingStill = 0f;
        }
        else
        {
            timeSittingStill = 0f;
        }

        // 2. ENERGY CONSERVATION: Reward high energy
        AddReward(0.001f * (energy / maxEnergy));

        // 3. STALKING: Slow approach when in stalking range
        if (dist <= stalkDistance && dist > strikeDistance)
        {
            if (speed > 0.1f && speed < 2f) // Slow movement = good
            {
                AddReward(0.001f); // REDUCED: Don't reward stalking too much
            }
            else if (speed > 4f) // Too fast = bad (wasting energy)
            {
                AddReward(-0.01f); // INCREASED: Big penalty for rushing
            }
        }

        // 4. STRIKE TRIGGER: BIG reward for initiating strike at right moment
        if (!isStriking && dist <= strikeDistance && energy > minEnergyToStrike)
        {
            isStriking = true;
            
            // Bonus for patience before striking
            float patienceBonus = Mathf.Min(timeSittingStill / 10f, 1.5f);
            AddReward(2.0f + patienceBonus); // HUGE reward for good timing!
            
            Debug.Log($"[Ambusher] STRIKE INITIATED! Patience: {timeSittingStill:F1}s");
        }

        // 5. STRIKE EXECUTION: Reward aggressive pursuit during strike
        if (isStriking)
        {
            energy -= 0.8f * Time.deltaTime; // flat strike upkeep
            Vector3 toPlayer = (dummyPlayer.localPosition - transform.localPosition).normalized;
            float chaseAlignment = Vector3.Dot(transform.forward, toPlayer);
            
            // Reward facing target
            if (chaseAlignment > 0.7f)
            {
                AddReward(0.005f);
                
                // Extra reward for moving fast toward target
                if (speed > 6f)
                {
                    AddReward(0.01f);
                }
            }
            
            // If target escapes during strike, penalty and reset
            if (dist > strikeDistance + 1.5f)
            {
                energy -= 12f;        // heavy stamina loss
                AddReward(-0.5f);     // small shaping penalty
                isStriking = false;

            }
        }

        // 6. PENALTY: Don't strike too early (low energy)
        if (speed > 6f && energy < minEnergyToStrike && dist > strikeDistance)
        {
            AddReward(-0.01f); // Don't waste energy!
        }

        // ===========================
        // MOVEMENT
        // ===========================

        int forward = actions.DiscreteActions[0];
        int rotate = actions.DiscreteActions[1];

        // Speed based on behavior state
        float moveSpeed = 0f;
        
        if (isStriking)
        {
            float energyFactor = Mathf.Clamp01(energy / maxEnergy);
            moveSpeed = strikeSpeed * Mathf.Lerp(0.5f, 1f, energyFactor);
        }
        else if (dist <= stalkDistance && dist > strikeDistance)
        {
            moveSpeed = creepSpeed; // Slow stalk
        }
        else if (dist > stalkDistance)
        {
            moveSpeed = creepSpeed * 0.5f; // Barely move when far
        }

        Vector3 moveDir = Vector3.zero;
        if (forward == 1) moveDir = transform.forward;
        else if (forward == 2) moveDir = -transform.forward;

        if (moveDir.magnitude > 0.1f)
        {
            Vector3 nextPos = rb.position + moveDir.normalized * moveSpeed * Time.fixedDeltaTime;
            
            nextPos.x = Mathf.Clamp(nextPos.x, xBounds.x, xBounds.y);
            nextPos.z = Mathf.Clamp(nextPos.z, zBounds.x, zBounds.y);

            
            rb.MovePosition(nextPos);
        }

        float rotSpeed = isStriking ? 12f : 6f;
        if (rotate == 1) transform.Rotate(Vector3.up, -rotSpeed);
        else if (rotate == 2) transform.Rotate(Vector3.up, rotSpeed);

        if (rb.linearVelocity.magnitude > maxSpeed)
            rb.linearVelocity = rb.linearVelocity.normalized * maxSpeed;

        // ===========================
        // SUCCESS
        // ===========================

        if (dist < 1.2f)
        {
            // Calculate bonuses
            float energyBonus = (energy / maxEnergy) * 2f;      // More energy = better
            float speedBonus = (maxEpisodeTime - episodeTimer) * 0.2f; // Faster = better
            float patienceBonus = timeSittingStill > 5f ? 2f : 0f;     // Patient = better
            
            float totalReward = 10f + energyBonus + speedBonus + patienceBonus;
            SetReward(totalReward);
            
            Debug.Log($"[Ambusher] SUCCESS! Total: {totalReward:F2} (E:{energy:F0} T:{episodeTimer:F1}s P:{timeSittingStill:F1}s)");
            EndEpisode();
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.transform == dummyPlayer)
        {
            float energyBonus = (energy / maxEnergy) * 2f;
            float speedBonus = (maxEpisodeTime - episodeTimer) * 0.2f;
            float patienceBonus = timeSittingStill > 5f ? 2f : 0f;
            float totalReward = 10f + energyBonus + speedBonus + patienceBonus;
            
            SetReward(totalReward);
            Debug.Log($"[Ambusher] TAGGED! Reward: {totalReward:F2}");
            EndEpisode();
        }
    }

    public override void Heuristic(in ActionBuffers actionsOut)
    {
        var da = actionsOut.DiscreteActions;
        da[0] = 0;
        da[1] = 0;

        if (Input.GetKey(KeyCode.W)) da[0] = 1;
        if (Input.GetKey(KeyCode.S)) da[0] = 2;
        if (Input.GetKey(KeyCode.A)) da[1] = 1;
        if (Input.GetKey(KeyCode.D)) da[1] = 2;
    }
}