using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Sensors;
using Unity.MLAgents.Actuators;

[RequireComponent(typeof(Rigidbody))]
public class AmbusherAgent_obs : Agent, ISlowable
{
    [Header("Room Bounds")]
    public Vector2 xBounds = new Vector2(-18f, 18f);
    public Vector2 zBounds = new Vector2(-8f, 8f);
    private bool isSlowed = false;
    private float slowMultiplier = 1f;
    private Coroutine slowCoroutine;

    [Header("References")]
    public Transform dummyPlayer;

    [Header("Movement Settings")]
    public float creepSpeed = 1.2f;
    public float strikeSpeed = 8f;
    public float maxSpeed = 12f;

    // ✅ CORE IDENTITY (RESTORED)
    float energy;
    float maxEnergy = 100f;

    bool isStriking = false;
    float timeStill = 0f;

    float stalkDistance = 4f;
    float strikeDistance = 2.5f;
    float minEnergyToStrike = 20f;

    private Rigidbody rb;
    private float episodeTimer = 0f;

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        rb.constraints = RigidbodyConstraints.FreezeRotation | RigidbodyConstraints.FreezePositionY;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
    }
    public void ForceRemoveSlow()
    {
        if (slowCoroutine != null) { StopCoroutine(slowCoroutine); slowCoroutine = null; }
        slowMultiplier = 1f;
        isSlowed = false;
        if (rb != null) rb.linearVelocity = Vector3.zero;
    }
    public override void OnEpisodeBegin()
    {
        ForceRemoveSlow(); 
        episodeTimer = 0f;
        energy = maxEnergy;
        isStriking = false;
        timeStill = 0f;

        transform.localPosition = new Vector3(
            Random.Range(-3f, 3f),
            0.5f,
            Random.Range(-3f, 3f)
        );

        if (dummyPlayer != null)
        {
            Vector3 playerPos;
            int attempts = 0;
            do {
                playerPos = new Vector3(
                    Random.Range(-3f, 3f),
                    0.5f,
                    Random.Range(-3f, 3f)
                );
                attempts++;
                if (attempts > 10) break;
            } while (Vector3.Distance(transform.localPosition, playerPos) < 2.5f);

            var dummy = dummyPlayer.GetComponent<DummyPlayer_Emergent1>();
            if (dummy != null)
            {
                dummy.ResetDummy();
            }
        }

        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
    }

    public override void CollectObservations(VectorSensor sensor)
    {
        Vector3 toPlayer = dummyPlayer.localPosition - transform.localPosition;

        sensor.AddObservation(toPlayer.normalized);
        sensor.AddObservation(toPlayer.magnitude);
        sensor.AddObservation(rb.linearVelocity.magnitude);

        // ✅ CRITICAL (restored identity)
        sensor.AddObservation(energy / maxEnergy);
        sensor.AddObservation(isStriking ? 1f : 0f);
        sensor.AddObservation(Mathf.Clamp01(timeStill / 10f));

        float dot = Vector3.Dot(transform.forward, toPlayer.normalized);
        sensor.AddObservation(dot);
    }

    public override void OnActionReceived(ActionBuffers actions)
    {
        episodeTimer += Time.deltaTime;

        float dist = Vector3.Distance(transform.localPosition, dummyPlayer.localPosition);
        float speed = rb.linearVelocity.magnitude;

        // === BOUNDS ===
        Vector3 pos = transform.localPosition;
        if (pos.x < xBounds.x || pos.x > xBounds.y ||
            pos.z < zBounds.x || pos.z > zBounds.y)
        {
            SetReward(-1.0f);
            EndEpisode();  // just Ambusher resets
            return;
        }

        // === ENERGY SYSTEM (SIMPLIFIED BUT ESSENTIAL) ===
        if (speed < 0.2f)
        {
            energy -= 0.02f * Time.deltaTime;
            timeStill += Time.deltaTime;
        }
        else
        {
            energy -= 0.5f * Time.deltaTime;
            timeStill = 0f;
        }

        // Energy depleted — Ambusher only, don't end everyone:
        if (energy <= 0f)
        {
            AddReward(-5f);
            EndEpisode();  // just this agent resets, others continue
            return;
        }

        // === BASE PRESSURE ===
        AddReward(-0.001f);

        // === DIRECTION LEARNING (reduced dominance) ===
        AddReward(-dist * 0.001f);

        // === STRIKE LOGIC (CORE IDENTITY) ===
        if (!isStriking && dist < strikeDistance && energy > minEnergyToStrike)
        {
            isStriking = true;
            AddReward(1.5f); // timing reward
        }

        if (isStriking && dist > strikeDistance + 1.5f)
        {
            isStriking = false;
        }

        // === MOVEMENT ===
        int forward = actions.DiscreteActions[0];
        int rotate = actions.DiscreteActions[1];

        float moveSpeed = creepSpeed * slowMultiplier;

        if (isStriking)
        {
            float energyFactor = Mathf.Clamp01(energy / maxEnergy);
            moveSpeed = strikeSpeed * Mathf.Lerp(0.5f, 1f, energyFactor) * slowMultiplier;
        }

        Vector3 moveDir = Vector3.zero;
        if (forward == 1) moveDir = transform.forward;
        else if (forward == 2) moveDir = -transform.forward;

        if (moveDir.magnitude > 0.1f)
        {
            Vector3 nextPos = rb.position + moveDir.normalized * moveSpeed * Time.fixedDeltaTime;

            nextPos.x = Mathf.Clamp(nextPos.x, xBounds.x, xBounds.y);
            nextPos.z = Mathf.Clamp(nextPos.z, zBounds.x, zBounds.y);

            rb.MovePosition(nextPos);
        }

        if (rotate == 1) transform.Rotate(Vector3.up, -6f);
        else if (rotate == 2) transform.Rotate(Vector3.up, 6f);
        
        // === SUCCESS ===
        if (dist < 1.2f)
        {
            EpisodeManager.Instance?.ReportTagged();
            return;
        }
    }




    public override void Heuristic(in ActionBuffers actionsOut)
    {
        var da = actionsOut.DiscreteActions;
        da[0] = 0;
        da[1] = 0;

        if (Input.GetKey(KeyCode.W)) da[0] = 1;
        if (Input.GetKey(KeyCode.S)) da[0] = 2;
        if (Input.GetKey(KeyCode.A)) da[1] = 1;
        if (Input.GetKey(KeyCode.D)) da[1] = 2;
    }
    public void ApplySlow(float multiplier, float duration)
    {
        if (slowCoroutine != null) StopCoroutine(slowCoroutine);

        // 🔥 ADD THIS LINE
        rb.linearVelocity *= multiplier;

        slowCoroutine = StartCoroutine(SlowEffect(multiplier, duration));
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