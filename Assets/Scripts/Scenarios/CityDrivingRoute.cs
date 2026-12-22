using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Authored clockwise route on MainScene's existing street kit. Distances are metres along the road.</summary>
public sealed class CityDrivingRoute
{
    public sealed class Event
    {
        public int ScenarioId;
        public string Title, Location;
        public Vector3 Center, Forward;
        public float Distance, WalkSpeed, ApproachSpeed, LeadSeconds;
        public bool MarkedCrossing, Occluded, Child;
        public Vector3 Right => Vector3.Cross(Vector3.up, Forward);
    }
    public sealed class Maneuver
    {
        public float Start, End;
        public string Symbol, Instruction;
    }

    public readonly List<Vector3> Points = new List<Vector3>();
    public readonly List<float> Distances = new List<float>();
    public readonly List<Maneuver> Maneuvers = new List<Maneuver>();
    public readonly List<Event> Events = new List<Event>();
    public float Length => Distances[Distances.Count - 1];
    public Vector3 Finish => Points[Points.Count - 1];
    public Vector3 FinishForward => (Points[Points.Count - 1] - Points[Points.Count - 2]).normalized;
    public const int WinterScenarioId = 6;
    public const float FinishHalfWidth = 2.25f;

    // Swept front-bumper crossing avoids missing the line between frames at speed.
    public bool CrossedFinishLine(Vector3 previousFront, Vector3 currentFront)
    {
        Vector3 forward = FinishForward;
        float before = Vector3.Dot(previousFront - Finish, forward);
        float after = Vector3.Dot(currentFront - Finish, forward);
        if (before >= 0f || after < 0f || after <= before) return false;
        Vector3 crossing = Vector3.Lerp(previousFront, currentFront, -before / (after - before));
        float lateral = Mathf.Abs(Vector3.Dot(crossing - Finish, Vector3.Cross(Vector3.up, forward)));
        return lateral <= FinishHalfWidth && Mathf.Abs(crossing.y - Finish.y) < 2.5f;
    }
    public const float LaneOffset = 2.25f;
    public const float SidewalkOffset = 5.65f;
    public const float RoadHeight = 0.08f;

    public static CityDrivingRoute Create(Transform roads)
    {
        var plan = new CityDrivingRoute();
        // The northern and south-western bends have a 51m centreline radius in the existing mesh.
        // The inside (right) lane has a 48.75m radius. Points follow the curve instead of cutting buildings.
        plan.Add(roads, -40f, 124.9f - LaneOffset);
        plan.Add(roads, 69.1f, 124.9f - LaneOffset);
        plan.Arc(roads, 69.1f, 73.9f, 51f - LaneOffset, 90f, 0f, "➡", "Sağ virajı takip edin");
        plan.Add(roads, 120.1f - LaneOffset, -83.58512f);
        plan.Arc(roads, 107.85f, -83.58512f, 10f, 0f, -90f, "➡", "Kavşakta sağa dönün");
        plan.Add(roads, -69.17f, -95.83512f + LaneOffset);
        plan.Arc(roads, -69.17f, -44.83512f, 51f - LaneOffset, -90f, -180f, "➡", "Sağ virajı takip edin");
        plan.Add(roads, -120.17f + LaneOffset, 48f);
        // The north-west road bends into the starting avenue. Finish about 60m past
        // the old marker, on the straight after the bend.
        const float westBendX = -69.1f, westBendZ = 73.9f, westRadius = 51.07f - LaneOffset;
        plan.Add(roads, westBendX - westRadius, westBendZ);
        plan.Arc(roads, westBendX, westBendZ, westRadius, 180f, 90f, "➡", "Sağ virajı takip edin");
        plan.Add(roads, -58.6f, 124.97f - LaneOffset);

        plan.AddEvent(roads, 1, "Koşullara uygun hız", "Üst mahalle caddesi", 25f, 124.9f,
            Vector3.right, 0f, 35f, 0f, true, false, false);
        plan.AddEvent(roads, 3, "Yaya geçidinde yol verme", "Doğu merkez kavşağı", 120f, 11.11000013f,
            Vector3.back, 1.35f, 35f, 4.8f, true, false, false);
        plan.AddEvent(roads, 5, "Telefon bildirimi ve dikkat", "Alt caddenin doğu kesimi", 67f, -95.83512f,
            Vector3.left, 1.5f, 35f, 4.3f, false, false, false);
        plan.AddEvent(roads, 7, "Görüşü kapatan araç", "Alt caddenin batı kesimi", -26f, -95.83512f,
            Vector3.left, 1.4f, 30f, 3.8f, false, true, false);
        plan.AddEvent(roads, 9, "Araçlar arasından çıkan çocuk", "Batı konut caddesi", -120.1f, 30f,
            Vector3.forward, 2.8f, 25f, 3.2f, false, true, true);
        plan.AddEvent(roads, WinterScenarioId, "Gece ve buzlanmada güvenli sürüş", "Batı caddesi · kış etabı",
            -120.17f, 75f, Vector3.forward, 1.35f, 25f, 4f, true, false, false);
        return plan;
    }

    /// <summary>Counter-clockwise traffic in the other lane, with authored outer bend radii.
    /// Does not enter the driver's finish line or offset a polyline across sharp corners.</summary>
    public static CityDrivingRoute CreateOncoming(Transform roads)
    {
        var plan = new CityDrivingRoute();
        plan.Add(roads, -120.17f - LaneOffset, 48f);
        plan.Add(roads, -120.17f - LaneOffset, -44.83512f);
        plan.Arc(roads, -69.17f, -44.83512f, 51f + LaneOffset, 180f, 270f, "", "");
        plan.Add(roads, 107.85f, -95.83512f - LaneOffset);
        plan.Arc(roads, 107.85f, -83.58512f, 14.5f, -90f, 0f, "", "");
        plan.Add(roads, 120.1f + LaneOffset, 73.9f);
        plan.Arc(roads, 69.1f, 73.9f, 51f + LaneOffset, 0f, 90f, "", "");
        plan.Add(roads, -40f, 124.9f + LaneOffset);
        return plan;
    }

    void Add(Transform roads, float x, float z)
    {
        Vector3 point = roads.TransformPoint(new Vector3(x, RoadHeight, z));
        if (Points.Count > 0 && Vector3.Distance(point, Points[Points.Count - 1]) < 0.1f) return;
        float length = Points.Count == 0 ? 0f : Distances[Distances.Count - 1] + Vector3.Distance(Points[Points.Count - 1], point);
        Points.Add(point);
        Distances.Add(length);
    }
    void Arc(Transform roads, float x, float z, float radius, float from, float to, string symbol, string instruction)
    {
        float start = Distances[Distances.Count - 1];
        int steps = Mathf.CeilToInt(Mathf.Abs(to - from) / 5f);
        for (int i = 0; i <= steps; i++)
        {
            float angle = Mathf.Lerp(from, to, i / (float)steps) * Mathf.Deg2Rad;
            Add(roads, x + Mathf.Cos(angle) * radius, z + Mathf.Sin(angle) * radius);
        }
        Maneuvers.Add(new Maneuver { Start = start, End = Distances[Distances.Count - 1], Symbol = symbol, Instruction = instruction });
    }
    void AddEvent(Transform roads, int id, string title, string location, float x, float z, Vector3 forward,
        float walkSpeed, float approachSpeed, float leadSeconds, bool marked, bool occluded, bool child)
    {
        var item = new Event { ScenarioId = id, Title = title, Location = location,
            Center = roads.TransformPoint(new Vector3(x, RoadHeight, z)), Forward = roads.TransformDirection(forward).normalized,
            WalkSpeed = walkSpeed, ApproachSpeed = approachSpeed, LeadSeconds = leadSeconds,
            MarkedCrossing = marked, Occluded = occluded, Child = child };
        float ignored;
        item.Distance = Project(item.Center + item.Right * LaneOffset, 0f, float.MaxValue, out ignored);
        Events.Add(item);
    }

    public float Project(Vector3 position, float minimum, float maximum, out float lateralDistance)
    {
        position.y = 0f;
        lateralDistance = float.MaxValue;
        float progress = minimum;
        for (int i = 1; i < Points.Count; i++)
        {
            if (Distances[i] < minimum || Distances[i - 1] > maximum) continue;
            Vector3 a = Points[i - 1]; a.y = 0f;
            Vector3 b = Points[i]; b.y = 0f;
            Vector3 delta = b - a;
            float t = Mathf.Clamp01(Vector3.Dot(position - a, delta) / delta.sqrMagnitude);
            float candidate = Mathf.Lerp(Distances[i - 1], Distances[i], t);
            if (candidate < minimum || candidate > maximum) continue;
            float distance = Vector3.Distance(position, a + delta * t);
            if (distance < lateralDistance) { lateralDistance = distance; progress = candidate; }
        }
        return progress;
    }
    public Vector3 Sample(float distance, out Vector3 forward)
    {
        distance = Mathf.Clamp(distance, 0f, Length);
        for (int i = 1; i < Points.Count; i++)
        {
            if (Distances[i] < distance) continue;
            forward = (Points[i] - Points[i - 1]).normalized;
            return Vector3.Lerp(Points[i - 1], Points[i], Mathf.InverseLerp(Distances[i - 1], Distances[i], distance));
        }
        forward = (Points[Points.Count - 1] - Points[Points.Count - 2]).normalized;
        return Finish;
    }
}
