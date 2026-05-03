using UnityEngine;
using Unity.MLAgents;

public class EpisodeManager : MonoBehaviour
{
    public static EpisodeManager Instance { get; private set; }

    [Header("Agents")]
    public ChaserAgent_obs chaser;
    public AmbusherAgent_obs ambusher;
    public TrapperAgent_obs trapper;
    public DummyPlayer_Emergent1 dummy;

    [Header("Settings")]
    public float maxEpisodeTime = 180f;

    private float episodeTimer;
    private bool episodeEnded;

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    void OnEnable() => episodeEnded = false;

    public void ResetTimer()
    {
        episodeTimer = 0f;
        episodeEnded = false;
    }

    void FixedUpdate()
    {
        if (episodeEnded) return;
        episodeTimer += Time.fixedDeltaTime;
        if (episodeTimer >= maxEpisodeTime)
            EndAll(EndReason.Timeout);
    }

    public void ReportTagged()     => EndAll(EndReason.Tagged);
    public void ReportPlayerExit() => EndAll(EndReason.PlayerExit);

    public enum EndReason { Tagged, PlayerExit, Timeout }

    public void EndAll(EndReason reason)
    {
        if (episodeEnded) return;
        episodeEnded = true;

        // Clear ALL slow effects before anything else
        dummy?.ForceRemoveSlow();
        chaser?.ForceRemoveSlow();
        ambusher?.ForceRemoveSlow();
        trapper?.ForceRemoveSlow();

        switch (reason)
        {
            case EndReason.Tagged:
                chaser?.SetReward(1.5f);
                ambusher?.SetReward(1.5f);
                trapper?.AddReward(0.5f);
                break;
            case EndReason.PlayerExit:
                chaser?.SetReward(-1f);
                ambusher?.SetReward(-1f);
                trapper?.SetReward(-1f);
                break;
            case EndReason.Timeout:
                chaser?.AddReward(-0.5f);
                ambusher?.AddReward(-0.5f);
                trapper?.AddReward(-0.5f);
                break;
        }

        chaser?.EndEpisode();
        ambusher?.EndEpisode();
        trapper?.EndEpisode();
    }
}