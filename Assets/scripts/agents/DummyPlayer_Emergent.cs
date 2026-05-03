using UnityEngine;
using UnityEngine.AI;
using System.Collections;
using System.Collections.Generic;

/// <summary>
/// Hard-difficulty dummy — designed for 3v1.
///
/// Key difficulty upgrades over the basic version:
///   • Tracks ALL threats simultaneously — scores escape directions against
///     every agent, not just the closest one
///   • Escape scoring uses the WORST-CASE threat (min path length across all)
///     so it doesn't get flanked by running from one agent into another
///   • Larger threat/panic radii — reacts much earlier
///   • Faster base speeds + more aggressive sprint usage
///   • Retargets more frequently when threatened
///   • Lookahead scales with speed so it doesn't overshoot tight turns
///   • Sin-wave weave always active — never walks a straight polygon line
///   • Oscillation buster with a longer forced breakout
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public class DummyPlayer_Emergent : MonoBehaviour, ISlowable
{
    public Transform[] allPoints;
    public Transform   exitPoint;
    public Transform[] threats;

    [Header("Speeds")]
    public float roamSpeed   = 4.5f;   // faster baseline
    public float dodgeSpeed  = 7.5f;
    public float sprintSpeed = 10f;    // noticeably faster than agents

    [Header("Threat Detection")]
    public float threatRadius     = 9f;   // reacts from further away
    public float panicRadius      = 5f;   // bigger panic zone
    public float retargetInterval = 0.2f; // retargets faster

    [Header("Path Weave")]
    public float weaveAmplitude = 1.2f;
    public float weaveFrequency = 0.7f;

    [Header("Evasion")]
    public float physicsBlend        = 0.6f;
    public float backupThreshold     = 3f;    // backs away earlier
    public float backupForce         = 7f;
    public float strafeForce         = 5f;
    public float strafeChangeInterval = 0.7f;

    // ── Private ───────────────────────────────────────────────────────────────
    NavMeshAgent    agent;
    List<Transform> currentPath  = new List<Transform>();
    int             currentIndex = 0;

    float retargetTimer;
    float strafeTimer;
    float strafeSign = 1f;
    float weaveTime  = 0f;

    bool  isSlowed       = false;
    float slowMultiplier = 1f;
    Coroutine slowCoroutine;

    // Sprint — spams sprints more aggressively
    float sprintTimer         = 0f;
    float sprintDuration      = 2f;    // longer sprint bursts
    float sprintCooldown      = 2f;    // shorter cooldown
    float sprintCooldownTimer = 0f;
    bool  isSprinting         = false;

    // Anti-oscillation
    Vector3        lastMoveDir      = Vector3.zero;
    int            sameDirCount     = 0;
    Queue<Vector3> positionHistory  = new Queue<Vector3>();
    float          posSampleTimer   = 0f;
    const float    POS_INTERVAL     = 0.35f;
    const int      POS_MEMORY       = 12;
    const float    OSC_THRESH       = 1.0f;  // tighter — detects stalls sooner
    Vector3        breakDir         = Vector3.zero;
    float          breakTimer       = 0f;
    const float    BREAK_DUR        = 1.8f;  // longer forced breakout

    // ─────────────────────────────────────────────────────────────────────────
    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        agent.angularSpeed   = 999f;   // near-instant turning
        agent.acceleration   = 30f;    // snappier acceleration
        agent.autoBraking    = false;
        agent.updateRotation = true;
        agent.updateUpAxis   = false;
    }

    void Start() => ResetDummy();

    // ── Public API ────────────────────────────────────────────────────────────
    public void ResetDummy()
    {
        ForceRemoveSlow();
        GeneratePath();
        currentIndex        = 0;
        retargetTimer       = 0f;
        strafeTimer         = 0f;
        strafeSign          = Random.value > 0.5f ? 1f : -1f;
        weaveTime           = Random.Range(0f, 100f);
        sprintTimer         = 0f;
        sprintCooldownTimer = 0f;
        isSprinting         = false;
        positionHistory.Clear();
        breakTimer          = 0f;
        lastMoveDir         = Vector3.zero;
        sameDirCount        = 0;
        agent.Warp(GetRandomNavmeshPoint());
    }

    public void ForceRemoveSlow()
    {
        if (slowCoroutine != null) { StopCoroutine(slowCoroutine); slowCoroutine = null; }
        slowMultiplier = 1f;
        isSlowed       = false;
        agent.speed    = roamSpeed;
    }

    // ─────────────────────────────────────────────────────────────────────────
    void GeneratePath()
    {
        currentPath.Clear();
        var pool = new List<Transform>(allPoints);
        for (int i = 0; i < pool.Count; i++)
        {
            int j = Random.Range(i, pool.Count);
            (pool[i], pool[j]) = (pool[j], pool[i]);
        }
        int count = Random.Range(4, Mathf.Min(7, pool.Count + 1));
        for (int i = 0; i < count; i++) currentPath.Add(pool[i]);
    }

    void NotifyEpisodeEnd()
    {
        EpisodeManager.Instance?.ReportPlayerExit();
    }

    // ─────────────────────────────────────────────────────────────────────────
    void Update()
    {
        retargetTimer       -= Time.deltaTime;
        sprintCooldownTimer -= Time.deltaTime;
        breakTimer          -= Time.deltaTime;
        strafeTimer         -= Time.deltaTime;
        weaveTime           += Time.deltaTime;

        if (sprintTimer > 0f)
        {
            sprintTimer -= Time.deltaTime;
            if (sprintTimer <= 0f) { isSprinting = false; sprintCooldownTimer = sprintCooldown; }
        }

        // Position history
        posSampleTimer -= Time.deltaTime;
        if (posSampleTimer <= 0f)
        {
            posSampleTimer = POS_INTERVAL;
            positionHistory.Enqueue(transform.position);
            if (positionHistory.Count > POS_MEMORY) positionHistory.Dequeue();
        }

        // ── Exit ──────────────────────────────────────────────────────────
        if (currentIndex >= currentPath.Count)
        {
            if (Vector3.Distance(transform.position, exitPoint.position) < 1.5f)
            { NotifyEpisodeEnd(); return; }
            agent.speed = roamSpeed * slowMultiplier;
            SetDestination(exitPoint.position);
            return;
        }

        // ── Waypoint advance ──────────────────────────────────────────────
        if (Vector3.Distance(transform.position, currentPath[currentIndex].position) < 1.2f)
        { currentIndex++; return; }

        Vector3 goal   = currentPath[currentIndex].position;
        Vector3 toGoal = (goal - transform.position).normalized;

        // ── Threat state — evaluated against ALL threats ──────────────────
        // closestNav = shortest nav-path distance to any threat
        // This is used for speed/mode selection.
        float closestNav = GetClosestThreatNavDist();
        bool  threatened = closestNav < threatRadius;
        bool  panic      = closestNav < panicRadius;

        // Sprint trigger — fire early and often
        if (threatened && !isSprinting && sprintCooldownTimer <= 0f)
        { isSprinting = true; sprintTimer = sprintDuration; }

        // ── Oscillation buster ────────────────────────────────────────────
        if (positionHistory.Count >= POS_MEMORY && breakTimer <= 0f)
        {
            Vector3 c = Vector3.zero;
            foreach (var p in positionHistory) c += p;
            c /= positionHistory.Count;
            float spread = 0f;
            foreach (var p in positionHistory) spread += Vector3.Distance(p, c);
            spread /= positionHistory.Count;
            if (spread < OSC_THRESH)
            {
                breakDir   = GetBreakoutDir();
                breakTimer = BREAK_DUR;
                positionHistory.Clear();
            }
        }

        // ── Primary direction ─────────────────────────────────────────────
        Vector3 navDir;

        if (breakTimer > 0f)
        {
            agent.speed = sprintSpeed * slowMultiplier;
            navDir      = breakDir;
        }
        else if (panic)
        {
            agent.speed = sprintSpeed * slowMultiplier;
            // In panic: pure best-escape direction, ignore goal entirely
            navDir = BestEscapeDirection();
        }
        else if (threatened)
        {
            agent.speed = (isSprinting ? sprintSpeed : dodgeSpeed) * slowMultiplier;
            // Blend escape with goal — but escape dominates heavily
            navDir = (BestEscapeDirection() * 0.75f + toGoal * 0.25f).normalized;
        }
        else
        {
            agent.speed = (isSprinting ? dodgeSpeed : roamSpeed) * slowMultiplier;
            navDir      = toGoal;
        }

        // Flip guard
        if (Vector3.Dot(navDir, lastMoveDir) < -0.75f) sameDirCount++;
        else sameDirCount = Mathf.Max(0, sameDirCount - 1);
        lastMoveDir = navDir;
        if (sameDirCount > 3) // flip guard fires quicker
        {
            Vector3 perp = Vector3.Cross(Vector3.up, navDir);
            navDir       = (navDir * 0.3f + perp * (Random.value > 0.5f ? 1f : -1f) * 0.7f).normalized;
            sameDirCount = 0;
        }

        // ── Evasion nudge ─────────────────────────────────────────────────
        Vector3 evasion  = ComputeEvasion(threatened, panic);
        Vector3 combined = Vector3.Lerp(navDir, (navDir + evasion).normalized, physicsBlend);
        combined.y = 0f;
        if (combined.sqrMagnitude < 0.001f) combined = navDir;
        combined.Normalize();

        // ── Lookahead + weave ─────────────────────────────────────────────
        // Lookahead scales with speed so fast movement still navigates corners
        float   speedNorm = agent.speed / sprintSpeed;
        float   lookAhead = Mathf.Lerp(2f, 5f, speedNorm);
        Vector3 target    = transform.position + combined * lookAhead;

        // Weave — always on, reduced amplitude when threatened (evasion takes over)
        float amp     = threatened ? weaveAmplitude * 0.4f : weaveAmplitude;
        Vector3 lat   = Vector3.Cross(Vector3.up, combined).normalized;
        target       += lat * (Mathf.Sin(weaveTime * weaveFrequency * Mathf.PI * 2f) * amp);

        // ── Destination ───────────────────────────────────────────────────
        if (retargetTimer <= 0f)
        {
            // Retarget much faster when threatened
            retargetTimer = panic      ? retargetInterval * 0.3f :
                            threatened ? retargetInterval * 0.6f :
                                         retargetInterval;
            SetDestination(target);
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // BEST ESCAPE DIRECTION
    // Scores 16 candidate directions (double the original 8) against ALL threats.
    // The score for each direction is the MINIMUM path distance to any threat
    // across all threats — this prevents running from one agent into another.
    // ─────────────────────────────────────────────────────────────────────────
    Vector3 BestEscapeDirection()
    {
        Vector3 bestDir   = lastMoveDir;
        float   bestScore = float.MinValue;

        for (int i = 0; i < 16; i++)
        {
            Vector3 dir       = Quaternion.Euler(0, i * 22.5f, 0) * Vector3.forward;
            Vector3 samplePos = transform.position + dir * 4f;
            if (!NavMesh.SamplePosition(samplePos, out NavMeshHit hit, 4f, NavMesh.AllAreas)) continue;

            // Worst-case threat distance from this candidate point
            float minThreatDist = float.MaxValue;
            foreach (var t in threats)
            {
                if (!t) continue;
                var path = new NavMeshPath();
                if (NavMesh.CalculatePath(hit.position, t.position, NavMesh.AllAreas, path)
                    && path.corners.Length > 1)
                {
                    float len = 0f;
                    for (int j = 0; j < path.corners.Length - 1; j++)
                        len += Vector3.Distance(path.corners[j], path.corners[j + 1]);
                    if (len < minThreatDist) minThreatDist = len;
                }
                else
                {
                    // Threat can't path here = maximally safe, but don't set infinity
                    // so other threats still contribute
                    minThreatDist = Mathf.Min(minThreatDist, threatRadius * 3f);
                }
            }

            float score = minThreatDist == float.MaxValue ? 50f : minThreatDist;

            // Weak goal bias — still wants to reach waypoints eventually
            if (currentIndex < currentPath.Count)
                score -= Vector3.Distance(hit.position, currentPath[currentIndex].position) * 0.15f;

            // Don't reverse sharply
            if (Vector3.Dot(dir, lastMoveDir) < -0.6f) score -= 4f;

            if (score > bestScore) { bestScore = score; bestDir = (hit.position - transform.position).normalized; }
        }

        return bestDir;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // EVASION — backup + strafe relative to ALL close threats
    // ─────────────────────────────────────────────────────────────────────────
    Vector3 ComputeEvasion(bool threatened, bool panic)
    {
        float   w       = threatened ? 0f : 0.15f;
        Vector3 evasion = new Vector3(Random.Range(-w, w), 0f, Random.Range(-w, w));

        if (!threatened && !panic) return evasion;

        if (strafeTimer <= 0f)
        {
            strafeSign  = Random.value > 0.5f ? 1f : -1f;
            strafeTimer = strafeChangeInterval + Random.Range(-0.15f, 0.15f);
        }

        foreach (var t in threats)
        {
            if (!t) continue;
            Vector3 toThreat = t.position - transform.position;
            float   dist     = toThreat.magnitude;
            if (dist > threatRadius) continue;

            Vector3 away = (-toThreat).normalized; away.y = 0f;

            if (dist < backupThreshold)
                evasion += away * backupForce * (1f - dist / backupThreshold);

            Vector3 strafe      = Vector3.Cross(Vector3.up, away) * strafeSign;
            float   sf          = Mathf.Clamp01((threatRadius - dist) / threatRadius);
            evasion += strafe * strafeForce * sf;
        }

        return evasion.sqrMagnitude > 0.001f ? evasion.normalized : evasion;
    }

    // ── Helpers ───────────────────────────────────────────────────────────────
    float GetClosestThreatNavDist()
    {
        float closest = float.MaxValue;
        foreach (var t in threats)
        {
            if (!t) continue;
            var path = new NavMeshPath();
            if (agent.CalculatePath(t.position, path) && path.corners.Length > 1)
            {
                float len = 0f;
                for (int i = 0; i < path.corners.Length - 1; i++)
                    len += Vector3.Distance(path.corners[i], path.corners[i + 1]);
                if (len < closest) closest = len;
            }
        }
        return closest;
    }

    Vector3 GetBreakoutDir()
    {
        for (int i = 0; i < 12; i++)
        {
            Vector3 dir = Quaternion.Euler(0, Random.Range(0f, 360f), 0) * Vector3.forward;
            if (NavMesh.SamplePosition(transform.position + dir * 5f, out NavMeshHit hit, 5f, NavMesh.AllAreas))
                return (hit.position - transform.position).normalized;
        }
        return Vector3.Cross(Vector3.up,
            lastMoveDir == Vector3.zero ? Vector3.forward : lastMoveDir).normalized;
    }

    void SetDestination(Vector3 target)
    {
        if (NavMesh.SamplePosition(target, out NavMeshHit hit, 5f, NavMesh.AllAreas))
            agent.SetDestination(hit.position);
    }

    Vector3 GetRandomNavmeshPoint()
    {
        Vector3 r = transform.position + Random.insideUnitSphere * 5f;
        r.y = transform.position.y;
        return NavMesh.SamplePosition(r, out NavMeshHit hit, 5f, NavMesh.AllAreas)
            ? hit.position : transform.position;
    }

    // ── ISlowable ─────────────────────────────────────────────────────────────
    public void ApplySlow(float multiplier, float duration)
    {
        if (slowCoroutine != null) StopCoroutine(slowCoroutine);
        agent.velocity *= multiplier;
        slowCoroutine = StartCoroutine(SlowRoutine(multiplier, duration));
    }

    IEnumerator SlowRoutine(float multiplier, float duration)
    {
        isSlowed = true; slowMultiplier = multiplier;
        yield return new WaitForSeconds(duration);
        slowMultiplier = 1f; agent.speed = roamSpeed; isSlowed = false; slowCoroutine = null;
    }

    public bool IsSlowed() => isSlowed;

    public Vector3 GetCurrentTarget()
        => currentIndex < currentPath.Count ? currentPath[currentIndex].position : exitPoint.position;
}