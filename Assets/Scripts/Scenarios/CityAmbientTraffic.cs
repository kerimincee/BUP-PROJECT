using System.Collections.Generic;
using UnityEngine;

/// <summary>Local ambient traffic on the authored city route. Speeds are metres/second.</summary>
public sealed class CityAmbientTraffic : MonoBehaviour
{
    sealed class Car
    {
        public Rigidbody Body;
        public float Distance, Speed, Cruise, BehaviourTime;
        public Vector3 HalfSize;
        public AudioSource Horn;
        public TrafficSignalBehaviour Behaviour;
        public bool VehicleAhead, PedestrianAhead;
    }

    readonly List<Car> cars = new List<Car>();
    public IEnumerable<Rigidbody> VehicleBodies
    {
        get { foreach (var car in cars) if (car.Body != null) yield return car.Body; }
    }
    CityDrivingRoute route;
    Transform player;
    Transform[] pedestrians;
    float cruiseSpeed;
    GameObject template;
    readonly Collider[] obstacles = new Collider[128];
    readonly RaycastHit[] sensorHits = new RaycastHit[128];
    readonly List<SignalStop> signals = new List<SignalStop>();
    float nextSignalRefresh;
    const float ExitDistance = 18f;
    AudioClip hornClip;
    static float nextHornRealtime;
    public System.Action<string> HornPlayed;


    sealed class SignalStop
    {
        public CarTrafficLight Light;
        public float Distance;
    }

    public void Initialize(CityDrivingRoute layout, GameObject model, Transform driver,
        Transform[] actors, int count, float speedKmh)
    {
        route = layout;
        player = driver;
        pedestrians = actors;
        RefreshSignals();
        hornClip = CreateHornClip();
        cruiseSpeed = Mathf.Clamp(speedKmh, 10f, 50f) / 3.6f;
        count = Mathf.Clamp(count, 0, Mathf.FloorToInt((route.Length - 80f) / 35f));
        // Clone inactive so legacy driving, audio and input scripts never start.
        var staging = new GameObject("TrafficTemplate");
        staging.transform.SetParent(transform, false);
        staging.SetActive(false);
        template = Instantiate(model, staging.transform);
        template.transform.localPosition = Vector3.zero;
        template.transform.localRotation = Quaternion.identity;
        foreach (var script in template.GetComponentsInChildren<MonoBehaviour>(true)) script.enabled = false;
        foreach (var camera in template.GetComponentsInChildren<Camera>(true)) camera.enabled = false;
        foreach (var audio in template.GetComponentsInChildren<AudioSource>(true)) audio.enabled = false;
        foreach (var collider in template.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
        foreach (var body in template.GetComponentsInChildren<Rigidbody>(true))
        { body.isKinematic = true; body.detectCollisions = false; }
        // Render bounds below are measured on an active copy with identity rotation.
        for (int i = 0; i < count; i++)
        {
            var root = new GameObject("AmbientTraffic_" + (i + 1));
            root.transform.SetParent(transform, false);
            root.transform.position = Vector3.zero;
            root.transform.rotation = Quaternion.identity;
            var visual = Instantiate(template, root.transform);
            visual.SetActive(true);
            var renderers = visual.GetComponentsInChildren<MeshRenderer>();
            if (renderers.Length == 0) { Destroy(root); continue; }
            Bounds bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            visual.transform.position -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            var box = root.AddComponent<BoxCollider>();
            box.size = bounds.size;
            box.center = Vector3.up * bounds.extents.y;
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            var car = new Car { Body = rb, HalfSize = bounds.extents,
                Distance = 80f + i * (route.Length - 100f) / Mathf.Max(1, count),
                Cruise = cruiseSpeed * Mathf.Lerp(0.85f, 1f, (i % 3) / 2f) };
            car.Behaviour = new TrafficSignalBehaviour(Random.Range(0.55f, 1.4f), Random.Range(0.25f, 0.75f), Random.value < 0.35f);
            car.Horn = root.AddComponent<AudioSource>();
            car.Horn.clip = hornClip; car.Horn.playOnAwake = false;
            car.Horn.spatialBlend = 1f; car.Horn.rolloffMode = AudioRolloffMode.Logarithmic;
            car.Horn.minDistance = 4f; car.Horn.maxDistance = 65f;
            car.Horn.volume = 0.38f; car.Horn.pitch = Random.Range(0.94f, 1.06f);
            car.Horn.dopplerLevel = 0.1f; car.Horn.priority = 180;
            cars.Add(car);
            Place(car);
            root.SetActive(Clear(car, car.Distance));
        }
    }

    void FixedUpdate()
    {
        if (route == null || player == null) return;
        // Light sets may be instantiated after the scenario. Read their live State every tick.
        if (Time.time >= nextSignalRefresh) RefreshSignals();
        foreach (var car in cars)
        {
            if (!car.Body.gameObject.activeSelf)
            {
                if (Clear(car, car.Distance)) { Place(car); car.Body.gameObject.SetActive(true); }
                continue;
            }
            if (car.Distance >= route.Length + ExitDistance)
            {
                Recycle(car);
                continue;
            }
            Vector3 direction, ahead;
            route.Sample(car.Distance, out direction);
            route.Sample(car.Distance + 12f, out ahead);
            float target = car.Cruise * Mathf.Lerp(1f, 0.35f, Mathf.Clamp01(Vector3.Angle(direction, ahead) / 35f));
            float gap = ObstacleDistance(car, direction);
            target = Mathf.Min(target, Mathf.Sqrt(2f * 4f * Mathf.Max(0f, gap - 3f)));
            float signalGap = SignalDistance(car.Distance, car.HalfSize.z);
            UpdateDriverBehaviour(car);
            if (car.Behaviour.HoldForReaction) target = 0f;
            target = Mathf.Min(target, Mathf.Sqrt(2f * 4f * Mathf.Max(0f, signalGap - 1f)));
            car.Speed = Mathf.MoveTowards(car.Speed, target, (target < car.Speed ? 5f : 1.8f) * Time.fixedDeltaTime);
            float travel = Mathf.Min(car.Speed * Time.fixedDeltaTime, Mathf.Max(0f, gap - 1.5f));
            // Even a last-instant red must not step the car over the stop plane.
            travel = Mathf.Min(travel, Mathf.Max(0f, signalGap));
            if (travel <= 0f)
            {
                car.Speed = 0f;
                // A light or an obstacle outside the course must not queue cars back
                // onto the finish. Recycle only once the rear bumper has cleared it.
                if (car.Distance > route.Length + car.HalfSize.z + 2f)
                {
                    Recycle(car);
                    continue;
                }
            }
            car.Distance = Mathf.Min(route.Length + ExitDistance, car.Distance + travel);
            Vector3 position = route.Sample(car.Distance, out direction);
            // Keep driving past the participant's finish plane before recycling.
            position += direction * Mathf.Max(0f, car.Distance - route.Length);
            car.Body.MovePosition(position);
            car.Body.MoveRotation(Quaternion.LookRotation(direction));
        }
    }

    void Recycle(Car car)
    {
        car.Body.gameObject.SetActive(false);
        car.Distance = car.Speed = 0f;
        car.Behaviour.Reset();
    }

    void UpdateDriverBehaviour(Car car)
    {
        SignalStop nearest = null;
        float distance = float.PositiveInfinity;
        foreach (var signal in signals)
        {
            if (signal.Light == null || !signal.Light.isActiveAndEnabled) continue;
            float remaining = signal.Distance - car.Distance - car.HalfSize.z;
            if (remaining < -0.01f || remaining > 40f || remaining >= distance) continue;
            nearest = signal; distance = remaining;
        }
        bool green = nearest != null && (nearest.Light.State == LightState.GREEN || nearest.Light.State == LightState.BLINK_GREEN);
        car.BehaviourTime += Time.fixedDeltaTime;
        bool honk = car.Behaviour.Tick(nearest != null ? nearest.Light.GetInstanceID() : 0, green,
            car.Speed < 0.7f, car.VehicleAhead, car.PedestrianAhead, car.BehaviourTime);
        if (honk && Time.realtimeSinceStartup >= nextHornRealtime && Vector3.Distance(player.position, car.Body.position) <= 65f)
        {
            car.Horn.Play(); nextHornRealtime = Time.realtimeSinceStartup + 3f;
            HornPlayed?.Invoke(car.Body.name + ": yeşil ışıkta kısa korna");
        }
    }

    public static AudioClip CreateHornClip()
    {
        const int rate = 22050;
        var samples = new float[(int)(rate * 0.44f)];
        for (int i = 0; i < samples.Length; i++)
        {
            float t = i / (float)rate;
            float pulse = t < 0.16f ? t : t >= 0.23f ? t - 0.23f : -1f;
            float duration = t < 0.16f ? 0.16f : 0.21f;
            float envelope = pulse < 0 ? 0 : Mathf.Clamp01(pulse / 0.008f) * Mathf.Clamp01((duration - pulse) / 0.025f);
            samples[i] = envelope * (0.32f * Mathf.Sin(2 * Mathf.PI * 350 * t) + 0.28f * Mathf.Sin(2 * Mathf.PI * 440 * t)
                + 0.12f * Mathf.Sin(2 * Mathf.PI * 700 * t) + 0.08f * Mathf.Sin(2 * Mathf.PI * 880 * t));
        }
        var clip = AudioClip.Create("TrafficHorn_DoubleBeep", samples.Length, 1, rate, false);
        clip.SetData(samples, 0); return clip;
    }
    void OnDisable() { foreach (var car in cars) if (car.Horn != null) car.Horn.Stop(); }
    void OnDestroy()
    {
        if (hornClip != null)
        {
            if (Application.isPlaying) Destroy(hornClip); else DestroyImmediate(hornClip);
        }
    }

    void RefreshSignals()
    {
        CacheSignals(FindObjectsOfType<CarTrafficLight>());
        nextSignalRefresh = Time.time + 1f;
    }

    void CacheSignals(CarTrafficLight[] lights)
    {
        signals.Clear();
        foreach (var light in lights)
        {
            Vector3 stopPoint = light.StopLinePosition;
            float lateral;
            float distance = route.Project(stopPoint, 0f, route.Length, out lateral);
            Vector3 point = route.Sample(distance, out Vector3 forward);
            // Project signals on the exit stretch as well, without snapping them to the finish.
            if (distance >= route.Length - 0.01f)
            {
                float beyond = Vector3.Dot(stopPoint - point, forward);
                if (beyond > ExitDistance) continue;
                if (beyond > 0f)
                {
                    distance += beyond;
                    lateral = Vector3.Distance(stopPoint, point + forward * beyond);
                }
            }
            if (lateral > 12f || Vector3.Dot(forward, light.ApproachDirection) > -0.7f) continue;
            signals.Add(new SignalStop { Light = light, Distance = distance });
        }
    }

    // Route distance also handles curved approaches, unlike a forward raycast.
    float SignalDistance(float distance, float halfLength)
    {
        float gap = float.PositiveInfinity;
        foreach (var signal in signals)
        {
            if (signal.Light == null || !signal.Light.isActiveAndEnabled) continue;
            var state = signal.Light.State;
            if (state != LightState.RED && state != LightState.RED_AND_YELLOW && state != LightState.YELLOW) continue;
            float remaining = signal.Distance - distance - halfLength;
            // A vehicle whose nose already crossed the line clears the intersection.
            if (remaining < -0.01f) continue;
            gap = Mathf.Min(gap, Mathf.Max(0f, remaining));
        }
        return gap;
    }

    float ObstacleDistance(Car car, Vector3 direction)
    {
        car.VehicleAhead = car.PedestrianAhead = false;
        float range = Mathf.Max(12f, car.Speed * car.Speed / 8f + car.Speed + 5f);
        float gap = range;
        Vector3 origin = car.Body.position + Vector3.up * Mathf.Max(0.6f, car.HalfSize.y);
        // All hits are checked: an own collider must never mask a vehicle ahead.
        int hitCount = Physics.BoxCastNonAlloc(origin,
            new Vector3(car.HalfSize.x * 0.9f, Mathf.Max(0.35f, car.HalfSize.y * 0.65f), 0.1f),
            direction, sensorHits, Quaternion.LookRotation(direction), range + car.HalfSize.z, ~0, QueryTriggerInteraction.Ignore);
        if (hitCount == sensorHits.Length) return 0f;
        for (int i = 0; i < hitCount; i++)
        {
            var hit = sensorHits[i];
            if (hit.collider.transform.IsChildOf(car.Body.transform)) continue;
            float obstacleGap = Mathf.Max(0f, hit.distance - car.HalfSize.z);
            if (obstacleGap < 10f && hit.rigidbody != null && Vector3.Dot(hit.rigidbody.transform.forward, direction) > 0.7f)
                car.VehicleAhead = true;
            gap = Mathf.Min(gap, obstacleGap);
        }
        // Scenario pedestrians intentionally have disabled colliders.
        if (pedestrians != null) foreach (var actor in pedestrians)
        {
            if (actor == null || !actor.gameObject.activeInHierarchy) continue;
            Vector3 delta = actor.position - car.Body.position;
            float along = Vector3.Dot(delta, direction);
            if (along > 0f && Mathf.Abs(Vector3.Dot(delta, Vector3.Cross(Vector3.up, direction))) < car.HalfSize.x + 0.8f)
            {
                if (along - car.HalfSize.z < 18f) car.PedestrianAhead = true;
                gap = Mathf.Min(gap, Mathf.Max(0f, along - car.HalfSize.z - 0.5f));
            }
        }
        return gap;
    }

    bool Clear(Car car, float distance)
    {
        Vector3 forward;
        Vector3 point = route.Sample(distance, out forward);
        if (player != null && Vector3.Distance(player.position, point) < 70f) return false;
        int hits = Physics.OverlapBoxNonAlloc(point + Vector3.up * (car.HalfSize.y + 0.2f),
            car.HalfSize + new Vector3(0.5f, -Mathf.Min(0.1f, car.HalfSize.y * 0.1f), 4f),
            obstacles, Quaternion.LookRotation(forward), ~0, QueryTriggerInteraction.Ignore);
        if (hits == obstacles.Length) return false;
        for (int i = 0; i < hits; i++)
            if (!obstacles[i].transform.IsChildOf(car.Body.transform)) return false;
        return true;
    }

    void Place(Car car)
    {
        Vector3 forward;
        car.Body.position = route.Sample(car.Distance, out forward);
        car.Body.rotation = Quaternion.LookRotation(forward);
    }
}
