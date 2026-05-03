using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class Phase1Dummy_Trapper : MonoBehaviour, ISlowable
{
    public Transform trapper;
    public Vector3[] trapPositions;   // assign from trapper
    public float trapAvoidRadius = 1.2f;

    [Header("Movement")]
    public float roamSpeed = 3.5f;
    public float fleeSpeed = 6f;
    public float maxSpeed = 7f;

    [Header("Perception")]
    public float awarenessRadius = 4f;
    public float panicRadius = 2f;

    [Header("Arena")]
    public float arenaLimit = 4.5f;

    private Rigidbody rb;
    private Vector3 roamDirection;
    private float roamTimer;

    private bool isSlowed = false;
    private float slowMultiplier = 1f;
    private Coroutine slowCoroutine;

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        ResetDummy();
    }

    public void ResetDummy()
    {
        transform.localPosition = new Vector3(
            Random.Range(-3f, 3f),
            0.5f,
            Random.Range(-3f, 3f)
        );

        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        PickNewRoamDirection();
    }

    void FixedUpdate()
    {
        if (!trapper) return;

        float dist = Vector3.Distance(transform.localPosition, trapper.localPosition);
        Vector3 moveDir;

        // 🔴 Panic
        if (dist < panicRadius)
        {
            moveDir = (transform.localPosition - trapper.localPosition).normalized;
        }
        // 🟡 Evade
        else if (dist < awarenessRadius)
        {
            Vector3 away = (transform.localPosition - trapper.localPosition).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, away);
            if (Random.value < 0.5f) side *= -1f;

            moveDir = (away * 0.7f + side * 0.5f).normalized;
        }
        // 🟢 Roam
        else
        {
            roamTimer -= Time.fixedDeltaTime;
            if (roamTimer <= 0f)
                PickNewRoamDirection();

            moveDir = roamDirection;
        }

        // 🔵 Trap avoidance (simple)
        if (trapPositions != null)
        {
            foreach (var trap in trapPositions)
            {
                float d = Vector3.Distance(transform.localPosition, trap);
                if (d < trapAvoidRadius)
                {
                    Vector3 awayFromTrap = (transform.localPosition - trap).normalized;
                    moveDir += awayFromTrap * 1.5f;
                }
            }
        }

        float speed = dist < awarenessRadius ? fleeSpeed : roamSpeed;

        rb.AddForce(moveDir.normalized * speed * slowMultiplier, ForceMode.VelocityChange);
        rb.linearVelocity = Vector3.ClampMagnitude(rb.linearVelocity, maxSpeed);

        ClampToArena();
    }

    void PickNewRoamDirection()
    {
        roamDirection = Random.insideUnitSphere;
        roamDirection.y = 0;
        roamDirection.Normalize();
        roamTimer = Random.Range(1f, 2.5f);
    }

    void ClampToArena()
    {
        Vector3 pos = transform.localPosition;
        pos.x = Mathf.Clamp(pos.x, -arenaLimit, arenaLimit);
        pos.z = Mathf.Clamp(pos.z, -arenaLimit, arenaLimit);
        transform.localPosition = pos;
    }

    // Slow system kept (for future phases)
    public void ApplySlow(float multiplier, float duration)
    {
        if (slowCoroutine != null)
            StopCoroutine(slowCoroutine);

        slowCoroutine = StartCoroutine(SlowRoutine(multiplier, duration));
    }

    System.Collections.IEnumerator SlowRoutine(float multiplier, float duration)
    {
        isSlowed = true;
        slowMultiplier = multiplier;
        yield return new WaitForSeconds(duration);
        isSlowed = false;
        slowMultiplier = 1f;
    }

    public bool IsSlowed() => isSlowed;
}