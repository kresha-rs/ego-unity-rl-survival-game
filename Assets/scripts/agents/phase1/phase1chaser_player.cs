using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class Phase1Dummy_Chaser : MonoBehaviour
{
    public Transform chaser;

    public float roamSpeed = 3.5f;
    public float evadeSpeed = 5.5f;
    public float panicSpeed = 7.5f;

    public float awarenessRadius = 6f;
    public float panicRadius = 2f;

    public float arenaLimit = 4.5f;

    private Rigidbody rb;
    private Vector3 currentDirection;
    private float directionTimer;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        ResetDummy();
    }

    public void ResetDummy()
    {
        transform.position = new Vector3(
            Random.Range(-3f, 3f),
            0.5f,
            Random.Range(-3f, 3f)
        );

        PickNewRoamDirection();
    }

    void FixedUpdate()
    {
        if (!chaser) return;

        Vector3 myPos = transform.position;
        Vector3 chaserPos = chaser.position;

        float dist = Vector3.Distance(myPos, chaserPos);

        Vector3 moveDir;

        if (dist < panicRadius)
        {
            moveDir = (myPos - chaserPos).normalized;
            Move(moveDir, panicSpeed);
        }
        else if (dist < awarenessRadius)
        {
            Vector3 away = (myPos - chaserPos).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, away);
            if (Random.value < 0.5f) side *= -1f;

            moveDir = (away * 0.8f + side * 0.6f).normalized;
            Move(moveDir, evadeSpeed);
        }
        else
        {
            directionTimer -= Time.fixedDeltaTime;

            if (directionTimer <= 0f)
                PickNewRoamDirection();

            Move(currentDirection, roamSpeed);
        }

        ClampToArena();
    }

    void Move(Vector3 dir, float speed)
    {
        Vector3 newPos = rb.position + dir * speed * Time.fixedDeltaTime;
        newPos.y = rb.position.y; // keep flat
        rb.MovePosition(newPos);
    }

    void PickNewRoamDirection()
    {
        currentDirection = Random.insideUnitSphere;
        currentDirection.y = 0f;
        currentDirection.Normalize();
        directionTimer = Random.Range(1.5f, 3f);
    }

    void ClampToArena()
    {
        Vector3 pos = rb.position;

        pos.x = Mathf.Clamp(pos.x, -arenaLimit, arenaLimit);
        pos.z = Mathf.Clamp(pos.z, -arenaLimit, arenaLimit);

        rb.position = pos;
    }
}