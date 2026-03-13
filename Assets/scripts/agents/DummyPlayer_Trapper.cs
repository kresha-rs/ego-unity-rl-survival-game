using UnityEngine;
using UnityEngine.AI;
using System.Collections;

[RequireComponent(typeof(NavMeshAgent))]
public class DummyPlayer_Trapper : MonoBehaviour, ISlowable
{
    public Transform trapper;
    public Transform exitPoint;
    public float exitPriorityDistance = 7f;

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

        float distToTrapper =
            Vector3.Distance(transform.position, trapper.position);
        float distToHall =
        hallwayArea != null ?
        Vector3.Distance(transform.position, hallwayArea.position) :
        999f;

        bool insideHall =
            hallwayArea != null &&
            distToHall < hallwayInfluenceRadius;


        // PRIORITY 1: Close threat (soft dodge, not full escape)
        if (!isSlowed && distToTrapper < fleeRadius)
        {
            agent.speed = fleeSpeed * slowMultiplier;

            if (retargetTimer <= 0f)
            {
                retargetTimer = retargetInterval;

                Vector3 away = (transform.position - trapper.position).normalized;
                Vector3 toExit = (exitPoint.position - transform.position).normalized;

                // Instead of pure flee, blend survival + strategic pressure
                Vector3 blended =
                    Vector3.Lerp(away, toExit, teaseStrength);

                Vector3 lateral =
                    Vector3.Cross(Vector3.up, blended) *
                    (Random.value > 0.5f ? 1f : -1f);

                Vector3 target =
                    transform.position +
                    blended * 4f +
                    lateral * 1.2f;

                SetDestination(target);
            }
        }

        // PRIORITY 2: Inside hallway → approach exit but not rush
        else if (insideHall)
        {
            agent.speed = roamSpeed * slowMultiplier;

            if (retargetTimer <= 0f)
            {
                retargetTimer = retargetInterval;

                Vector3 toExit =
                    (exitPoint.position - transform.position).normalized;

                Vector3 slightWander =
                    Random.insideUnitSphere * 2f;

                slightWander.y = 0;

                Vector3 target =
                    transform.position +
                    toExit * 3f +
                    slightWander * teaseStrength;

                SetDestination(target);
            }
        }
        // PRIORITY 3: Outside hallway → drift toward hallway
        else
        {
            agent.speed = roamSpeed * slowMultiplier;

            if (retargetTimer <= 0f)
            {
                retargetTimer = retargetInterval;

                if (hallwayArea != null)
                {
                    Vector3 towardHall =
                        (hallwayArea.position - transform.position).normalized;

                    Vector3 target =
                        transform.position +
                        towardHall * 4f +
                        Random.insideUnitSphere * 2f;

                    target.y = transform.position.y;

                    SetDestination(target);
                }
                else
                {
                    SetDestination(
                        SampleDifferentPolygon(polygonEscapeRadius));
                }
            }
        }
        // EXIT SUCCESS CHECK
        if (exitPoint != null &&Vector3.Distance(transform.position, exitPoint.position) < exitReachDistance)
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
