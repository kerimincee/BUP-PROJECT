using System;
using UnityEngine;

/// <summary>Records actual vehicle contact without changing the existing vehicle controller.</summary>
public sealed class DrivingScenarioCollisionProbe : MonoBehaviour
{
    public Action<Collision> Contact;
    void OnCollisionEnter(Collision collision)
    {
        foreach (var point in collision.contacts)
            if (Mathf.Abs(point.normal.y) < 0.65f) { Contact?.Invoke(collision); break; }
    }
}
