using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Sensors;
using Unity.MLAgents.Actuators;

[RequireComponent(typeof(Rigidbody))]
public class ChaserAgent : Agent
{
    // ===== LEVEL 3: AREA EXPLORATION =====
    Vector3 searchAnchor;
    float anchorTimer;

    public float anchorResetTime = 2.5f;
    public float explorationRadius = 4.5f;

    // ===== LEVEL 2: LAST-SEEN MEMORY =====
    Vector3 lastSeenPosition;
    float lastSeenTimer;
    public float lastSeenMemoryDuration = 3.0f;   // seconds

    public Transform target;
    public float moveSpeed = 3f;
    public float maxSpeed = 5f;
    
    [Header("Phase 2 Full Layout Bounds")]
    public Vector2 xBounds = new Vector2(-18f, 18f);
    public Vector2 zBounds = new Vector2(-8f, 8f);
    Vector3 lastPosition;
    float idleTimer;

    
    private Rigidbody rb;
    private DummyPlayer dummyScript;  // Reference to dummy script

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        SpawnRandomly();
        
        // Get reference to dummy script
        if (target != null)
        {
            dummyScript = target.GetComponent<DummyPlayer>();
        }
    }

    public override void Initialize()
    {
        rb = GetComponent<Rigidbody>();
        
        // Get reference to dummy script
        if (target != null)
        {
            dummyScript = target.GetComponent<DummyPlayer>();
        }
    }

    public override void OnEpisodeBegin()
    {
        lastSeenTimer = 0f;
        lastSeenPosition = transform.localPosition;

        lastPosition = transform.localPosition;
        idleTimer = 0f;

        searchAnchor = transform.localPosition;
        anchorTimer = 0f;


        SpawnRandomly();
        
        if (target != null)
        {
            target.localPosition = new Vector3(
                Random.Range(xBounds.x, xBounds.y),
                0.8f,
                Random.Range(zBounds.x, zBounds.y)
            );
            
            // Reset dummy's spawn
            if (dummyScript != null)
            {
                dummyScript.ResetDummy();
            }
        }

        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
    }
    
    void SpawnRandomly()
    {
        transform.localPosition = new Vector3(
            Random.Range(xBounds.x, xBounds.y),
            0.5f,
            Random.Range(zBounds.x, zBounds.y)
        );
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            SetReward(1.0f);
            EndEpisode();
        }
    }

    public override void CollectObservations(VectorSensor sensor)
    {
        Vector3 toTarget = target.localPosition - transform.localPosition;
        
        float phase1Range = 8f;
        float phase2XRange = 36f;
        float phase2ZRange = 16f;
        
        Vector3 normalizedObs = new Vector3(
            toTarget.x * (phase1Range / phase2XRange),
            toTarget.y,
            toTarget.z * (phase1Range / phase2ZRange)
        );
        
        sensor.AddObservation(normalizedObs);
        sensor.AddObservation(rb.linearVelocity);
    }
    

    public override void OnActionReceived(ActionBuffers actions)
    {
        if (Physics.Raycast(transform.position, Vector3.down, 1.1f))
        {
            int forward = actions.DiscreteActions[0];
            int rotate = actions.DiscreteActions[1];

            Vector3 dir = Vector3.zero;
            if (forward == 1) dir = transform.forward;
            else if (forward == 2) dir = -transform.forward;

            rb.AddForce(dir * moveSpeed, ForceMode.VelocityChange);
            rb.linearVelocity = Vector3.ClampMagnitude(rb.linearVelocity, maxSpeed);

            if (rotate == 1) transform.Rotate(Vector3.up, -2f);
            else if (rotate == 2) transform.Rotate(Vector3.up, 2f);
        }
        
        float moved = Vector3.Distance(transform.localPosition, lastPosition);
        lastPosition = transform.localPosition;

        if (moved < 0.05f)
        {
            idleTimer += Time.deltaTime;
        }
        else
        {
            idleTimer = 0f;
        }

        // 🔥 LEVEL 1 SEARCH PRESSURE
        if (idleTimer > 1.2f)
        {
            AddReward(-0.002f);   // small but persistent
        }

        // 🔍 LEVEL 2: SEARCH AFTER LOSS
        if (lastSeenTimer > 0f)
        {
            float distToLastSeen =
                Vector3.Distance(transform.localPosition, lastSeenPosition);

            // reward moving toward last-seen area
            if (distToLastSeen < 3.0f)
            {
                AddReward(0.002f);
            }
        }
        // 🧭 LEVEL 3: EXPLORATION PRESSURE
        anchorTimer += Time.deltaTime;

        if (anchorTimer > anchorResetTime)
        {
            searchAnchor = transform.localPosition;
            anchorTimer = 0f;
        }

        float distFromAnchor =
            Vector3.Distance(transform.localPosition, searchAnchor);

        // reward expanding search area
        if (distFromAnchor > explorationRadius)
        {
            AddReward(0.002f);
        }
        else
        {
            AddReward(-0.0015f); // lingering penalty
        }




        Vector3 pos = transform.localPosition;
        if (pos.x < xBounds.x || pos.x > xBounds.y || 
            pos.z < zBounds.x || pos.z > zBounds.y)
        {
            SetReward(-1.0f);
            EndEpisode();
            return;
        }

        float dist = Vector3.Distance(transform.localPosition, target.localPosition);
        AddReward(-0.001f);

        if (dist < 1.5f)
        {
            SetReward(1.0f);
            EndEpisode();
        }
        // 👁️ LEVEL 2: UPDATE LAST SEEN WHEN TARGET IS NEAR
        if (dist < 4.0f)   // “saw recently” distance
        {
            lastSeenPosition = target.localPosition;
            lastSeenTimer = lastSeenMemoryDuration;
        }
        else
        {
            lastSeenTimer -= Time.deltaTime;
        }

    }

    // Called by DummyPlayer when it escapes
    public void OnDummyEscaped()
    {
        SetReward(-1.0f);  // Big penalty for letting dummy escape
        EndEpisode();
    }

    public override void Heuristic(in ActionBuffers actionsOut)
    {
        var discreteActionsOut = actionsOut.DiscreteActions;
        discreteActionsOut[0] = 0;
        discreteActionsOut[1] = 0;

        if (Input.GetKey(KeyCode.W)) discreteActionsOut[0] = 1;
        if (Input.GetKey(KeyCode.S)) discreteActionsOut[0] = 2;

        if (Input.GetKey(KeyCode.A)) discreteActionsOut[1] = 1;
        if (Input.GetKey(KeyCode.D)) discreteActionsOut[1] = 2;
    }
}