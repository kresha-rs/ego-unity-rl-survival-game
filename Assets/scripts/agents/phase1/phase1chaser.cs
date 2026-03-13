using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Sensors;
using Unity.MLAgents.Actuators;

[RequireComponent(typeof(Rigidbody))]
public class pahse1chaser : Agent
{
    public Transform target;
    public float moveSpeed = 3f;
    public float maxSpeed = 5f;
    private Rigidbody rb;

    void Start()
    {
        float margin = 1.5f;
        float spawnX = Random.Range(-4f + margin, 4f - margin);
        float spawnZ = Random.Range(-4f + margin, 4f - margin);
        transform.localPosition = new Vector3(spawnX, 0.5f, spawnZ);

        rb = GetComponent<Rigidbody>();
    }

    public override void Initialize()
    {
        rb = GetComponent<Rigidbody>();
    }

    public override void OnEpisodeBegin()
    {
        float margin = 1.5f;

        transform.localPosition = new Vector3(Random.Range(-4f + margin, 4f - margin), 0.5f, Random.Range(-4f + margin, 4f - margin));
        target.localPosition = new Vector3(Random.Range(-4f + margin, 4f - margin), 0.5f, Random.Range(-4f + margin, 4f - margin));

        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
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
        sensor.AddObservation(target.localPosition - transform.localPosition);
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

        float dist = Vector3.Distance(transform.localPosition, target.localPosition);
        AddReward(-0.001f);

        if (dist < 1.5f)
        {
            SetReward(1.0f);
            EndEpisode();
        }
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