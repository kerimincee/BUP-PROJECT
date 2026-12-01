using System;

/// <summary>Measures an observed brake/deceleration response, never inventing a time for no response.</summary>
public sealed class HazardReactionMeasurement
{
    public string Status { get; private set; } = "not_triggered";
    public float Seconds { get; private set; } = -1f;
    float start, initialSpeed;
    bool active;
    public void Reset(bool applicable)
    {
        active = false; Seconds = -1f; Status = applicable ? "not_triggered" : "not_required";
    }
    public void Begin(float now, float speedKmh, float brake)
    {
        active = true; start = now; initialSpeed = speedKmh;
        bool prepared = brake > 0.1f || speedKmh < 1f;
        Status = prepared ? "anticipated" : "no_response"; Seconds = prepared ? 0f : -1f;
    }
    public void Observe(float now, float speedKmh, float brake, float decelerationMss, bool contactOrNearMiss)
    {
        if (!active || Seconds >= 0f) return;
        if (brake > 0.1f || (!contactOrNearMiss && (decelerationMss > 1.5f || speedKmh < initialSpeed - 3f)))
        { Seconds = Math.Max(0f, now - start); Status = "measured"; }
    }
}
