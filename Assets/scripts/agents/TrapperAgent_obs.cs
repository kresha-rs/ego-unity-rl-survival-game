using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Sensors;
using Unity.MLAgents.Actuators;
using System.Collections;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(CapsuleCollider))]
public class TrapperAgent_obs : Agent, ISlowable
{
    [Header("References")]
    public Transform dummyPlayer;
    public GameObject trapPrefab;
    public Transform trapArea;

    [Header("Room Bounds")]
    public Vector2 xBounds = new Vector2(-13.5f, 13.5f);
    public Vector2 zBounds = new Vector2(-10f, 10f);
    public float floorY = 0.5f;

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
    private int trapCount = 3;

    private bool isSlowed = false;
    private float slowMultiplier = 1f;
    private Coroutine slowCoroutine;
    private bool insideRewardZone = false;

    private int playerTrapCount = 0;
    private bool wasPlayerSlowedLastFrame = false;

    private Vector3 lastPosition;
    private float stationaryTime = 0f;
    private float stationaryThreshold = 3f;

    private float lastPlayerDistToTrap = 0f;
    private float lastTrapDangerDist = float.MaxValue;
    private float holdTimer = 0f;
    private const float HOLD_DURATION = 10f;
    private bool holdCompleted = false;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();

        if (rb == null)
        {
            Debug.LogError("[Trapper] NO RIGIDBODY FOUND!");
            return;
        }

        rb.useGravity = false;
        rb.isKinematic = false;

        rb.constraints =
            RigidbodyConstraints.FreezeRotationX |
            RigidbodyConstraints.FreezeRotationZ |
            RigidbodyConstraints.FreezePositionY;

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
        playerTrapCount = 0;
        wasPlayerSlowedLastFrame = false;
        stationaryTime = 0f;
        lastPlayerDistToTrap = 0f;
        lastTrapDangerDist = float.MaxValue;
        holdTimer = 0f;
        holdCompleted = false;

        // ── Stop any slow effect on THIS agent ──────────────────────────
        if (slowCoroutine != null)
        {
            StopCoroutine(slowCoroutine);
            slowCoroutine = null;
        }
        isSlowed = false;
        slowMultiplier = 1f;

        // ── CRITICAL: Cancel any lingering slow on the DummyPlayer ──────
        // Without this the SlowRoutine coroutine keeps running into the
        // next episode and the dummy stays slowed from the previous round.
        if (dummyPlayer != null)
        {
            var dummy = dummyPlayer.GetComponent<DummyPlayer_Emergent1>();
            if (dummy != null)
                dummy.ForceRemoveSlow();
        }

        // ── Reset dummy's waypoint path / position ───────────────────────
        if (dummyPlayer != null)
        {
            var dummy = dummyPlayer.GetComponent<DummyPlayer_Emergent1>();
            dummy?.ResetDummy();
        }

        // ── Destroy old traps ─────────────────────────────────────────────
        for (int i = 0; i < activeTraps.Length; i++)
        {
            if (activeTraps[i] != null)
            {
                Destroy(activeTraps[i]);
                activeTraps[i] = null;
            }
        }

        SpawnTraps();

        // ── Spawn trapper ─────────────────────────────────────────────────
        Vector3 agentPos = GetHallwaySpawnPosition(2f);
        CapsuleCollider col = GetComponent<CapsuleCollider>();
        agentPos.y = col != null ? col.height * 0.5f : floorY;

        rb.position = agentPos;
        rb.rotation = Quaternion.Euler(0, Random.Range(0f, 360f), 0);
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        lastPosition = agentPos;

        Debug.Log($"[Trapper] Episode {episodeCount} started");
    }

    Vector3 GetHallwaySpawnPosition(float minTrapDistance)
    {
        if (trapArea == null)
            return GetSafeSpawnPosition(minTrapDistance);

        Vector3 center = trapArea.position;
        Vector3 size = trapArea.localScale;

        for (int attempt = 0; attempt < 50; attempt++)
        {
            float x = Random.Range(center.x - size.x / 2f, center.x + size.x / 2f);
            float z = Random.Range(center.z - size.z / 2f, center.z + size.z / 2f);
            Vector3 pos = new Vector3(x, floorY, z);

            bool safe = true;
            for (int i = 0; i < trapCount; i++)
            {
                if (Vector3.Distance(pos, trapPositions[i]) < minTrapDistance)
                {
                    safe = false;
                    break;
                }
            }
            if (safe) return pos;
        }

        return center;
    }

    Vector3 GetSafeSpawnPosition(float minTrapDistance, Vector3 avoidPos = default, float minAvoidDist = 0f)
    {
        Vector3 pos = Vector3.zero;

        for (int attempt = 0; attempt < 50; attempt++)
        {
            pos = new Vector3(
                Random.Range(xBounds.x, xBounds.y),
                floorY,
                Random.Range(zBounds.x, zBounds.y)
            );

            bool isSafe = true;
            for (int i = 0; i < trapCount; i++)
            {
                if (trapPositions[i] != Vector3.zero &&
                    Vector3.Distance(pos, trapPositions[i]) < minTrapDistance)
                {
                    isSafe = false;
                    break;
                }
            }

            if (avoidPos != default && Vector3.Distance(pos, avoidPos) < minAvoidDist)
                isSafe = false;

            if (isSafe) return pos;
        }

        return pos;
    }

    void SpawnTraps()
    {
        if (trapArea == null)
        {
            Debug.LogError("[Trapper] TrapArea not assigned!");
            return;
        }

        Vector3 center = trapArea.position;
        Vector3 size = trapArea.localScale;

        for (int i = 0; i < trapCount; i++)
        {
            Vector3 spawnPos;
            int attempts = 0;

            do
            {
                float x = Random.Range(center.x - size.x / 2f, center.x + size.x / 2f);
                float z = Random.Range(center.z - size.z / 2f, center.z + size.z / 2f);
                spawnPos = new Vector3(x, trapArea.position.y + 0.05f, z);
                attempts++;
            }
            while (IsTooCloseToOtherTraps(spawnPos, i) && attempts < 20);

            trapPositions[i] = spawnPos;
            activeTraps[i] = Instantiate(trapPrefab, spawnPos, Quaternion.identity);
            activeTraps[i].tag = "Trap";
            activeTraps[i].name = $"HallwayTrap_{episodeCount}_{i}";
        }
    }

    bool IsTooCloseToOtherTraps(Vector3 pos, int currentIndex)
    {
        for (int j = 0; j < currentIndex; j++)
        {
            if (Vector3.Distance(pos, trapPositions[j]) < 4f)
                return true;
        }
        return false;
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
        sensor.AddObservation(Vector3.Distance(transform.position, lastPosition) / Time.fixedDeltaTime / moveSpeed);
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
        if (trapPositions == null || trapPositions.Length == 0)
            return transform.position;

        Vector3 nearest = trapPositions[0];
        float minDist = float.MaxValue;

        for (int i = 0; i < trapPositions.Length; i++)
        {
            if (trapPositions[i] == Vector3.zero) continue;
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
        if (dummyPlayer == null) return;

        episodeTimer += Time.fixedDeltaTime;

        Vector3 agentPos = transform.position;
        Vector3 playerPos = dummyPlayer.position;

        // === REWARD ZONE ===
        Vector3 hallCenter = trapArea.position;
        Vector3 hallSize = trapArea.localScale;
        float margin = 2.5f;
        float halfX = hallSize.x * 0.5f + margin;
        float halfZ = hallSize.z * 0.5f + margin;

        insideRewardZone =
            agentPos.x > hallCenter.x - halfX &&
            agentPos.x < hallCenter.x + halfX &&
            agentPos.z > hallCenter.z - halfZ &&
            agentPos.z < hallCenter.z + halfZ;

        float distToPlayer = Vector3.Distance(agentPos, playerPos);

        // === BOUNDS — clamp, don't end episode ===
        if (agentPos.x < xBounds.x || agentPos.x > xBounds.y ||
            agentPos.z < zBounds.x || agentPos.z > zBounds.y)
        {
            AddReward(-1f);
            Vector3 clamped = rb.position;
            clamped.x = Mathf.Clamp(clamped.x, xBounds.x + 0.5f, xBounds.y - 0.5f);
            clamped.z = Mathf.Clamp(clamped.z, zBounds.x + 0.5f, zBounds.y - 0.5f);
            rb.position = clamped;
            return;
        }

        // === BASE PENALTIES ===
        AddReward(-0.0005f);

        float movementDelta = Vector3.Distance(agentPos, lastPosition);
        if (movementDelta < 0.1f)
        {
            stationaryTime += Time.fixedDeltaTime;
            if (stationaryTime > stationaryThreshold)
                AddReward(-0.03f);
        }
        else
        {
            stationaryTime = 0f;
        }
        lastPosition = agentPos;

        var playerSlowable = dummyPlayer.GetComponent<ISlowable>();
        bool playerIsSlowed = playerSlowable != null && playerSlowable.IsSlowed();

        // === TRAP SUCCESS ===
        if (playerIsSlowed && !wasPlayerSlowedLastFrame)
        {
            playerTrapCount++;
            float trapReward = 15f * playerTrapCount;
            if (insideRewardZone)
                AddReward(trapReward);
            Debug.Log($"[Trapper] Player trapped {playerTrapCount}x! +{trapReward}");
        }
        wasPlayerSlowedLastFrame = playerIsSlowed;

        // === TRAP AVOIDANCE ===
        float distToNearestTrap = Vector3.Distance(agentPos, GetNearestTrapPosition(agentPos));

        if (!isSlowed)
        {
            if (distToNearestTrap < 0.7f)
            {
                if (distToNearestTrap < lastTrapDangerDist)
                    AddReward(-3.5f);
            }
            else if (distToNearestTrap < 1.0f)
            {
                float dangerFactor = (1.0f - distToNearestTrap) / 0.3f;
                if (distToNearestTrap < lastTrapDangerDist)
                    AddReward(-1.8f * dangerFactor);
            }
            else if (distToNearestTrap < 1.5f)
            {
                float riskFactor = (1.5f - distToNearestTrap) / 0.5f;
                AddReward(-0.3f * riskFactor);
            }
        }
        lastTrapDangerDist = distToNearestTrap;

        // === HERDING ===
        Vector3 nearestTrapToPlayer = GetNearestTrapPosition(playerPos);
        float playerDistToTrap = Vector3.Distance(playerPos, nearestTrapToPlayer);

        if (lastPlayerDistToTrap > 0f && !playerIsSlowed)
        {
            float trapProximityChange = lastPlayerDistToTrap - playerDistToTrap;
            if (trapProximityChange > 0f && insideRewardZone)
                AddReward(trapProximityChange * 5f);
        }
        lastPlayerDistToTrap = playerDistToTrap;

        if (!playerIsSlowed && playerDistToTrap > 4f)
        {
            if (distToPlayer < 7f && insideRewardZone)
                AddReward(((7f - distToPlayer) / 7f) * 0.08f);

            Vector3 playerToTrap = (nearestTrapToPlayer - playerPos).normalized;
            Vector3 agentToPlayer = (playerPos - agentPos).normalized;
            float herdingAlignment = Vector3.Dot(agentToPlayer, playerToTrap);

            if (herdingAlignment > 0.3f && distToPlayer < 5f && distToPlayer > 1.5f && insideRewardZone)
                AddReward(herdingAlignment * 0.2f);

        }
        else if (!playerIsSlowed && playerDistToTrap <= 4f)
        {
            if (playerDistToTrap < 3f && insideRewardZone)
                AddReward(((3f - playerDistToTrap) / 3f) * 0.25f);

            Vector3 trapToPlayer = (playerPos - nearestTrapToPlayer).normalized;
            Vector3 trapToAgent = (agentPos - nearestTrapToPlayer).normalized;
            float blockingAlignment = Vector3.Dot(trapToPlayer, trapToAgent);

            if (blockingAlignment > 0.3f && distToPlayer > 1.5f && distToPlayer < 4f && insideRewardZone)
                AddReward(blockingAlignment * 0.25f);

            if (distToPlayer > 1.5f && distToPlayer < 3f && insideRewardZone)
                AddReward(0.15f);

            if (movementDelta < 0.05f && distToPlayer < 3f && playerDistToTrap < 3f && insideRewardZone)
                AddReward(0.025f);

            if (distToPlayer > 4f)
                AddReward(-0.02f);
        }

        // === HOLD MODE ===
        if (playerIsSlowed && distToPlayer < 5f)
        {
            holdTimer += Time.fixedDeltaTime;

            if (distToPlayer < 4f && insideRewardZone)
                AddReward(0.004f);

            Vector3 trapDir = (nearestTrapToPlayer - playerPos).normalized;
            Vector3 agentDir = (agentPos - playerPos).normalized;
            float holdAlignment = Vector3.Dot(agentDir, trapDir);

            if (holdAlignment > 0.2f && insideRewardZone)
                AddReward(0.01f);

            if (holdTimer >= HOLD_DURATION && !holdCompleted)
            {
                holdCompleted = true;
                float holdReward = 10f + (playerTrapCount * 3f);
                if (insideRewardZone)
                    AddReward(holdReward);
                holdTimer = -999f;
                Debug.Log($"[Trapper] HOLD SUCCESS {HOLD_DURATION}s +{holdReward}");
            }
        }
        else
        {
            holdTimer = 0f;
            holdCompleted = false;
        }

        if (!insideRewardZone)
            AddReward(-0.03f);

        if (isSlowed && !playerIsSlowed)
            AddReward(-0.05f);

        // === MOVEMENT ===
        int forward = actions.DiscreteActions[0];
        int rotate = actions.DiscreteActions[1];

        if (rotate == 1)
            transform.Rotate(Vector3.up, -rotationSpeed * Time.fixedDeltaTime);
        else if (rotate == 2)
            transform.Rotate(Vector3.up, rotationSpeed * Time.fixedDeltaTime);

        float currentSpeed = moveSpeed * slowMultiplier;
        Vector3 moveDir = Vector3.zero;

        if (forward == 1) moveDir = transform.forward;
        else if (forward == 2) moveDir = -transform.forward;

        if (moveDir.magnitude > 0.1f)
        {
            Vector3 nextPos = rb.position + moveDir * currentSpeed * Time.fixedDeltaTime;
            nextPos.y = rb.position.y;
            rb.MovePosition(nextPos);
        }

        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
    }

    void OnCollisionEnter(Collision collision)
    {
        if (collision.transform.root == dummyPlayer)
        {
            var playerSlowable = dummyPlayer.GetComponent<ISlowable>();

            if (playerSlowable != null && !playerSlowable.IsSlowed())
            {
                playerSlowable.ApplySlow(0.15f, HOLD_DURATION + 2f);
                if (insideRewardZone) AddReward(2f);
                Debug.Log("[Trapper] Contact slow applied");
            }
            else
            {
                if (insideRewardZone) AddReward(5f);
                Debug.Log("[Trapper] Assist hold");
            }
        }
    }
    // Add to TrapperAgent_obs
    public void ForceRemoveSlow()
    {
        if (slowCoroutine != null) { StopCoroutine(slowCoroutine); slowCoroutine = null; }
        slowMultiplier = 1f;
        isSlowed = false;
    }
    public void OnDummyEscaped()
    {
        SetReward(-1.0f);
        Debug.Log("[Trapper] Dummy escaped → penalty applied");
    }

    public override void Heuristic(in ActionBuffers actionsOut)
    {
        var da = actionsOut.DiscreteActions;
        da[0] = 0; da[1] = 0;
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

    public bool IsSlowed() => isSlowed;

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
                Gizmos.color = new Color(1f, 0f, 0f, 0.8f);
                Gizmos.DrawWireSphere(pos, 0.7f);
                Gizmos.color = new Color(1f, 0.5f, 0f, 0.5f);
                Gizmos.DrawWireSphere(pos, 1.0f);
                Gizmos.color = new Color(1f, 1f, 0f, 0.2f);
                Gizmos.DrawWireSphere(pos, 1.5f);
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
        }

        Gizmos.color = isSlowed ? Color.red : Color.white;
        Gizmos.DrawWireSphere(transform.position, 0.6f);
    }
}