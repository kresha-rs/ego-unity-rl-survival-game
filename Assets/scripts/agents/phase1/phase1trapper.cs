using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Sensors;
using Unity.MLAgents.Actuators;
using System.Collections;

[RequireComponent(typeof(Rigidbody))]
public class phase1trapper : Agent, ISlowable
{
    [Header("References")]
    public Transform dummyPlayer;
    public GameObject trapPrefab;

    [Header("Movement Settings")]
    public float moveSpeed = 8f;
    public float rotationSpeed = 300f;

    [Header("Episode Settings")]
    public float maxEpisodeTime = 120f;

    private Rigidbody rb;
    private float episodeTimer = 0f;
    private int episodeCount = 0;
    
    private GameObject[] activeTraps;
    private Vector3[] trapPositions;
    private int trapCount = 2;
    
    private bool isSlowed = false;
    private float slowMultiplier = 1f;
    private Coroutine slowCoroutine;
    
    private bool hasTaggedPlayer = false;
    private int playerTrapCount = 0;
    private bool wasPlayerSlowedLastFrame = false;
    
    private Vector3 lastPosition;
    private float stationaryTime = 0f;
    private float stationaryThreshold = 3f;
    
    private float lastPlayerDistToTrap = 0f;
    
    // NEW: Track last trap danger to avoid repeated penalties
    private float lastTrapDangerDist = float.MaxValue;
    
    private const float WALL_X_MIN = -4.5f;
    private const float WALL_X_MAX = 4.5f;
    private const float WALL_Z_MIN = -4.5f;
    private const float WALL_Z_MAX = 4.5f;
    private const float FLOOR_Y = 0.5f;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        
        if (rb == null)
        {
            Debug.LogError("[Trapper] NO RIGIDBODY FOUND!");
            return;
        }
        
        rb.isKinematic = false;
        rb.useGravity = true;
        rb.constraints = RigidbodyConstraints.FreezeRotation | RigidbodyConstraints.FreezePositionY;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
        rb.mass = 1f;
        rb.linearDamping = 0f;
        
        activeTraps = new GameObject[trapCount];
        trapPositions = new Vector3[trapCount];
    }

    void Start()
    {
        if (trapPrefab == null)
            Debug.LogError("[Trapper] TRAP PREFAB NOT ASSIGNED!");
        if (dummyPlayer == null)
            Debug.LogError("[TRAPPER] DUMMY PLAYER NOT ASSIGNED!");
    }

    public override void OnEpisodeBegin()
    {
        episodeCount++;
        episodeTimer = 0f;
        isSlowed = false;
        slowMultiplier = 1f;
        hasTaggedPlayer = false;
        playerTrapCount = 0;
        wasPlayerSlowedLastFrame = false;
        stationaryTime = 0f;
        lastPlayerDistToTrap = 0f;
        lastTrapDangerDist = float.MaxValue;
        
        if (slowCoroutine != null)
        {
            StopCoroutine(slowCoroutine);
            slowCoroutine = null;
        }
        
        for (int i = 0; i < activeTraps.Length; i++)
        {
            if (activeTraps[i] != null)
            {
                Destroy(activeTraps[i]);
                activeTraps[i] = null;
            }
        }
        
        SpawnTraps();
        
        Vector3 agentPos = GetSafeSpawnPosition(2f);
        transform.position = agentPos;
        transform.rotation = Quaternion.Euler(0, Random.Range(0f, 360f), 0);
        lastPosition = agentPos;
        
        if (dummyPlayer != null)
        {
            Vector3 playerPos = GetSafeSpawnPosition(2f, agentPos, 4f);
            dummyPlayer.position = playerPos;
            dummyPlayer.rotation = Quaternion.Euler(0, Random.Range(0f, 360f), 0);
        }
        
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        
        Debug.Log($"[Trapper] Episode {episodeCount} started");
    }

    Vector3 GetSafeSpawnPosition(float minTrapDistance, Vector3 avoidPos = default, float minAvoidDist = 0f)
    {
        Vector3 pos = Vector3.zero;
        int maxAttempts = 50;
        
        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            pos = new Vector3(
                Random.Range(WALL_X_MIN + 1f, WALL_X_MAX - 1f),
                FLOOR_Y,
                Random.Range(WALL_Z_MIN + 1f, WALL_Z_MAX - 1f)
            );
            
            bool isSafe = true;
            for (int i = 0; i < trapCount; i++)
            {
                if (Vector3.Distance(pos, trapPositions[i]) < minTrapDistance)
                {
                    isSafe = false;
                    break;
                }
            }
            
            if (avoidPos != default && Vector3.Distance(pos, avoidPos) < minAvoidDist)
            {
                isSafe = false;
            }
            
            if (isSafe) break;
        }
        
        return pos;
    }

    void SpawnTraps()
    {
        Vector3[] possiblePositions = new Vector3[]
        {
            new Vector3(-2.5f, 0f, -2.5f),
            new Vector3(2.5f, 0f, -2.5f),
            new Vector3(-2.5f, 0f, 2.5f),
            new Vector3(2.5f, 0f, 2.5f),
            new Vector3(0f, 0f, 0f),
        };
        
        for (int i = 0; i < possiblePositions.Length; i++)
        {
            int randomIndex = Random.Range(i, possiblePositions.Length);
            Vector3 temp = possiblePositions[i];
            possiblePositions[i] = possiblePositions[randomIndex];
            possiblePositions[randomIndex] = temp;
        }
        
        for (int i = 0; i < trapCount; i++)
        {
            trapPositions[i] = possiblePositions[i];
            
            if (trapPrefab != null)
            {
                activeTraps[i] = Instantiate(trapPrefab, possiblePositions[i], Quaternion.identity);
                activeTraps[i].name = $"Trap_{episodeCount}_{i}";
            }
        }
    }

    public override void CollectObservations(VectorSensor sensor)
    {
        if (dummyPlayer == null)
        {
            for (int i = 0; i < 12; i++) sensor.AddObservation(0f);
            return;
        }
        
        Vector3 agentPos = transform.position;
        Vector3 playerPos = dummyPlayer.position;
        
        Vector3 toPlayer = playerPos - agentPos;
        sensor.AddObservation(toPlayer / 10f);
        
        sensor.AddObservation(rb.linearVelocity.magnitude / moveSpeed);
        
        sensor.AddObservation(isSlowed ? 1f : 0f);
        
        Vector3 nearestToAgent = GetNearestTrapPosition(agentPos);
        sensor.AddObservation((nearestToAgent - agentPos) / 10f);
        
        Vector3 nearestToPlayer = GetNearestTrapPosition(playerPos);
        sensor.AddObservation((nearestToPlayer - playerPos) / 10f);
        
        float dist = Vector3.Distance(playerPos, nearestToPlayer);
        sensor.AddObservation(dist / 10f);
    }

    Vector3 GetNearestTrapPosition(Vector3 from)
    {
        Vector3 nearest = trapPositions[0];
        float minDist = Vector3.Distance(from, trapPositions[0]);
        
        for (int i = 1; i < trapCount; i++)
        {
            float d = Vector3.Distance(from, trapPositions[i]);
            if (d < minDist)
            {
                minDist = d;
                nearest = trapPositions[i];
            }
        }
        return nearest;
    }

    public override void OnActionReceived(ActionBuffers actions)
    {
        if (dummyPlayer == null)
        {
            EndEpisode();
            return;
        }
        
        episodeTimer += Time.fixedDeltaTime;
        Vector3 agentPos = transform.position;
        Vector3 playerPos = dummyPlayer.position;
        float distToPlayer = Vector3.Distance(agentPos, playerPos);
        
        // === EPISODE END CONDITIONS ===
        
        if (agentPos.x < WALL_X_MIN || agentPos.x > WALL_X_MAX ||
            agentPos.z < WALL_Z_MIN || agentPos.z > WALL_Z_MAX)
        {
            SetReward(-5f);
            Debug.Log("[Trapper] Out of bounds!");
            EndEpisode();
            return;
        }
        
        if (episodeTimer >= maxEpisodeTime)
        {
            AddReward(-0.05f);
        }
        
        // === BASE PENALTIES ===
        
        AddReward(-0.0005f);
        
        float movementDelta = Vector3.Distance(agentPos, lastPosition);
        if (movementDelta < 0.1f)
        {
            stationaryTime += Time.fixedDeltaTime;
            if (stationaryTime > stationaryThreshold)
            {
                AddReward(-0.01f);
            }
        }
        else
        {
            stationaryTime = 0f;
        }
        lastPosition = agentPos;
        
        var playerSlowable = dummyPlayer.GetComponent<ISlowable>();
        bool playerIsSlowed = playerSlowable != null && playerSlowable.IsSlowed();
        
        // DETECT TRAP SUCCESS
        if (playerIsSlowed && !wasPlayerSlowedLastFrame)
        {
            playerTrapCount++;
            float trapReward = 15f * playerTrapCount;
            AddReward(trapReward);
            Debug.Log($"[Trapper]  Player trapped {playerTrapCount}x! +{trapReward}");
        }
        wasPlayerSlowedLastFrame = playerIsSlowed;
        
        // === REFINED TRAP AVOIDANCE: Only penalize getting CLOSER to danger ===
        float distToNearestTrap = Vector3.Distance(agentPos, GetNearestTrapPosition(agentPos));
        
        if (!isSlowed)
        {
            // CRITICAL: Actually IN the trap (< 0.7 units)
            if (distToNearestTrap < 0.7f)
            {
                // Only big penalty if getting CLOSER (approaching)
                if (distToNearestTrap < lastTrapDangerDist)
                {
                    AddReward(-3.5f);
                    Debug.Log($"[Trapper] ⚠️ TOO CLOSE! Dist: {distToNearestTrap:F2}");
                }
            }
            // DANGEROUS: Very risky (0.7-1.0 units)
            else if (distToNearestTrap < 1.0f)
            {
                float dangerFactor = (1.0f - distToNearestTrap) / 0.3f;
                // Scaled penalty based on approach
                if (distToNearestTrap < lastTrapDangerDist)
                {
                    AddReward(-1.8f * dangerFactor);
                }
            }
            // RISKY: Close but acceptable (1.0-1.5 units) - slightly expanded
            else if (distToNearestTrap < 1.5f)
            {
                float riskFactor = (1.5f - distToNearestTrap) / 0.5f;
                AddReward(-0.3f * riskFactor);
            }
            // SAFE: > 1.5 units - NO PENALTY, be aggressive!
        }
        
        lastTrapDangerDist = distToNearestTrap;
        
        // === DOLPHIN PSYCHO MODE ===
        Vector3 nearestTrapToPlayer = GetNearestTrapPosition(playerPos);
        float playerDistToTrap = Vector3.Distance(playerPos, nearestTrapToPlayer);
        
        float aggressionMultiplier = 1f + (playerTrapCount * 0.4f);
        
        // HERDING PROGRESS
        if (lastPlayerDistToTrap > 0f && !playerIsSlowed)
        {
            float trapProximityChange = lastPlayerDistToTrap - playerDistToTrap;
            if (trapProximityChange > 0f)
            {
                AddReward(trapProximityChange * 3f);
            }
        }
        lastPlayerDistToTrap = playerDistToTrap;
        
        // SITUATION 1: Player FAR from traps (>4 units) - AGGRESSIVE HERD
        if (!playerIsSlowed && playerDistToTrap > 4f)
        {
            if (distToPlayer < 7f)
            {
                float chaseReward = (7f - distToPlayer) / 7f;
                AddReward(chaseReward * 0.35f);
            }
            
            Vector3 playerToTrap = (nearestTrapToPlayer - playerPos).normalized;
            Vector3 agentToPlayer = (playerPos - agentPos).normalized;
            float herdingAlignment = Vector3.Dot(agentToPlayer, playerToTrap);
            
            if (herdingAlignment > 0.3f && distToPlayer < 5f && distToPlayer > 1.5f)
            {
                AddReward(herdingAlignment * 0.2f);
            }
            
            if (episodeTimer > 30f && playerTrapCount == 0)
            {
                if (distToPlayer < 6f)
                {
                    AddReward(0.15f);
                }
            }
        }
        
        // SITUATION 2: Player NEAR traps (≤4 units) - PSYCHO TAUNT MODE
        else if (!playerIsSlowed && playerDistToTrap <= 4f)
        {
            if (playerDistToTrap < 3f)
            {
                float trapDanger = (3f - playerDistToTrap) / 3f;
                AddReward(trapDanger * 0.25f);
            }
            
            Vector3 trapToPlayer = (playerPos - nearestTrapToPlayer).normalized;
            Vector3 trapToAgent = (agentPos - nearestTrapToPlayer).normalized;
            float blockingAlignment = Vector3.Dot(trapToPlayer, trapToAgent);
            
            if (blockingAlignment > 0.3f && distToPlayer > 1.5f && distToPlayer < 4f)
            {
                AddReward(blockingAlignment * 0.25f);
            }
            
            if (distToPlayer > 1.5f && distToPlayer < 3f)
            {
                AddReward(0.15f);
            }
            
            if (movementDelta < 0.05f && distToPlayer < 3f && playerDistToTrap < 3f)
            {
                AddReward(0.025f);
            }
            
            if (distToPlayer > 4f)
            {
                AddReward(-0.02f);
            }
        }
        
        // === ATTACK MODE: Player trapped ===
        if (playerIsSlowed && !isSlowed)
        {
            AddReward(15f);
            
            if (distToPlayer < 5f)
            {
                float finishReward = (5f - distToPlayer) / 5f;
                AddReward(finishReward * 1.5f * aggressionMultiplier);
            }
        }
        
        // PENALTY: Being slowed yourself
        if (isSlowed && !playerIsSlowed)
        {
            AddReward(-0.05f);
        }

        // === MOVEMENT ===
        
        int forward = actions.DiscreteActions[0];
        int rotate = actions.DiscreteActions[1];
        
        if (rotate == 1)
        {
            transform.Rotate(Vector3.up, -rotationSpeed * Time.fixedDeltaTime);
        }
        else if (rotate == 2)
        {
            transform.Rotate(Vector3.up, rotationSpeed * Time.fixedDeltaTime);
        }
        
        float currentSpeed = moveSpeed * slowMultiplier;
        Vector3 moveDir = Vector3.zero;
        
        if (forward == 1)
        {
            moveDir = transform.forward;
        }
        else if (forward == 2)
        {
            moveDir = -transform.forward;
        }
        
        if (moveDir.magnitude > 0.1f)
        {
            Vector3 nextPos = rb.position + moveDir * currentSpeed * Time.fixedDeltaTime;
            nextPos.y = FLOOR_Y;
            rb.MovePosition(nextPos);
        }
        
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
    }

    void OnCollisionEnter(Collision collision)
    {
        if (collision.gameObject == dummyPlayer.gameObject && !hasTaggedPlayer)
        {
            hasTaggedPlayer = true;
            
            var playerSlowable = dummyPlayer.GetComponent<ISlowable>();
            bool playerIsSlowed = playerSlowable != null && playerSlowable.IsSlowed();
            
            float timeBonus = Mathf.Clamp((maxEpisodeTime - episodeTimer) / maxEpisodeTime, 0f, 1f) * 10f;
            
            if (playerIsSlowed)
            {
                float trapBonus = 50f + (playerTrapCount - 1) * 25f;
                SetReward(trapBonus + timeBonus);
                Debug.Log($"[Trapper] 🐬✓ PSYCHO WIN! Trapped {playerTrapCount}x then tagged! Time: {episodeTimer:F1}s, Reward: {trapBonus + timeBonus:F1}");
            }
            else
            {
                SetReward(15f + timeBonus * 0.5f);
                Debug.Log($"[Trapper] Direct tag. Time: {episodeTimer:F1}s, Reward: {15f + timeBonus * 0.5f:F1}");
            }
            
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

    public void ApplySlow(float multiplier, float duration)
    {
        if (slowCoroutine != null) StopCoroutine(slowCoroutine);
        slowCoroutine = StartCoroutine(SlowEffect(multiplier, duration));
    }

    public bool IsSlowed()
    {
        return isSlowed;
    }

    private IEnumerator SlowEffect(float multiplier, float duration)
    {
        isSlowed = true;
        slowMultiplier = multiplier;
        Debug.Log($"[Trapper] Got trapped! Slowed to {multiplier}x");
        
        yield return new WaitForSeconds(duration);
        
        isSlowed = false;
        slowMultiplier = 1f;
        slowCoroutine = null;
        Debug.Log("[Trapper] Trap effect ended");
    }

    void OnDrawGizmos()
    {
        Gizmos.color = Color.green;
        Gizmos.DrawRay(transform.position, transform.forward * 2f);
        
        if (trapPositions != null)
        {
            foreach (var pos in trapPositions)
            {
                // CRITICAL zone (0.7 units) - RED
                Gizmos.color = new Color(1f, 0f, 0f, 0.8f);
                Gizmos.DrawWireSphere(pos, 0.7f);
                
                // DANGEROUS zone (1.0 units) - ORANGE
                Gizmos.color = new Color(1f, 0.5f, 0f, 0.5f);
                Gizmos.DrawWireSphere(pos, 1.0f);
                
                // RISKY zone (1.5 units) - YELLOW (very faint)
                Gizmos.color = new Color(1f, 1f, 0f, 0.2f);
                Gizmos.DrawWireSphere(pos, 1.5f);
                
                // SAFE zone (beyond 1.5) - no visual, full freedom!
            }
        }
        
        if (dummyPlayer != null)
        {
            var playerSlowable = dummyPlayer.GetComponent<ISlowable>();
            bool playerIsSlowed = playerSlowable != null && playerSlowable.IsSlowed();
            
            Vector3 nearestTrap = GetNearestTrapPosition(dummyPlayer.position);
            float playerDistToTrap = Vector3.Distance(dummyPlayer.position, nearestTrap);
            
            if (!playerIsSlowed && playerDistToTrap <= 4f)
            {
                Gizmos.color = Color.yellow;
                Gizmos.DrawLine(dummyPlayer.position, nearestTrap);
                
                Gizmos.color = Color.magenta;
                Gizmos.DrawLine(transform.position, dummyPlayer.position);
                
                Gizmos.color = new Color(1f, 0f, 1f, 0.15f);
                Gizmos.DrawWireSphere(transform.position, 3f);
            }
            else if (playerIsSlowed)
            {
                Gizmos.color = Color.red;
                Gizmos.DrawLine(transform.position, dummyPlayer.position);
            }
            else
            {
                Gizmos.color = Color.cyan;
                Gizmos.DrawLine(transform.position, dummyPlayer.position);
            }
        }
        
        Gizmos.color = isSlowed ? Color.red : Color.white;
        Gizmos.DrawWireSphere(transform.position, 0.6f);
    }
}