using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent))]
public class DummyPlayer_Ambusher : MonoBehaviour
{
    [Header("Baiting")]
    public float baitRadius = 4.2f;
    public float strafeStrength = 2.2f;
    public float baitSpeedMultiplier = 0.9f;

    [Header("Strike Exploit")]
    public float strikeDetectDistance = 2.8f;
    public float strikeExploitDuration = 1.1f;
    public float exploitSpeedMultiplier = 1.25f;

    float strikeExploitTimer;


    [Header("Exit")]
    public Transform exitPoint;
    public float exitReachDistance = 1.3f;
    public float exitAttemptCooldown = 6f;

    float exitCooldownTimer;
    bool tryingExit;

    [Header("References")]
    public Transform ambusher;

    [Header("Speeds")]
    public float roamSpeed = 3f;
    public float fleeSpeed = 6f;

    [Header("Perception")]
    public float awarenessRadius = 3.5f;
    public float fleeRadius = 2.2f;

    [Header("Room Bounds (for sampling)")]
    public Vector2 xBounds = new Vector2(-4.5f, 4.5f);
    public Vector2 zBounds = new Vector2(-4.5f, 4.5f);

    [Header("NavMesh Logic")]
    public float retargetInterval = 0.5f;
    public float polygonEscapeRadius = 4f;

    NavMeshAgent agent;
    float retargetTimer;

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        agent.autoBraking = false;
        agent.angularSpeed = 720f;
        agent.acceleration = 20f;

        ResetDummy();
    }

    void Update()
    {
        if (!ambusher) return;

        float dist = Vector3.Distance(transform.position, ambusher.position);
        // =============================
        // ⚡ STRIKE EXPLOIT WINDOW
        // =============================
        if (dist < strikeDetectDistance && strikeExploitTimer <= 0f)
        {
            strikeExploitTimer = strikeExploitDuration;
        }


        retargetTimer -= Time.deltaTime;
        exitCooldownTimer -= Time.deltaTime;
        // 🏃 STRIKE RECOVERY EXPLOIT
        if (strikeExploitTimer > 0f)
        {
            strikeExploitTimer -= Time.deltaTime;

            agent.speed = fleeSpeed * exploitSpeedMultiplier;
            retargetTimer = retargetInterval * 0.55f;

            Vector3 away = (transform.position - ambusher.position).normalized;
            Vector3 lateral = Vector3.Cross(Vector3.up, away);

            if (Random.value < 0.5f)
                lateral *= -1f;

            Vector3 escapeTarget =
                transform.position +
                away * 3.8f +
                lateral * 2.6f;

            SetDestination(escapeTarget);


            return;
        }


        // =============================
        // 🚨 IMMEDIATE THREAT → FLEE
        // =============================
        if (dist < fleeRadius && strikeExploitTimer <= 0f)
        {
            tryingExit = false;
            agent.speed = fleeSpeed;

            if (retargetTimer <= 0f)
                Flee();

            return;
        }

        // 🎣 BAIT / DRAIN ZONE
        if (dist < baitRadius && dist > fleeRadius)
        {
            tryingExit = false;
            agent.speed = roamSpeed * baitSpeedMultiplier;

            if (retargetTimer <= 0f)
            {
                retargetTimer = retargetInterval * 0.6f;

                Vector3 toAmbusher = (ambusher.position - transform.position).normalized;
                Vector3 lateral = Vector3.Cross(Vector3.up, toAmbusher);

                if (Random.value < 0.5f)
                    lateral *= -1f;

                Vector3 baitTarget =
                    transform.position +
                    lateral * strafeStrength +
                    toAmbusher * 0.6f; // 👈 invites strike but not contact

                SetDestination(baitTarget);
            }

            return;
        }


        // =============================
        // 🚪 EXIT ATTEMPT (SAFE WINDOW)
        // =============================
        if (exitCooldownTimer <= 0f && exitPoint)
        {
            tryingExit = true;
            agent.speed = roamSpeed * 1.05f;

            if (retargetTimer <= 0f)
            {
                retargetTimer = retargetInterval;
                SetDestination(GetExitApproachPoint());
            }

            return;
        }

        // =============================
        // 🚶 NORMAL ROAMING
        // =============================
        tryingExit = false;
        agent.speed = roamSpeed;

        if (retargetTimer <= 0f)
            Roam();
    }

    // =============================
    // BEHAVIOURS
    // =============================

    void Roam()
    {
        retargetTimer = retargetInterval;
        if (Random.value < 0.25f)
        {
            // sometimes move unpredictably (creates trap opportunities)
            SetDestination(
                transform.position +
                Random.insideUnitSphere * 3f);
        }
        else
        {
            SetDestination(SampleDifferentPolygon(polygonEscapeRadius));
        }

    }

    void Flee()
    {
        retargetTimer = retargetInterval * 0.7f;
        Vector3 away = (transform.position - ambusher.position).normalized;
        SetDestination(transform.position + away * 4f);
    }

    // =============================
    // NAVMESH HELPERS
    // =============================

    void SetDestination(Vector3 target)
    {
        if (NavMesh.SamplePosition(target, out NavMeshHit hit, 4f, NavMesh.AllAreas))
            agent.SetDestination(hit.position);
    }

    Vector3 SampleDifferentPolygon(float radius)
    {
        for (int i = 0; i < 10; i++)
        {
            Vector3 random = new Vector3(
                Random.Range(xBounds.x, xBounds.y),
                0f,
                Random.Range(zBounds.x, zBounds.y)
            );

            if (NavMesh.SamplePosition(random, out NavMeshHit hit, radius, NavMesh.AllAreas))
                return hit.position;
        }

        return transform.position;
    }

    Vector3 GetExitApproachPoint()
    {
        if (!exitPoint) return transform.position;

        Vector3 dir = (exitPoint.position - transform.position).normalized;
        Vector3 probe = exitPoint.position - dir * 1.0f;

        if (NavMesh.SamplePosition(probe, out NavMeshHit hit, 2f, NavMesh.AllAreas))
            return hit.position;

        return transform.position;
    }

    // =============================
    // EXIT SUCCESS
    // =============================

    void LateUpdate()
    {
        if (!exitPoint) return;

        if (Vector3.Distance(transform.position, exitPoint.position) < exitReachDistance)
        {
            var ambusherAgent = ambusher.GetComponent<AmbusherAgent>();
            if (ambusherAgent)
                ambusherAgent.AddReward(-2f); // punished for letting prey escape

            ResetDummy();
        }
    }

    // =============================
    // RESET
    // =============================

    void ResetDummy()
    {
        exitCooldownTimer = Random.Range(3f, exitAttemptCooldown);
        retargetTimer = Random.Range(0.1f, retargetInterval);
        tryingExit = false;
    }
}
