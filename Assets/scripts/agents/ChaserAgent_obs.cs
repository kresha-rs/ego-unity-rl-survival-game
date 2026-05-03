using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Sensors;
using Unity.MLAgents.Actuators;

[RequireComponent(typeof(Rigidbody))]
public class ChaserAgent_obs : Agent, ISlowable
{
    private bool isSlowed = false;
    private float slowMultiplier = 1f;
    private Coroutine slowCoroutine;
    // ===== LEVEL 3: AREA EXPLORATION =====

    public float anchorResetTime = 2.5f;

    public Transform target;
    public float moveSpeed = 3f;
    public float maxSpeed = 5f;
    
    [Header("Phase 2 Full Layout Bounds")]
    public Vector2 xBounds = new Vector2(-18f, 18f);
    public Vector2 zBounds = new Vector2(-8f, 8f);
    Vector3 lastPosition;

    private Rigidbody rb;
    private DummyPlayer_Emergent1 dummyScript;

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        SpawnRandomly();
        
        if (target != null)
            dummyScript = target.GetComponent<DummyPlayer_Emergent1>();
    }

    public override void Initialize()
    {
        rb = GetComponent<Rigidbody>();
        
        if (target != null)
            dummyScript = target.GetComponent<DummyPlayer_Emergent1>();
    }

    public override void OnEpisodeBegin()
    {
        ForceRemoveSlow();
        lastPosition = transform.localPosition;
        EpisodeManager.Instance?.ResetTimer();

        SpawnRandomly();
            
            if (dummyScript != null)
                dummyScript.ResetDummy();
        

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
            rb.AddForce(dir * moveSpeed * slowMultiplier, ForceMode.VelocityChange);

            // ← THIS is the fix: cap velocity to slowed max speed
            rb.linearVelocity = Vector3.ClampMagnitude(rb.linearVelocity, maxSpeed * slowMultiplier);

            if (rotate == 1) transform.Rotate(Vector3.up, -2f);
            else if (rotate == 2) transform.Rotate(Vector3.up, 2f);
        }
        
        float moved = Vector3.Distance(transform.localPosition, lastPosition);
        lastPosition = transform.localPosition;

        Vector3 pos = transform.localPosition;
        if (pos.x < xBounds.x || pos.x > xBounds.y || 
        pos.z < zBounds.x || pos.z > zBounds.y)
        {
            AddReward(-1f);
            Vector3 clamped = transform.localPosition;
            clamped.x = Mathf.Clamp(clamped.x, xBounds.x + 0.5f, xBounds.y - 0.5f);
            clamped.z = Mathf.Clamp(clamped.z, zBounds.x + 0.5f, zBounds.y - 0.5f);
            transform.localPosition = clamped;
            rb.linearVelocity = Vector3.zero;
            return;
        }

        float dist = Vector3.Distance(transform.localPosition, target.localPosition);
        // Tagging via distance
        float distToTarget = Vector3.Distance(transform.position, target.position);
        if (distToTarget < 1.2f)
        {
            EpisodeManager.Instance?.ReportTagged();
            return;
        }
        // base pressure
        AddReward(-0.001f);

        // direction learning (CRITICAL)
        AddReward(-dist * 0.001f);
    }
    // Add to ChaserAgent_obs
    public void ForceRemoveSlow()
    {
        if (slowCoroutine != null) { StopCoroutine(slowCoroutine); slowCoroutine = null; }
        slowMultiplier = 1f;
        isSlowed = false;
        // Kill velocity bleed-over too
        if (rb != null) rb.linearVelocity = Vector3.zero;
    }
    public void OnDummyEscaped()
    {
        // Handled by EpisodeManager.ReportPlayerExit() from DummyPlayer_Emergent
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

    public void ApplySlow(float multiplier, float duration)
    {
        if (slowCoroutine != null) StopCoroutine(slowCoroutine);
        rb.linearVelocity *= multiplier;
        slowCoroutine = StartCoroutine(SlowEffect(multiplier, duration));
        Debug.Log($"[Chaser] ApplySlow called! multiplier={multiplier}"); // add this
    }

    public bool IsSlowed() => isSlowed;

    private System.Collections.IEnumerator SlowEffect(float multiplier, float duration)
    {
        isSlowed = true;
        slowMultiplier = multiplier;
        yield return new WaitForSeconds(duration);
        isSlowed = false;
        slowMultiplier = 1f;
        slowCoroutine = null;
    }
}