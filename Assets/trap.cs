using UnityEngine;
using System.Collections;

public class Trap : MonoBehaviour
{
    [Header("Trap Settings")]
    public float slowDuration = 2.5f;      // Slow for 2.5 seconds
    public float slowMultiplier = 0.3f;    // 30% speed while slowed
    
    [Header("Visual Feedback")]
    public Color normalColor = Color.yellow;
    public Color activatedColor = Color.red;
    
    private Renderer trapRenderer;
    private bool isActive = true;

    void Start()
    {
        trapRenderer = GetComponent<Renderer>();
        if (trapRenderer != null)
        {
            trapRenderer.material.color = normalColor;
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!isActive) return;

        // Check if it's a player or agent
        var slowable = other.GetComponent<ISlowable>();
        if (slowable != null)
        {
            slowable.ApplySlow(slowMultiplier, slowDuration);
            StartCoroutine(TrapActivationVisual());
        }
    }

    private IEnumerator TrapActivationVisual()
    {
        isActive = false;
        
        // Visual feedback
        if (trapRenderer != null)
        {
            trapRenderer.material.color = activatedColor;
        }

        yield return new WaitForSeconds(slowDuration);

        // Reset trap
        if (trapRenderer != null)
        {
            trapRenderer.material.color = normalColor;
        }
        isActive = true;
    }

    // Call this from TrapperAgent when episode resets
    public void ResetTrap()
    {
        StopAllCoroutines();
        isActive = true;
        if (trapRenderer != null)
        {
            trapRenderer.material.color = normalColor;
        }
    }
}

// Interface for anything that can be slowed
public interface ISlowable
{
    void ApplySlow(float multiplier, float duration);
    bool IsSlowed();
}