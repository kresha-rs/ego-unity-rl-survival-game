using UnityEngine;
using UnityEngine.AI;
using System.Collections;


[RequireComponent(typeof(NavMeshAgent))]
public class DummyPlayer_Trapper : MonoBehaviour, ISlowable
{
    public Transform trapper;
    public Transform exitPoint;
    public float exitPriorityDistance = 7f;
    public Transform trapZone; // assign your trap room center
    public float trapAttractStrength = 0.6f;
    public float pressureStrength = 1.2f;
    

    public Transform hallwayArea;
    public float hallwayInfluenceRadius = 8f;
    [Range(0f,1f)]
    public float teaseStrength = 0.4f; 

    public float roamSpeed = 3.5f;
    public float fleeSpeed = 5.2f;
    public float fleeRadius = 3.6f;

    public float retargetInterval = 0.4f;
    public float polygonEscapeRadius = 6f;
    public float exitReachDistance = 1.5f;


    NavMeshAgent agent;
    float retargetTimer;
    float noPressureTimer = 0f;
    bool isSlowed = false;
    float slowMultiplier = 1f;
    Coroutine slowCoroutine;

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();

        agent.speed = roamSpeed;
        agent.angularSpeed = 720f;
        agent.acceleration = 20f;
        agent.autoBraking = false;
        agent.updateRotation = true;
        agent.updateUpAxis = false; // important for your flat floor
    }

    void OnReachExit()
    {
        if (trapper != null)
        {
            var trapperAgent =
                trapper.GetComponent<TrapperAgent>();

            if (trapperAgent != null)
                trapperAgent.OnDummyEscaped();
        }

        ResetDummy();
    }


    void Update()
    {
        if (!trapper || !exitPoint) return;

        retargetTimer -= Time.deltaTime;

        float distToTrapper = float.MaxValue;

        NavMeshPath trapperPath = new NavMeshPath();

        if (agent.CalculatePath(trapper.position, trapperPath) && trapperPath.corners.Length > 1)
        {
            float pathLength = 0f;

            for (int i = 0; i < trapperPath.corners.Length - 1; i++)
            {
                pathLength += Vector3.Distance(
                    trapperPath.corners[i],
                    trapperPath.corners[i + 1]
                );
            }

            distToTrapper = pathLength;
        }
        if (distToTrapper > 6f)
            noPressureTimer += Time.deltaTime;
        else
            noPressureTimer = 0f;
        float distToHall =
            hallwayArea != null ?
            Vector3.Distance(transform.position, hallwayArea.position) :
            999f;

        bool insideHall =
            hallwayArea != null &&
            distToHall < hallwayInfluenceRadius;

        // -------------------------------------------------
        // TRUE NAVMESH PATH TOWARD EXIT
        // -------------------------------------------------
        // 🧠 FORCE EXIT if agent is lazy
        if (noPressureTimer > 12f)
        {
            agent.speed = roamSpeed * 1.2f;

            SetDestination(exitPoint.position);
            return;
        }
        Vector3 pathDir = Vector3.zero;

        NavMeshPath path = new NavMeshPath();

        if (agent.CalculatePath(exitPoint.position, path) && path.corners.Length > 1)
            pathDir = (path.corners[1] - transform.position).normalized;
        else
            pathDir = (exitPoint.position - transform.position).normalized;

        Vector3 toTrapper = (trapper.position - transform.position).normalized;
        Vector3 awayFromTrapper = -toTrapper;

        // dynamic fear factor (closer = more avoidance)
        float fear =
            Mathf.Clamp01(1f - (distToTrapper / (fleeRadius * 2f)));

        // -------------------------------------------------
        // 1️⃣ CLOSE → STRUGGLE (NOT RUN, NOT FIGHT)
        // -------------------------------------------------
        float distToTrap = trapZone != null
        ? Vector3.Distance(transform.position, trapZone.position)
        : 999f;
        if (!isSlowed && distToTrapper < fleeRadius)
        {
            agent.speed = fleeSpeed * slowMultiplier;

            if (retargetTimer <= 0f)
            {
                retargetTimer = retargetInterval;

                Vector3 pressureDir = (transform.position - trapper.position).normalized;

                // toTrap FIRST
                Vector3 toTrap = Vector3.zero;

                if (trapZone != null)
                {
                    Vector3 rawToTrap = (trapZone.position - transform.position).normalized;

                    float alignment = Vector3.Dot(pressureDir, rawToTrap);
                    float gatedAttraction = Mathf.Clamp01(alignment);

                    toTrap = rawToTrap * gatedAttraction;
                }

                // lateral SAFE
                Vector3 lateral;

                if (toTrap != Vector3.zero)
                    lateral = Vector3.Cross(Vector3.up, toTrap).normalized;
                else
                    lateral = Vector3.Cross(Vector3.up, pressureDir).normalized;

                float pressureMagnitude =
                    Mathf.Clamp01(1f - (distToTrapper / (fleeRadius * 1.5f)));

                Vector3 move =
                    (pressureDir * pressureStrength * pressureMagnitude) +
                    (lateral * 0.2f) +
                    (toTrap * trapAttractStrength * pressureMagnitude);

                move.Normalize();

                SetDestination(transform.position + move * 3f);
            }
        }
        // -------------------------------------------------
        // 2️⃣ INSIDE HALLWAY → GET CORNERED (TEACH HERDING)
        // -------------------------------------------------
        else if (insideHall)
        {
            agent.speed = roamSpeed * slowMultiplier;

            if (retargetTimer <= 0f)
            {
                retargetTimer = retargetInterval;

                Vector3 pressureDir = (transform.position - trapper.position).normalized;

                Vector3 toTrap = Vector3.zero;

                if (trapZone != null)
                {
                    Vector3 rawToTrap = (trapZone.position - transform.position).normalized;

                    // only care about trap IF being pushed toward it
                    float alignment = Vector3.Dot(pressureDir, rawToTrap);

                    float gatedAttraction = Mathf.Clamp01(alignment); // 0 if opposite, 1 if aligned

                    toTrap = rawToTrap * gatedAttraction;
                }
                // if agent too close → FALL INTO TRAP (teaching moment)
                if (distToTrapper < 2.2f)
                {
                    SetDestination(trapZone.position);
                    return;
                }
                Vector3 lateral;

                if (toTrap != Vector3.zero)
                    lateral = Vector3.Cross(Vector3.up, toTrap).normalized;
                else
                    lateral = Vector3.Cross(Vector3.up, pressureDir).normalized;
                float pressureMagnitude =
                Mathf.Clamp01(1f - (distToTrapper / (fleeRadius * 1.5f)));
                // 🧠 stay near trap deliberately
                Vector3 toTrapCenter = (trapZone.position - transform.position).normalized;

                // small circular motion near trap
                Vector3 orbit = Vector3.Cross(Vector3.up, toTrapCenter);

                Vector3 move =
                    (toTrapCenter * 0.4f) +
                    (orbit * 0.6f * Mathf.Sin(Time.time * 2f));
                move.Normalize();

                SetDestination(transform.position + move * 3f);
            }
        }

        // -------------------------------------------------
        // 3️⃣ OUTSIDE → LURE BUT NOT SUICIDAL
        // -------------------------------------------------

    
        else
        {
            agent.speed = roamSpeed * slowMultiplier;

            if (retargetTimer <= 0f)
            {
                retargetTimer = retargetInterval;

                Vector3 toHall =
                    hallwayArea != null
                    ? (hallwayArea.position - transform.position).normalized
                    : pathDir;

                Vector3 pressureDir =
                    (transform.position - trapper.position).normalized;

                Vector3 edgeOffset = Vector3.Cross(Vector3.up, toHall);

                // hover side to side at entrance
                Vector3 move =
                    (toHall * 0.6f) +
                    (edgeOffset * Mathf.Sin(Time.time * 2f) * 0.4f);

                move.Normalize();

                SetDestination(transform.position + move * 3.5f);
            }
        }

        // -------------------------------------------------
        // EXIT (DELAYED SUCCESS = TEACHING)
        // -------------------------------------------------
        float distToExit = Vector3.Distance(transform.position, exitPoint.position);

        if (distToExit < 3f)
        {
            // become slow → catchable
            agent.speed = roamSpeed * 0.6f;
        }
        if (distToTrapper > exitPriorityDistance &&
            distToExit < exitReachDistance)
        {
            OnReachExit();
        }
    }

    void SetDestination(Vector3 target)
    {
        if (NavMesh.SamplePosition(target, out NavMeshHit hit, 5f, NavMesh.AllAreas))
            agent.SetDestination(hit.position);
    }

    public void ResetDummy()
    {
        if (agent == null) return;

        Vector3 random =
            transform.position +
            Random.insideUnitSphere * polygonEscapeRadius;

        random.y = transform.position.y;

        if (NavMesh.SamplePosition(random, out NavMeshHit hit, polygonEscapeRadius, NavMesh.AllAreas))
        {
            agent.Warp(hit.position);
        }

        retargetTimer = Random.Range(0.1f, retargetInterval);
    }


    Vector3 SampleDifferentPolygon(float radius)
    {
        for (int i = 0; i < 12; i++)
        {
            Vector3 random =
                transform.position +
                Random.insideUnitSphere * radius;

            random.y = transform.position.y;

            if (NavMesh.SamplePosition(random, out NavMeshHit hit, radius, NavMesh.AllAreas))
                return hit.position;
        }

        return transform.position;
    }

    public void ApplySlow(float multiplier, float duration)
    {
        if (slowCoroutine != null)
            StopCoroutine(slowCoroutine);

        slowCoroutine = StartCoroutine(SlowRoutine(multiplier, duration));
    }

    IEnumerator SlowRoutine(float multiplier, float duration)
    {
        isSlowed = true;
        slowMultiplier = multiplier;

        yield return new WaitForSeconds(duration);

        slowMultiplier = 1f;
        isSlowed = false;
    }

    public bool IsSlowed()
    {
        return isSlowed;
    }
}
