using UnityEngine;
using System.Collections;
using System.Collections.Generic;

public class Trap : MonoBehaviour
{
    [Header("Trap Settings")]
    public float slowDuration = 2.5f;
    public float slowMultiplier = 0.3f;

    [Header("Visual Feedback")]
    public Color normalColor = Color.yellow;
    public Color activatedColor = Color.red;

    private Renderer trapRenderer;
    private bool isActive = true;
    private float checkRadius;

    private HashSet<ISlowable> alreadySlowed = new HashSet<ISlowable>();

    void Start()
    {
        trapRenderer = GetComponent<Renderer>();
        if (trapRenderer != null)
            trapRenderer.material.color = normalColor;

        var col = GetComponent<Collider>();
        checkRadius = col != null ? col.bounds.extents.magnitude : 0.75f;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!isActive) return;
        TrySlowObject(other.transform.root);
    }

    void FixedUpdate()
    {
        if (!isActive) return;

        Collider[] hits = Physics.OverlapSphere(transform.position, checkRadius);
        foreach (var hit in hits)
        {
            if (hit.transform == transform) continue;
            TrySlowObject(hit.transform.root);
        }
    }

    void TrySlowObject(Transform root)
    {
        var slowable = root.GetComponentInChildren<ISlowable>();
        if (slowable == null) return;
        if (alreadySlowed.Contains(slowable)) return;

        alreadySlowed.Add(slowable);
        slowable.ApplySlow(slowMultiplier, slowDuration);
        StartCoroutine(TrapActivationVisual());
    }

    private IEnumerator TrapActivationVisual()
    {
        isActive = false;
        alreadySlowed.Clear();

        if (trapRenderer != null)
            trapRenderer.material.color = activatedColor;

        yield return new WaitForSeconds(slowDuration);

        if (trapRenderer != null)
            trapRenderer.material.color = normalColor;

        isActive = true;
    }

    public void ResetTrap()
    {
        StopAllCoroutines();
        isActive = true;
        alreadySlowed.Clear();
        if (trapRenderer != null)
            trapRenderer.material.color = normalColor;
    }
}