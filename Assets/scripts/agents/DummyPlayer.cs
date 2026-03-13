using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(CapsuleCollider))]
public class DummyPlayer : MonoBehaviour
{
    [Header("Exit")]
    public Transform exitPoint;
    public float exitReachDistance = 1.5f;
    [Header("Lure Tuning")]
    public float lureRadius = 7f;          // sweet spot distance
    public float lureStrafeStrength = 2.5f;
    public float confidentSpeedMultiplier = 0.85f;


    [Header("World Bounds")]
    public Vector2 xBounds = new Vector2(-18f, 18f);
    public Vector2 zBounds = new Vector2(-8f, 8f);

    [Header("Speeds")]
    public float roamSpeed = 4.5f;
    public float evadeSpeed = 7f;
    public float panicSpeed = 9f;

    [Header("Perception")]
    public float detectRadius = 12f;
    public float panicRadius = 2f;

    [Header("Exploration")]
    public float retargetInterval = 0.45f;
    public float polygonEscapeRadius = 6f;

    public bool IsExitBaiting { get; private set; }

    NavMeshAgent agent;
    Transform chaser;

    float retargetTimer;
    float exitTimer;
    float exitCooldownTimer;
    float timeSinceLastThreat;

    Vector3 lastPosition;
    float stuckTimer;

    enum State { Roam, ExitBait, Evade, Panic }
    State state;

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        agent.autoBraking = false;
        agent.angularSpeed = 720f;
        agent.acceleration = 24f;
        agent.stoppingDistance = 0.15f;
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;

        GetComponent<CapsuleCollider>().isTrigger = true;

        GameObject chaserObj = GameObject.FindWithTag("Chaser");
        if (chaserObj) chaser = chaserObj.transform;
    }

    public void ResetDummy()
    {
        WarpToRandomNavMesh();

        retargetTimer = Random.Range(0.2f, retargetInterval);
        exitCooldownTimer = Random.Range(3f, 8f);
        stuckTimer = 0f;
        lastPosition = transform.position;

        SetState(State.Roam);
        PickRoamTarget(true);
    }

    void Update()
    {
        float dist = chaser
            ? Vector3.Distance(transform.position, chaser.position)
            : Mathf.Infinity;
            // --- LURE SPEED MODULATION ---
            if (dist > detectRadius)
                agent.speed = roamSpeed * confidentSpeedMultiplier; // relaxed
            if (dist < detectRadius)
                timeSinceLastThreat = 0f;
            else
                timeSinceLastThreat += Time.deltaTime;



        retargetTimer -= Time.deltaTime;
        exitCooldownTimer -= Time.deltaTime;

        // -------- STATE --------
        if (dist < panicRadius)
            SetState(State.Panic);
        else if (dist < detectRadius)
            SetState(State.Evade);
        else if (exitCooldownTimer <= 0f)
            SetState(State.ExitBait);
        else
            SetState(State.Roam);

        switch (state)
        {
            case State.Roam:
                agent.speed = (dist > detectRadius)
                    ? roamSpeed * confidentSpeedMultiplier
                    : roamSpeed;

                // FORCE LEAVING SAFE ROOMS
                if (timeSinceLastThreat > 3.5f)
                {
                    ForceDestination(SampleDifferentPolygon(polygonEscapeRadius * 1.4f));
                    timeSinceLastThreat = 0f;
                }
                else if (ShouldRetarget())
                {
                    PickRoamTarget(false);
                }
                break;



            case State.ExitBait:
                agent.speed = roamSpeed * 0.95f; // confident but not sprinting
                exitTimer -= Time.deltaTime;

                // only panic VERY close to exit
                if (dist < panicRadius * 0.8f)
                {
                    SetState(State.Panic);
                    break;
                }

                if (exitTimer <= 0f)
                {
                    exitCooldownTimer = 6f;
                    SetState(State.Roam);
                }
                else if (ShouldRetarget())
                {
                    ForceDestination(GetExitApproachPoint());
                }
                break;


            case State.Evade:
                agent.speed = evadeSpeed;
                if (ShouldRetarget()) Evade();
                break;

            case State.Panic:
                agent.speed = panicSpeed;
                if (ShouldRetarget()) PanicFlee();
                break;
        }

        HandleStuck();

        if (exitPoint &&
            Vector3.Distance(transform.position, GetExitApproachPoint()) < exitReachDistance)
        {
            OnReachExit();
        }
    }

    // ================= CORE BEHAVIOUR =================

    void PickRoamTarget(bool force)
    {
        ResetRetarget();
        Vector3 target = SampleDifferentPolygon(polygonEscapeRadius);
        ForceDestination(target);
    }

    void Evade()
    {
        Vector3 toChaser = (chaser.position - transform.position).normalized;
        Vector3 away = -toChaser;

        float dist = Vector3.Distance(transform.position, chaser.position);

        // PROVOCATION ZONE (main change)
        if (dist > panicRadius && dist < lureRadius)
        {
            Vector3 lateral = Vector3.Cross(Vector3.up, toChaser).normalized;
            if (Random.value < 0.5f) lateral *= -1f;

            // notice: NOT purely away
            ForceDestination(
                transform.position +
                lateral * lureStrafeStrength +
                toChaser * 0.8f   // <-- THIS invites chase
            );
            return;
        }

        // only run when clearly threatened
        ForceDestination(transform.position + away * 5f);
    }



    void PanicFlee()
    {
        Vector3 away = (transform.position - chaser.position).normalized;
        ForceDestination(transform.position + away * 9f);
    }

    // ================= STUCK HANDLING =================

    void HandleStuck()
    {
        float moved = Vector3.Distance(transform.position, lastPosition);
        lastPosition = transform.position;

        if (moved < 0.01f && agent.hasPath)
            stuckTimer += Time.deltaTime;
        else
            stuckTimer = 0f;

        if (stuckTimer > 0.6f)
        {
            // 🔥 HARD ESCAPE
            ForceDestination(SampleDifferentPolygon(polygonEscapeRadius * 1.5f));
            stuckTimer = 0f;
        }
    }

    // ================= NAVMESH TOOLS =================

    void ForceDestination(Vector3 worldTarget)
    {
        if (NavMesh.SamplePosition(worldTarget, out NavMeshHit hit, 6f, NavMesh.AllAreas))
            agent.SetDestination(hit.position);
    }

    Vector3 SampleDifferentPolygon(float radius)
    {
        for (int i = 0; i < 12; i++)
        {
            Vector3 random = new Vector3(
                Random.Range(xBounds.x, xBounds.y),
                0f,
                Random.Range(zBounds.x, zBounds.y)
            );

            if (!NavMesh.SamplePosition(random, out NavMeshHit hit, radius, NavMesh.AllAreas))
                continue;

            if (agent.path.corners.Length == 0 ||
                Vector3.Distance(hit.position, transform.position) > 2f)
                return hit.position;
        }

        return transform.position + Random.insideUnitSphere * 4f;
    }

    void WarpToRandomNavMesh()
    {
        Vector3 random = new Vector3(
            Random.Range(xBounds.x, xBounds.y),
            0f,
            Random.Range(zBounds.x, zBounds.y)
        );

        if (NavMesh.SamplePosition(random, out NavMeshHit hit, 6f, NavMesh.AllAreas))
        {
            agent.enabled = false;
            transform.position = hit.position;
            agent.enabled = true;
        }
    }

    Vector3 GetExitApproachPoint()
    {
        Vector3 dir = (exitPoint.position - transform.position).normalized;
        Vector3 probe = exitPoint.position - dir * 1.2f;

        if (NavMesh.SamplePosition(probe, out NavMeshHit hit, 2f, NavMesh.AllAreas))
            return hit.position;

        return transform.position;
    }

    // ================= STATE =================

    bool ShouldRetarget() => retargetTimer <= 0f;

    void ResetRetarget()
    {
        retargetTimer = retargetInterval * Random.Range(0.7f, 1.3f);
    }

    void SetState(State next)
    {
        if (state == next) return;
        state = next;
        IsExitBaiting = (state == State.ExitBait);
        if (state == State.ExitBait) exitTimer = 2.5f;
    }

    void OnReachExit()
    {
        if (chaser)
        {
            var agentRL = chaser.GetComponent<ChaserAgent>();
            if (agentRL) agentRL.OnDummyEscaped();
        }
        ResetDummy();
    }
}
