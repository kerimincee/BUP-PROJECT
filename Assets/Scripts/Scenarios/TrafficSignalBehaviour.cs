/// <summary>Per-driver reaction to a light. Horns never change traffic priority or scoring.</summary>
public sealed class TrafficSignalBehaviour
{
    public readonly float ReactionDelay, HornDelay;
    public readonly bool Impatient;
    int waitingSignal;
    float greenAt = -1f;
    bool hornDecided;
    public bool HoldForReaction { get; private set; }

    public TrafficSignalBehaviour(float reactionDelay, float hornDelay, bool impatient)
    { ReactionDelay = reactionDelay; HornDelay = hornDelay; Impatient = impatient; }

    public bool Tick(int signalId, bool green, bool stopped, bool vehicleAhead, bool pedestrianAhead, float now)
    {
        HoldForReaction = false;
        if (signalId == 0) { Reset(); return false; }
        if (!green)
        {
            if (stopped) { waitingSignal = signalId; greenAt = -1f; hornDecided = false; }
            return false;
        }
        if (waitingSignal != signalId) { Reset(); return false; }
        if (greenAt < 0f) greenAt = now;
        float elapsed = now - greenAt;
        HoldForReaction = stopped && elapsed < ReactionDelay;
        if (hornDecided || elapsed < HornDelay) return false;
        // Only a short early-green window; no repeated honking in long queues.
        if (!stopped || elapsed > 3f) { hornDecided = true; return false; }
        if (!vehicleAhead || pedestrianAhead) return false;
        hornDecided = true;
        return Impatient;
    }
    public void Reset() { waitingSignal = 0; greenAt = -1f; hornDecided = false; HoldForReaction = false; }
}
