using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class Phase1Dummy_Ambusher : MonoBehaviour
{
    [Header("References")]
    public Transform ambusher;

    [Header("Movement")]
    public float roamSpeed = 3f;
    public float fleeSpeed = 6f;
    public float maxSpeed = 7f;

    [Header("Perception")]
    public float awarenessRadius = 4f;
    public float panicRadius = 2f;

    [Header("Arena Bounds")]
    public float arenaLimit = 4.5f;

    private Rigidbody rb;
    private Vector3 roamDirection;
    private float roamTimer;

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
        if (!ambusher) return;

        float dist = Vector3.Distance(transform.localPosition, ambusher.localPosition);
        Vector3 moveDir = Vector3.zero;

        // 🔴 PANIC FLEE
        if (dist < panicRadius)
        {
            moveDir = (transform.localPosition - ambusher.localPosition).normalized;
        }
        // 🟡 SOFT EVADE
        else if (dist < awarenessRadius)
        {
            Vector3 away = (transform.localPosition - ambusher.localPosition).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, away);
            if (Random.value < 0.5f) side *= -1f;

            moveDir = (away * 0.7f + side * 0.5f).normalized;
        }
        // 🟢 RANDOM ROAM
        else
        {
            roamTimer -= Time.fixedDeltaTime;

            if (roamTimer <= 0f)
                PickNewRoamDirection();

            moveDir = roamDirection;
        }

        // Apply movement
        rb.AddForce(moveDir * roamSpeed, ForceMode.VelocityChange);
        rb.linearVelocity = Vector3.ClampMagnitude(rb.linearVelocity, maxSpeed);

        ClampToArena();
    }

    void PickNewRoamDirection()
    {
        roamDirection = Random.insideUnitSphere;
        roamDirection.y = 0f;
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
}