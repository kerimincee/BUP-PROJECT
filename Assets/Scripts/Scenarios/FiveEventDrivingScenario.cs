using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityStandardAssets.Utility;
using VehicleBehaviour;

/// <summary>Five independent encounters on a clockwise tour of the existing MainScene neighbourhood.</summary>
public class FiveEventDrivingScenario : MonoBehaviour
{
    [SerializeField] GameObject parkedVehiclePrefab;
    [Header("Otonom şehir trafiği (yerel sürüş)")]
    [SerializeField] GameObject trafficVehiclePrefab;
    [SerializeField, Range(0, 20)] int trafficVehicleCount = 12;
    [SerializeField, Range(0, 20)] int oncomingVehicleCount = 8;
    [SerializeField, Range(10f, 50f)] float trafficSpeedKmh = 30f;
    [SerializeField] float speedLimitKmh = 50f;
    [SerializeField] float eventArmDistance = 65f;
    [SerializeField] float chapterTimeout = 900f;
    [SerializeField] float eventTimeout = 180f;

    enum Phase { Transit, Approach, Hazard, Feedback, Finish, Complete }
    sealed class Actor
    {
        public Transform Root;
        public Animator Animator;
        public Vector3 Start, End;
        public float Walked, Length, Speed, AnimationScale;
        public bool Walking;
    }
    [Serializable]
    sealed class Result
    {
        public int scenario;
        public string title, reason;
        public bool passed, phoneOpened, unsafePass, collision, nearMiss, yielded;
        public float maxSpeed, overspeedSeconds, decisionSpeed, reactionSeconds, closestDistance;
    }

    public CityDrivingRoute Layout { get; private set; }
    public Transform[] PedestrianActors
    {
        get { var result = new Transform[actors.Count]; for (int i = 0; i < actors.Count; i++) result[i] = actors[i].Root; return result; }
    }
    readonly List<Actor> actors = new List<Actor>();
    readonly List<Result> results = new List<Result>();
    readonly List<Material> ownedMaterials = new List<Material>();
    readonly StringBuilder telemetry = new StringBuilder("time_s,event,phase,route_m,speed_kmh,distance_to_event_m,brake,phone_opened\n");
    Transform roads;
    WheelVehicle vehicle;
    Rigidbody body;
    DrivingScenarioCollisionProbe collisionProbe;
    DrivingObservationRecorder observation;
    DrivingRuleMonitor drivingRules;
    float previousBrake, firstBrakeDistance = -1f, eventStopDistance = -1f, eventStopAt = -1f;
    bool stoppedOnCrossing;
    string reactionStatus = "not_triggered", brakeStatus = "not_pressed";
    readonly HazardReactionMeasurement reactionMeasurement = new HazardReactionMeasurement();
    Phase phase;
    int stage;
    bool ready, finished, notified, phoneOpened, released, decision, unsafePass, collision, nearMiss, enteredCrossing, yielded;
    float progress, lateralDistance, startTime, eventStart, hazardTime, reaction, maxSpeed, overspeed;
    float decisionSpeed, closest, speedAtHazard, previousSpeed, feedbackUntil, lastEventProgress;
    float offRouteSince = -1f, sampleAt;
    Vector3 previousVehiclePosition;
    string status = "Şehir bölümü hazırlanıyor", failure = "", filePath = "", lastResult = "";
    AudioSource notificationSource;
    AudioClip notificationClip;
    Vector2 scroll;
    CityDrivingRoute.Event Current => Layout != null && stage < Layout.Events.Count ? Layout.Events[stage] : null;

    WinterStageEnvironment winter;
    GameObject snowCover;
    float winterEntrySpeed = -1f, winterBrakeAt = -1f, winterBrakingTravel = -1f;
    bool IsWinter => Current != null && Current.ScenarioId == CityDrivingRoute.WinterScenarioId;

    void EndWinter()
    {
        winter?.Dispose();
        winter = null;
        if (snowCover != null) Destroy(snowCover);
        snowCover = null;
    }

    float countdownEnds;
    bool countdownHolding, previousKinematic;
    int Countdown => countdownHolding ? Mathf.Max(1, Mathf.CeilToInt(countdownEnds - Time.time)) : 0;

    void Awake()
    {
        // The northern straight has no intersection at this shared light-set location.
        Transform openingSignal = transform.Find("LightSet/ExampleStreetLightCrossSection (9)");
        if (openingSignal != null) openingSignal.gameObject.SetActive(false);
    }

    IEnumerator Start()
    {
        if (RemoteDrivingSession.Request != null)
        {
            var settings = RemoteDrivingSession.Request.configuration;
            trafficVehicleCount = settings.same_direction_cars;
            oncomingVehicleCount = settings.oncoming_cars;
            trafficSpeedKmh = settings.traffic_speed_kmh;
            speedLimitKmh = settings.speed_limit_kmh;
        }
        float deadline = Time.realtimeSinceStartup + 30f;
        while (Time.realtimeSinceStartup < deadline)
        {
            var manager = NetworkingManager.Instance;
            var player = manager != null && manager.PlayerSystem != null ? manager.PlayerSystem.LocalPlayer : null;
            if (player != null) vehicle = player.GetComponentInChildren<WheelVehicle>();
            if (vehicle != null) break;
            yield return null;
        }
        if (vehicle == null) { Abort("Bu bölüm yerel Driver rolüyle başlatılmalıdır."); yield break; }
        body = vehicle.GetComponent<Rigidbody>();
        if (body == null) { Abort("Sürücü aracının fizik bileşeni bulunamadı."); yield break; }
        yield return new WaitUntil(() => Time.timeScale > 0f);
        yield return new WaitForFixedUpdate();
        if (!PrepareCityWorld()) { Abort("Şehir yolu, yaya veya araç modeli bulunamadı."); yield break; }
        if (trafficVehiclePrefab != null)
        {
            StartTraffic("SameDirectionTraffic", Layout, trafficVehicleCount);
            StartTraffic("OncomingTraffic", CityDrivingRoute.CreateOncoming(roads), oncomingVehicleCount);
        }
        previousKinematic = body.isKinematic;
        if (!previousKinematic)
        {
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
        body.isKinematic = true;
        countdownHolding = true;
        countdownEnds = Time.time + 3f;
        yield return new WaitUntil(() => !countdownHolding || Time.time >= countdownEnds);
        if (!countdownHolding) yield break;
        ReleaseCountdown();

        collisionProbe = body.gameObject.AddComponent<DrivingScenarioCollisionProbe>();
        collisionProbe.Contact = OnVehicleContact;
        CreateNotification();
        previousVehiclePosition = body.position;
        startTime = Time.time;
        observation = new DrivingObservationRecorder(NetworkingManager.Instance != null ? NetworkingManager.Instance.participantCode : null, speedLimitKmh, plannedEncounters: Layout.Events.Count);
        var measuredCars = new List<Rigidbody>();
        foreach (var traffic in FindObjectsOfType<CityAmbientTraffic>()) measuredCars.AddRange(traffic.VehicleBodies);
        drivingRules = new DrivingRuleMonitor(Layout, body, speedLimitKmh, observation.Assessment, FindObjectsOfType<CarTrafficLight>(), measuredCars);
        observation.Coverage(drivingRules.SignalCount, drivingRules.CrossingCount, drivingRules.GeometryMeasured);
        ready = true;
        BeginTransit();
    }

    void StartTraffic(string trafficName, CityDrivingRoute route, int count)
    {
        if (count <= 0) return;
        var root = new GameObject(trafficName);
        root.transform.SetParent(transform, false);
        var traffic = root.AddComponent<CityAmbientTraffic>();
        traffic.HornPlayed = detail => observation?.Action("traffic_horn", trafficName + " · " + detail);
        traffic.Initialize(route, trafficVehiclePrefab,
            body.transform, PedestrianActors, count, trafficSpeedKmh);
    }

    /// <summary>Also used by the editor preview to inspect the actual placement, without entering a trial.</summary>
    public bool PrepareCityWorld()
    {
        if (Layout != null) return true;
        foreach (var candidate in FindObjectsOfType<Transform>())
            if (candidate.name == "Roads" && candidate.parent != null && candidate.parent.name == "Streets")
            { roads = candidate; break; }
        var source = GetComponentInChildren<AIPedestrian>(true);
        if (roads == null || source == null || parkedVehiclePrefab == null) return false;
        Layout = CityDrivingRoute.Create(roads);
        // Distinct actors remain in their own street. Completed encounters never teleport or disappear.
        source.gameObject.SetActive(false);
        for (int i = 0; i < Layout.Events.Count; i++)
        {
            var definition = Layout.Events[i];
            var root = i == 0 ? source.gameObject : Instantiate(source.gameObject, transform);
            root.name = "CityEncounter_" + (i + 1) + (definition.Child ? "_Child" : "_Pedestrian");
            foreach (var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true)) behaviour.enabled = false;
            foreach (var collider in root.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            var animator = root.GetComponentInChildren<Animator>(true);
            if (animator != null) { animator.enabled = true; animator.applyRootMotion = false; }
            if (definition.Child) root.transform.localScale *= 0.65f;
            var actor = new Actor { Root = root.transform, Animator = animator,
                Start = Ground(definition.Center + definition.Right * CityDrivingRoute.SidewalkOffset),
                End = Ground(definition.Center - definition.Right * CityDrivingRoute.SidewalkOffset), Speed = definition.WalkSpeed,
                AnimationScale = definition.Child ? 0.65f : 1f };
            actor.Length = HorizontalDistance(actor.Start, actor.End);
            actor.Root.position = actor.Start;
            actor.Root.rotation = Quaternion.LookRotation(-definition.Right);
            // The opening event checks approach speed at a marked crossing.
            // Keep the template inactive until an event has a pedestrian who will actually cross.
            root.SetActive(i > 0 && definition.ScenarioId != CityDrivingRoute.WinterScenarioId);
            actors.Add(actor);
            SetAnimation(actor, 0f);
            if (definition.Occluded)
            {
                PlaceParkedVehicle(definition, false);
                if (definition.Child) PlaceParkedVehicle(definition, true);
            }
        }
        CreateCrosswalk(Layout.Events[0]);
        CreateCrosswalk(Layout.Events[Layout.Events.Count - 1]);
        CreateSpeedSign(Layout.Events[0]);
        CreateFinishLine();
        Physics.SyncTransforms();
        return true;
    }

    void BeginTransit()
    {
        phase = Phase.Transit;
        notified = phoneOpened = released = decision = unsafePass = collision = nearMiss = enteredCrossing = yielded = false;
        reaction = decisionSpeed = -1f;
        firstBrakeDistance = eventStopDistance = eventStopAt = -1f; stoppedOnCrossing = false;
        reactionStatus = stage == 0 ? "not_required" : "not_triggered"; brakeStatus = "not_pressed";
        reactionMeasurement.Reset(stage > 0);
        maxSpeed = overspeed = 0f;
        closest = float.MaxValue;
        status = "Mahalle güzergâhını izleyin. Hız sınırı " + speedLimitKmh.ToString("0") + " km/sa.";
    }

    readonly ScenarioVrHud vrHud = new ScenarioVrHud();
    Camera vrView;
    void LateUpdate()
    {
        if ((!ready && !countdownHolding) || vehicle == null) { vrHud.Hide(); return; }
        if (vrView == null || !vrView.isActiveAndEnabled) vrView = ScenarioVrHud.FindView(vehicle.transform);
        var camera = vrView;
        winter?.AttachDrivingFog(camera != null ? camera : Camera.main);
        if (countdownHolding)
        {
            vrHud.Show(camera, "Sürüş başlıyor", Countdown.ToString(), "");
            return;
        }
        string navigation = "Sürüş tamamlandı";
        if (!finished && Layout != null && body != null)
        {
            string symbol, instruction; float metres;
            GetNavigationMarker(out symbol, out metres, out instruction);
            navigation = symbol + "  " + Mathf.CeilToInt(Mathf.Max(0, metres)) + " m\n" + instruction;
        }
        vrHud.Show(camera, CurrentSpeed().ToString("0") + " km/sa  |  Sınır " + speedLimitKmh.ToString("0"),
            navigation, !finished && Current != null && Current.ScenarioId == 5 && notified && phase != Phase.Feedback ? (phoneOpened ? "MESAJ\nMüsait olduğunda beni ara." : "YENİ MESAJ\nMesajı aç: " + G29ButtonBindings.Hint(G29ButtonBindings.Action.Phone, "P")) : "");
    }
    void ReleaseCountdown()
    {
        if (!countdownHolding) return;
        countdownHolding = false;
        if (body != null) body.isKinematic = previousKinematic;
    }

    void OnDisable()
    {
        ReleaseCountdown();
        EndWinter();
        vrHud.Hide();
    }

    void Update()
    {
        if (ready && !finished && (Layout == null || body == null))
        {
            Abort("Bölüm kodu/araç yenilendi. Play Mode'u durdurup StartScene üzerinden yeniden başlatın.");
            return;
        }
        if (!ready || finished || Time.deltaTime <= 0f) return;
        float speed = CurrentSpeed();
        Vector3 position = body.position;
        winter?.Follow(vehicle.transform);
        UpdateActors();
        // Restrict projection to the current stretch; a nearby future street cannot skip a checkpoint.
        float projected = Layout.Project(position, Mathf.Max(0f, progress - 15f), Mathf.Min(Layout.Length, progress + 45f), out lateralDistance);
        if (lateralDistance < 10f) progress = Mathf.Max(progress, projected);
        bool onRoute = lateralDistance < 10f;
        drivingRules?.Tick(Time.time, projected, speed, vehicle.breaking);
        observation?.Sample(vehicle, body, speed, progress, lateralDistance, Current != null ? Current.ScenarioId : 0, phase.ToString(), phoneOpened);
        if (!onRoute)
        {
            if (offRouteSince < 0f) offRouteSince = Time.time;
            status = "Rotadan uzaklaştınız. Güvenle işaretli güzergâha dönün.";
            if (Time.time - offRouteSince > 30f) { Abort("Güzergâha dönülmedi; bölüm tamamlanamadı."); return; }
        }
        else offRouteSince = -1f;
        if (Time.time - startTime > chapterTimeout) { Abort("Bölüm süresi doldu."); return; }
        if (stage >= Layout.Events.Count)
        {
            phase = Phase.Finish;
            float remaining = Layout.Length - progress;
            status = remaining < 28f ? "Bitiş çizgisinden geçin; görev otomatik tamamlanacak." : "Son kesimi takip ederek bitiş çizgisine ilerleyin.";
            float frontExtent = drivingRules != null ? drivingRules.FrontExtent : 2.4f;
            Vector3 frontOffset = vehicle.transform.forward * frontExtent;
            if (onRoute && Layout.CrossedFinishLine(previousVehiclePosition + frontOffset, position + frontOffset))
            {
                observation?.Action("finish_line_crossed", "Ön tampon bitiş çizgisini geçti; görev tamamlandı.");
                Complete();
            }
            previousVehiclePosition = position;
            return;
        }
        var item = Current;
        if (IsWinter && winter == null)
        {
            winter = new WinterStageEnvironment(vehicle.transform, vehicle.GetComponentsInChildren<WheelCollider>(),
                WinterStageEnvironment.DrivingVisibilityMetres);
            snowCover = WinterRoadSnow.Create(Layout, Mathf.Max(0f, progress - 6f), transform);
            winterEntrySpeed = speed;
            observation?.Action("winter_stage_started", $"Gece, kar ve buzlanma · görüş ayarı {WinterStageEnvironment.DrivingVisibilityMetres:0} m");
        }
        float distance = Vector3.Dot(item.Center - position, item.Forward);
        float lateral = Mathf.Abs(Vector3.Dot(position - item.Center, item.Right) - CityDrivingRoute.LaneOffset);
        bool aligned = onRoute && lateral < 4f && Vector3.Dot(vehicle.transform.forward, item.Forward) > 0.6f;
        float routeRemaining = item.Distance - progress;
        if (phase == Phase.Feedback && Time.time >= feedbackUntil) BeginTransit();
        if (phase == Phase.Transit && onRoute && routeRemaining <= eventArmDistance && routeRemaining > 0f &&
            (stage == 0 || IsWinter || progress - lastEventProgress > 25f))
        {
            phase = Phase.Approach;
            eventStart = Time.time;
            if (vehicle.breaking > 0.1f && previousBrake > 0.1f) brakeStatus = "already_braking_at_entry";
            status = IsWinter ? "Gece, kar ve buzlanma. Hızınızı düşürün, güvenli duruşa hazır olun." : item.Occluded ? "Park etmiş araçlar görüşü daraltıyor. Hızınızı görüş mesafesine göre seçin."
                : item.ScenarioId == 1 ? "Yaya geçidine yaklaşıyorsunuz. Koşullara göre hızınızı azaltın."
                : "Yolu ve kaldırım kenarlarını gözlemleyin.";
        }
        if (phase == Phase.Approach || phase == Phase.Hazard)
        {
            float frontDistance = distance - (drivingRules != null ? drivingRules.FrontExtent : 2.4f);
            if (brakeStatus == "not_pressed" && vehicle.breaking > 0.1f && previousBrake <= 0.1f)
            {
                firstBrakeDistance = frontDistance; brakeStatus = "measured";
                if (IsWinter) winterBrakeAt = projected;
                observation?.Action("event_brake_started", item.Title + ": ön tampon geçiş merkezinden " + frontDistance.ToString("F1") + " m önce");
            }
            if (speed < 1f && aligned)
            {
                if (eventStopAt < 0f) eventStopAt = Time.time;
                if (Time.time - eventStopAt >= 0.5f)
                {
                    if (eventStopDistance < 0f && frontDistance > 0f)
                    {
                        eventStopDistance = frontDistance;
                        if (IsWinter && winterBrakeAt >= 0f)
                            winterBrakingTravel = Mathf.Max(0f, projected - winterBrakeAt);
                    }
                    if (item.MarkedCrossing && frontDistance <= 1.3f && distance + (drivingRules != null ? drivingRules.RearExtent : 2.4f) >= -1.3f) stoppedOnCrossing = true;
                }
            }
            else eventStopAt = -1f;
            maxSpeed = Mathf.Max(maxSpeed, speed);
            if (speed > speedLimitKmh + 0.5f) overspeed += Time.deltaTime;
            if (Time.time - eventStart > eventTimeout) { Abort("Etkin olayın süresi doldu."); return; }
            if (item.ScenarioId == 5 && aligned && distance <= 55f && distance > 0f && !notified)
            {
                notified = true;
                notificationSource.Play();
                observation?.Action("phone_notification", "Yeni mesaj");
                hazardTime = Time.time; // Notification precedes the traffic hazard by at least 1.2 seconds.
            }
            if (item.ScenarioId == 5 && notified && G29ButtonBindings.Pressed(G29ButtonBindings.Action.Phone)) phoneOpened = true;
            float trigger = Mathf.Clamp(speed / 3.6f * item.LeadSeconds + 5f, item.Child ? 16f : 20f, item.Occluded ? 37f : 44f);
            bool notificationReady = item.ScenarioId != 5 || (notified && (Time.time - hazardTime >= 1.2f || distance < 15f));
            // A courteous early stop must let the pedestrian cross, rather than require the driver to move closer.
            bool waitingEarly = speed < 2f && distance <= 45f && Time.time - eventStart > 1.5f;
            bool hazardInRange = IsWinter
                ? distance <= WinterStageEnvironment.DrivingVisibilityMetres - 6f
                : distance <= trigger || waitingEarly;
            if (stage > 0 && !released && aligned && distance > 0f && hazardInRange && notificationReady)
            {
                released = true;
                phase = Phase.Hazard;
                hazardTime = Time.time;
                speedAtHazard = speed;
                reactionMeasurement.Begin(Time.time, speed, vehicle.breaking);
                reaction = reactionMeasurement.Seconds; reactionStatus = reactionMeasurement.Status;
                actors[stage].Root.gameObject.SetActive(true);
                actors[stage].Walking = true;
                observation?.Action("pedestrian_released", "scenario_" + item.ScenarioId);
                status = "Yaya yolda. Kontrollü frenleyip güvenli geçişini bekleyin.";
            }
            if (!decision && aligned && distance <= 20f && distance >= 0f)
            { decision = true; decisionSpeed = speed; }
            if (released)
            {
                if (speed < 1f && distance > 3f && distance < 50f) yielded = true;
                MeasurePedestrianClearance(position);
                float deceleration = (previousSpeed - speed) / Mathf.Max(Time.deltaTime, 0.001f) / 3.6f;
                reactionMeasurement.Observe(Time.time, speed, vehicle.breaking, deceleration, collision || nearMiss);
                reaction = reactionMeasurement.Seconds; reactionStatus = reactionMeasurement.Status;
                float previousDistance = Vector3.Dot(item.Center - previousVehiclePosition, item.Forward);
                // A stopped car near the line is allowed. Only actually crossing the front-bumper plane counts.
                if (!enteredCrossing && aligned && previousDistance > 2.4f && distance <= 2.4f)
                {
                    enteredCrossing = true;
                    float pedestrianSide = Vector3.Dot(actors[stage].Root.position - item.Center, item.Right);
                    if (pedestrianSide > CityDrivingRoute.LaneOffset - 2.2f) unsafePass = true;
                }
            }
            if (onRoute && routeRemaining < -8f) FinishEvent(false);
        }
        else if (onRoute && routeRemaining < -8f && phase == Phase.Transit)
            FinishEvent(true);
        if (Time.time >= sampleAt)
        {
            telemetry.AppendFormat(CultureInfo.InvariantCulture, "{0:F2},{1},{2},{3:F2},{4:F2},{5:F2},{6:F2},{7}\n",
                Time.time - startTime, stage + 1, phase, progress, speed, distance, vehicle.breaking, phoneOpened);
            sampleAt = Time.time + 0.1f;
        }
        previousVehiclePosition = position;
        previousSpeed = speed;
        previousBrake = vehicle.breaking;
    }

    void UpdateActors()
    {
        foreach (var actor in actors)
        {
            if (!actor.Walking) continue;
            actor.Walked = Mathf.Min(actor.Length, actor.Walked + actor.Speed * Time.deltaTime);
            Vector3 next = Vector3.Lerp(actor.Start, actor.End, actor.Walked / actor.Length);
            actor.Root.position = Ground(next);
            SetAnimation(actor, actor.Walked < actor.Length ? actor.Speed / 1.4f : 0f);
            if (actor.Walked >= actor.Length) actor.Walking = false;
        }
    }
    void MeasurePedestrianClearance(Vector3 position)
    {
        var actor = actors[stage];
        Vector3 pedestrianPrevious = actor.Root.position + Current.Right * actor.Speed * Time.deltaTime;
        Vector3 a = previousVehiclePosition - pedestrianPrevious;
        Vector3 b = position - actor.Root.position;
        a.y = b.y = 0f;
        Vector3 delta = b - a;
        float t = delta.sqrMagnitude > 0.00001f ? Mathf.Clamp01(-Vector3.Dot(a, delta) / delta.sqrMagnitude) : 0f;
        closest = Mathf.Min(closest, (a + delta * t).magnitude);
        if (closest < 2.2f) nearMiss = true;
        if (closest < 1.35f) collision = true;
    }
    void OnVehicleContact(Collision contact)
    {
        observation?.Action("physical_contact", contact.gameObject.name);
        observation?.Assessment(new ObservationAssessment { kind = "collision", location = Current != null ? Current.Location : "Güzergâh", outcome = "error",
            detail = "Fiziksel temas: " + contact.gameObject.name, speed_kmh = CurrentSpeed() });
        if (phase == Phase.Approach || phase == Phase.Hazard) collision = true;
    }
    void FinishEvent(bool missed)
    {
        var item = Current;
        bool winterEvent = IsWinter;
        bool appropriateApproach = (decisionSpeed >= 0f && decisionSpeed <= item.ApproachSpeed) ||
            (!winterEvent && stage > 0 && yielded);
        string reason = missed || !decision ? "Yaklaşma ölçümü alınamadı" : collision ? "Çarpışma/temas" : nearMiss ? "Yayaya tehlikeli yaklaşma"
            : unsafePass ? "Yaya geçişi tamamlanmadan geçildi" : phoneOpened ? "Sürüş sırasında telefon açıldı"
            : overspeed >= 0.5f ? "Hız sınırı aşıldı" : !appropriateApproach ? "Yaklaşma hızı koşullara uygun değildi"
            : stage > 0 && !released ? "Yaya olayı uygulanamadı" : "Güvenli yaklaşma ve geçiş";
        bool passed = !missed && decision && !collision && !nearMiss && !unsafePass && !phoneOpened && !stoppedOnCrossing &&
            overspeed < 0.5f && appropriateApproach && (stage == 0 || released);
        var findings = new List<string>(); var positives = new List<string>();
        if (missed || !decision) findings.Add("Yaklaşma kontrol noktasında ölçüm alınamadı.");
        if (collision) findings.Add("Çarpışma/temas tespit edildi."); else positives.Add("Çarpışma/temas kaydedilmedi.");
        if (nearMiss) findings.Add("Yayaya tehlikeli yaklaşıldı.");
        if (unsafePass) findings.Add("Yaya geçişi tamamlanmadan geçildi.");
        if (phoneOpened) findings.Add("Sürüş sırasında telefon açıldı."); else if (notified) positives.Add("Telefon bildiriminde telefon açılmadı.");
        if (overspeed >= 0.5f) findings.Add("Hız sınırı " + overspeed.ToString("F1") + " saniye aşıldı."); else positives.Add("Bu olayda hız sınırı aşımı eşiği geçilmedi.");
        if (!appropriateApproach && decision) findings.Add("Yaklaşma hızı koşullara uygun değildi."); else if (appropriateApproach) positives.Add("Yaklaşma hızı koşullara uygundu.");
        if (stoppedOnCrossing) findings.Add("Yaya geçidi üzerinde duruldu.");
        if (yielded) positives.Add("Geçiş noktasından önce durup yayaya yol verildi.");
        if (stage > 0 && !released) findings.Add("Yaya olayı tetiklenmedi; tepki süresi değerlendirilemez.");
        if (reactionStatus == "anticipated") positives.Add("Tehlike başladığında zaten fren yapıyor veya duruyordu.");
        reason = findings.Count > 0 ? string.Join(" ", findings) : "Güvenli yaklaşma ve geçiş";
        results.Add(new Result { scenario = item.ScenarioId, title = item.Title, passed = passed, reason = reason,
            maxSpeed = maxSpeed, overspeedSeconds = overspeed, decisionSpeed = decisionSpeed, reactionSeconds = reaction,
            closestDistance = closest == float.MaxValue ? -1f : closest, phoneOpened = phoneOpened, unsafePass = unsafePass,
            collision = collision, nearMiss = nearMiss, yielded = yielded });
        lastResult = (passed ? "✓ " : "✗ ") + item.Title + " — " + reason;
        observation?.Event(new ObservationEvent { scenario_id = item.ScenarioId, title = item.Title, passed = passed, reason = reason,
            measurement_version = 2, reaction_status = reactionStatus, brake_status = brakeStatus,
            first_brake_distance_m = firstBrakeDistance, stop_distance_m = eventStopDistance, stopped_on_crossing = stoppedOnCrossing,
            approach_observed = !missed && decision,
            winter_entry_speed_kmh = winterEvent ? winterEntrySpeed : -1f,
            winter_braking_travel_m = winterEvent ? winterBrakingTravel : -1f,
            findings = findings, positives = positives,
            max_speed_kmh = maxSpeed, overspeed_s = overspeed, decision_speed_kmh = decisionSpeed, reaction_s = reaction,
            closest_pedestrian_m = closest == float.MaxValue ? -1f : closest, phone_opened = phoneOpened,
            unsafe_pass = unsafePass, collision = collision, near_miss = nearMiss, yielded = yielded });
        lastEventProgress = progress;
        stage++;
        phase = stage < Layout.Events.Count ? Phase.Feedback : Phase.Finish;
        feedbackUntil = Time.time + 4f;
        status = "Bu kesim değerlendirildi. Sonraki kesime güvenle ilerleyin.";
        if (IsWinter) BeginTransit();
        WriteResults();
    }

    void PlaceParkedVehicle(CityDrivingRoute.Event item, bool after)
    {
        var parked = Instantiate(parkedVehiclePrefab, transform);
        parked.name = "CityEncounter_ParkedTruck_" + item.ScenarioId + (after ? "_After" : "_Before");
        parked.transform.position = Vector3.zero;
        parked.transform.rotation = Quaternion.identity;
        Bounds localBounds = RenderBounds(parked);
        float halfLength = localBounds.extents.z;
        float along = after ? halfLength + 2f : -halfLength - 1.8f;
        float leftTrack = float.PositiveInfinity, rightTrack = float.NegativeInfinity, wheelBottom = float.PositiveInfinity;
        foreach (var renderer in parked.GetComponentsInChildren<Renderer>())
        {
            if (renderer.name.IndexOf("Wheel", StringComparison.OrdinalIgnoreCase) < 0) continue;
            leftTrack = Mathf.Min(leftTrack, renderer.bounds.center.x);
            rightTrack = Mathf.Max(rightTrack, renderer.bounds.center.x);
            wheelBottom = Mathf.Min(wheelBottom, renderer.bounds.min.y);
        }
        // Keep a clear lane while supporting the kerb-side wheels on the actual pavement height.
        Vector3 target = Ground(item.Center + item.Right * 5.15f + item.Forward * along);
        float roll = 0f;
        if (!float.IsPositiveInfinity(wheelBottom) && rightTrack - leftTrack > 0.2f)
        {
            Vector3 left = Ground(target + item.Right * (leftTrack - localBounds.center.x));
            Vector3 right = Ground(target + item.Right * (rightTrack - localBounds.center.x));
            roll = Mathf.Clamp(Mathf.Atan2(right.y - left.y, rightTrack - leftTrack) * Mathf.Rad2Deg, -12f, 12f);
            target.y = (left.y + right.y) * 0.5f;
        }
        else wheelBottom = localBounds.min.y;
        parked.transform.rotation = Quaternion.LookRotation(item.Forward) * Quaternion.AngleAxis(roll, Vector3.forward);
        parked.transform.position = target - parked.transform.TransformVector(new Vector3(localBounds.center.x, wheelBottom, localBounds.center.z));
        var box = parked.AddComponent<BoxCollider>();
        box.center = localBounds.center;
        box.size = new Vector3(localBounds.size.x * 0.95f, localBounds.size.y, localBounds.size.z * 0.97f);
    }
    static Bounds RenderBounds(GameObject root)
    {
        var renderers = root.GetComponentsInChildren<Renderer>();
        var bounds = new Bounds(root.transform.position, Vector3.zero);
        bool found = false;
        foreach (var renderer in renderers)
        { if (!found) { bounds = renderer.bounds; found = true; } else bounds.Encapsulate(renderer.bounds); }
        return bounds;
    }
    Vector3 Ground(Vector3 position)
    {
        float highest = float.NegativeInfinity;
        foreach (var hit in Physics.RaycastAll(position + Vector3.up * 2f, Vector3.down, 5f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.transform.IsChildOf(transform) || (vehicle != null && hit.collider.transform.IsChildOf(vehicle.transform)) ||
                hit.normal.y < 0.7f || hit.point.y > roads.position.y + 0.6f) continue;
            highest = Mathf.Max(highest, hit.point.y);
        }
        position.y = float.IsNegativeInfinity(highest) ? roads.position.y + CityDrivingRoute.RoadHeight : highest;
        return position;
    }
    void CreateCrosswalk(CityDrivingRoute.Event item)
    {
        var material = new Material(Shader.Find("Standard")) { color = new Color(0.9f, 0.9f, 0.85f) };
        ownedMaterials.Add(material);
        // Road paint on the existing asphalt, without a collider or a replacement road surface.
        for (int i = -5; i <= 5; i++)
        {
            var stripe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            stripe.name = "CityCrosswalk_Paint";
            stripe.transform.SetParent(transform, true);
            stripe.GetComponent<Collider>().enabled = false;
            stripe.transform.position = Ground(item.Center + item.Right * (i * 0.82f)) + Vector3.up * 0.012f;
            stripe.transform.rotation = Quaternion.LookRotation(item.Forward);
            stripe.transform.localScale = new Vector3(0.45f, 0.008f, 2.6f);
            stripe.GetComponent<Renderer>().sharedMaterial = material;
        }
    }
    void CreateSpeedSign(CityDrivingRoute.Event item)
    {
        Vector3 position = Ground(item.Center - item.Forward * 36f + item.Right * 7.6f);
        var grey = new Material(Shader.Find("Standard")) { color = Color.gray };
        var red = new Material(Shader.Find("Standard")) { color = new Color(0.75f, 0.035f, 0.025f) };
        var white = new Material(Shader.Find("Standard")) { color = Color.white };
        ownedMaterials.Add(grey); ownedMaterials.Add(red); ownedMaterials.Add(white);
        var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pole.name = "CitySpeedLimit_Pole";
        pole.transform.SetParent(transform, true);
        pole.transform.position = position + Vector3.up * 1.25f;
        pole.transform.localScale = new Vector3(0.055f, 1.25f, 0.055f);
        pole.GetComponent<Renderer>().sharedMaterial = grey;
        pole.GetComponent<Collider>().enabled = false;
        for (int i = 0; i < 2; i++)
        {
            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = "CitySpeedLimit_Disc";
            disc.transform.SetParent(transform, true);
            disc.transform.position = position + Vector3.up * 2.5f - item.Forward * (i * 0.04f);
            disc.transform.rotation = Quaternion.FromToRotation(Vector3.up, -item.Forward);
            disc.transform.localScale = new Vector3(i == 0 ? 0.7f : 0.57f, 0.025f, i == 0 ? 0.7f : 0.57f);
            disc.GetComponent<Renderer>().sharedMaterial = i == 0 ? red : white;
            disc.GetComponent<Collider>().enabled = false;
        }
        var label = new GameObject("CitySpeedLimit_Text");
        label.transform.SetParent(transform, true);
        label.transform.position = position + Vector3.up * 2.5f - item.Forward * 0.08f;
        label.transform.rotation = Quaternion.LookRotation(item.Forward);
        var text = label.AddComponent<TextMesh>();
        text.text = speedLimitKmh.ToString("0"); text.fontSize = 96; text.characterSize = 0.012f;
        text.anchor = TextAnchor.MiddleCenter; text.color = Color.black;
        FitWorldText(text, 0.38f, 0.31f);
    }
    void CreateFinishLine()
    {
        Vector3 forward = Layout.FinishForward;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        var white = new Material(Shader.Find("Standard")) { color = new Color(0.96f, 0.97f, 1f) };
        var black = new Material(Shader.Find("Standard")) { color = new Color(0.025f, 0.035f, 0.05f) };
        var blue = new Material(Shader.Find("Standard")) { color = new Color(0.025f, 0.22f, 0.48f) };
        ownedMaterials.Add(white); ownedMaterials.Add(black); ownedMaterials.Add(blue);
        GameObject Piece(string name, Vector3 offset, Vector3 size, Material material)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name; part.transform.SetParent(transform, true);
            part.GetComponent<Collider>().enabled = false;
            part.transform.SetPositionAndRotation(Ground(Layout.Finish + right * offset.x + forward * offset.z) + Vector3.up * offset.y, Quaternion.LookRotation(forward));
            part.transform.localScale = size;
            part.GetComponent<Renderer>().sharedMaterial = material;
            return part;
        }
        // Two rows of checkerboard paint span the driving lane, centred on the detection plane.
        for (int row = 0; row < 2; row++) for (int col = 0; col < 10; col++)
            Piece("CityFinishLine_Checker", new Vector3(-2.025f + col * 0.45f, 0.025f, (row - 0.5f) * 0.45f),
                new Vector3(0.45f, 0.012f, 0.45f), (row + col) % 2 == 0 ? white : black);
        for (int side = -1; side <= 1; side += 2)
            Piece("CityFinishLine_Post", new Vector3(side * 2.8f, 1.9f, 0), new Vector3(0.12f, 3.8f, 0.12f), blue);
        var banner = Piece("CityFinishLine_Banner", new Vector3(0, 3.65f, 0), new Vector3(5.7f, 0.7f, 0.08f), blue);
        for (int side = -1; side <= 1; side += 2)
            for (int row = 0; row < 2; row++) for (int col = 0; col < 3; col++)
                Piece("CityFinishLine_BannerChecker", new Vector3(side * (1.85f + col * 0.24f), 3.48f + row * 0.24f, -0.055f),
                    new Vector3(0.24f, 0.24f, 0.02f), (row + col) % 2 == 0 ? white : black);
        var label = new GameObject("CityFinishLine_Title"); label.transform.SetParent(transform, true);
        label.transform.SetPositionAndRotation(banner.transform.position - forward * 0.06f, Quaternion.LookRotation(forward));
        var text = label.AddComponent<TextMesh>();
        text.text = "BİTİŞ"; text.fontSize = 96; text.characterSize = 0.012f;
        text.anchor = TextAnchor.MiddleCenter; text.color = Color.white;
        FitWorldText(text, 2.6f, 0.48f);
    }
    static void FitWorldText(TextMesh text, float width, float height)
    {
        var size = text.GetComponent<Renderer>().bounds.size;
        float currentWidth = Mathf.Max(size.x, size.z);
        if (currentWidth > 0.00001f && size.y > 0.00001f)
            text.characterSize *= Mathf.Min(width / currentWidth, height / size.y);
    }
    static void SetAnimation(Actor actor, float speed)
    {
        if (actor.Animator == null || !actor.Animator.isActiveAndEnabled || !actor.Animator.isInitialized) return;
        actor.Animator.SetFloat("Speed", Mathf.Clamp01(speed));
        actor.Animator.speed = speed > 0f ? Mathf.Clamp(speed / actor.AnimationScale, 0.6f, 3f) : 1f;
    }
    static float HorizontalDistance(Vector3 a, Vector3 b) { a.y = b.y = 0f; return Vector3.Distance(a, b); }
    float CurrentSpeed() { return body == null ? 0f : Vector3.ProjectOnPlane(body.velocity, Vector3.up).magnitude * 3.6f; }

    void GetNavigationMarker(out string symbol, out float metres, out string instruction)
    {
        if (offRouteSince >= 0f) { symbol = "↩"; metres = lateralDistance; instruction = "Güzergâha dönün"; return; }
        Vector3 forward;
        Vector3 target = Layout.Sample(Mathf.Min(Layout.Length, progress + 12f), out forward);
        if (HorizontalDistance(body.position, target) > 6f && Vector3.Dot(vehicle.transform.forward, forward) < -0.3f)
        { symbol = "↩"; metres = Layout.Length - progress; instruction = "Yönünüzü düzeltin"; return; }
        foreach (var maneuver in Layout.Maneuvers)
        {
            if (progress >= maneuver.End) continue;
            float turnNotice = maneuver == Layout.Maneuvers[0] ? 0f : 12f;
            bool approachingTurn = progress >= maneuver.Start - turnNotice;
            metres = Mathf.Max(0f, (progress >= maneuver.Start ? maneuver.End : maneuver.Start) - progress);
            symbol = approachingTurn ? maneuver.Symbol : "↑";
            instruction = approachingTurn ? maneuver.Instruction : "Düz devam edin";
            return;
        }
        symbol = "↑"; metres = Mathf.Max(0f, Layout.Length - progress); instruction = metres > 28f ? "Bitiş çizgisine ilerleyin" : "Çizgiden geçin · Görev tamamlanacak";
    }
    void DrawNavigationMarker()
    {
        if (!ready || finished || Layout == null || body == null) return;
        string symbol, instruction; float metres;
        GetNavigationMarker(out symbol, out metres, out instruction);
        float width = Mathf.Min(210f, Screen.width - 20f);
        Rect card = new Rect((Screen.width - width) * 0.5f, 12f, width, 154f);
        GUI.Box(card, GUIContent.none, ProfessionalGUI.Panel);
        var iconStyle = new GUIStyle(ProfessionalGUI.Label) { alignment = TextAnchor.MiddleCenter, fontSize = 56, fontStyle = FontStyle.Bold,
            normal = { textColor = new Color(0.2f, 0.86f, 1f) } };
        var distanceStyle = new GUIStyle(ProfessionalGUI.Label) { alignment = TextAnchor.MiddleCenter, fontSize = 28, fontStyle = FontStyle.Bold };
        var captionStyle = new GUIStyle(ProfessionalGUI.Muted) { alignment = TextAnchor.MiddleCenter };
        GUI.Label(new Rect(card.x, card.y + 4f, card.width, 76f), symbol, iconStyle);
        GUI.Label(new Rect(card.x, card.y + 80f, card.width, 38f), Mathf.CeilToInt(Mathf.Max(0f, metres)) + " m", distanceStyle);
        GUI.Label(new Rect(card.x + 5f, card.y + 121f, card.width - 10f, 26f), instruction, captionStyle);
    }
    void CreateNotification()
    {
        notificationSource = gameObject.AddComponent<AudioSource>();
        notificationClip = AudioClip.Create("PhoneNotification", 11025, 1, 22050, false);
        var samples = new float[11025];
        for (int i = 0; i < samples.Length; i++) samples[i] = Mathf.Sin(i * 2f * Mathf.PI * 880f / 22050f) * 0.15f * (1f - i / 11025f);
        notificationClip.SetData(samples, 0); notificationSource.clip = notificationClip; notificationSource.spatialBlend = 0f;
    }
    void StopDriving()
    {
        EndWinter();
        if (vehicle == null || body == null) return;
        vehicle.IsPlayer = false; body.velocity = Vector3.zero; body.angularVelocity = Vector3.zero; body.isKinematic = true;
    }
    void Complete() { drivingRules?.Finish(Time.time, CurrentSpeed()); observation?.End("completed", "Altı olay ve bitiş çizgisi geçişi tamamlandı"); finished = true; phase = Phase.Complete; status = "GÖREV TAMAMLANDI"; StopDriving(); WriteResults(); if (RemoteDrivingSession.Request != null) StartCoroutine(CloseRemoteGame()); }
    void Abort(string reason) { drivingRules?.Finish(Time.time, body != null ? CurrentSpeed() : 0f); observation?.End("aborted", reason); failure = reason; finished = true; status = "Bölüm tamamlanamadı"; StopDriving(); WriteResults(); if (RemoteDrivingSession.Request != null) StartCoroutine(CloseRemoteGame()); }
    IEnumerator CloseRemoteGame() { yield return new WaitForSecondsRealtime(1f); if (RemoteDrivingSession.Persistent) NetworkingManager.Instance.ReturnToMainMenu(); else Application.Quit(); }
    void WriteResults()
    {
        try
        {
            if (filePath.Length == 0)
            {
                string folder = Path.Combine(Application.persistentDataPath, "ScenarioResults"); Directory.CreateDirectory(folder);
                filePath = Path.Combine(folder, "FiveEventCourse_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".csv");
            }
            var csv = new StringBuilder("scenario,title,result,reason,max_speed_kmh,overspeed_s,decision_speed_kmh,reaction_s,closest_pedestrian_m,phone_opened,unsafe_pass,collision,near_miss,yielded\n");
            foreach (var r in results)
                csv.AppendFormat(CultureInfo.InvariantCulture, "{0},{1},{2},{3},{4:F2},{5:F2},{6:F2},{7:F2},{8:F2},{9},{10},{11},{12},{13}\n",
                    r.scenario, CsvText(r.title), r.passed ? "PASS" : "FAIL", CsvText(r.reason), r.maxSpeed, r.overspeedSeconds, r.decisionSpeed,
                    r.reactionSeconds, r.closestDistance, r.phoneOpened, r.unsafePass, r.collision, r.nearMiss, r.yielded);
            csv.AppendLine("course_status," + (!finished ? "IN_PROGRESS" : failure.Length > 0 ? "INCOMPLETE" : "COMPLETED"));
            if (failure.Length > 0) csv.AppendLine("failure_reason," + failure);
            csv.AppendLine(); csv.Append(telemetry);
            File.WriteAllText(filePath, csv.ToString(), Encoding.UTF8);
        }
        catch (Exception e) { Debug.LogWarning("Bölüm sonucu kaydedilemedi: " + e.Message); filePath = ""; }
    }
    static string CsvText(string value) { return "\"" + (value ?? "").Replace("\"", "\"\"") + "\""; }
    void OnGUI()
    {
        ProfessionalGUI.Ensure();
        if (countdownHolding)
        {
            var style = new GUIStyle(ProfessionalGUI.Label)
                { alignment = TextAnchor.MiddleCenter, fontSize = 64, fontStyle = FontStyle.Bold };
            var card = new Rect((Screen.width - 180f) * 0.5f, (Screen.height - 110f) * 0.5f, 180f, 110f);
            GUI.Box(card, GUIContent.none, ProfessionalGUI.Panel);
            GUI.Label(card, Countdown.ToString(), style);
            return;
        }
        DrawNavigationMarker();
        float width = Mathf.Min(finished ? 410f : 315f, Screen.width - 20f);
        float panelX = Screen.width - width - 10f;
        float panelY = ready && !finished && panelX < Screen.width * 0.5f + 117f ? 178f : 10f;
        GUILayout.BeginArea(new Rect(panelX, panelY, width, Mathf.Max(50f, Mathf.Min(Screen.height - panelY - 10f, finished ? 650f : 450f))), ProfessionalGUI.Panel);
        scroll = GUILayout.BeginScrollView(scroll);
        GUILayout.Label("MAHALLE SÜRÜŞÜ", ProfessionalGUI.Section);
        GUILayout.Label("F8: direksiyon · F9: düğme atama", ProfessionalGUI.Muted);
        int eventCount = Layout != null ? Layout.Events.Count : 6;
        ProfessionalGUI.DrawProgress(results.Count / (float)eventCount, Color.cyan);
        GUILayout.Label(results.Count + " / " + eventCount + " olay değerlendirildi", ProfessionalGUI.Muted);
        GUILayout.Label(CurrentSpeed().ToString("0") + " km/sa", ProfessionalGUI.Speed);
        GUILayout.Label(status, ProfessionalGUI.Label);
        if (ready && !finished)
        {
            GUILayout.Label("Sınır: " + speedLimitKmh.ToString("0") + " km/sa • Kalan yol: " + Mathf.Max(0f, Layout.Length - progress).ToString("0") + " m", ProfessionalGUI.Muted);
            if (Current != null) GUILayout.Label(Current.Location, ProfessionalGUI.Muted);
            if (phase == Phase.Feedback) GUILayout.Label(lastResult, ProfessionalGUI.Badge);
        }
        if (ready && !finished && Current != null && Current.ScenarioId == 5 && notified && phase != Phase.Feedback)
        {
            GUILayout.Label("TELEFON • Yeni mesaj", ProfessionalGUI.Section);
            if (GUILayout.Button("Mesajı aç [" + G29ButtonBindings.Hint(G29ButtonBindings.Action.Phone, "P") + "]", ProfessionalGUI.Button)) phoneOpened = true;
            if (phoneOpened) GUILayout.Label("Müsait olduğunda beni ara.", ProfessionalGUI.Badge);
        }
        if (finished)
        {
            if (failure.Length > 0) GUILayout.Label(failure, ProfessionalGUI.Badge);
            foreach (var r in results)
            {
                GUILayout.Label((r.passed ? "✓ " : "✗ ") + r.title, ProfessionalGUI.Label);
                GUILayout.Label(r.reason, ProfessionalGUI.Muted);
            }
            GUILayout.Label("Başarılı: " + results.FindAll(r => r.passed).Count + " / " + eventCount, ProfessionalGUI.Section);
            GUILayout.Label(filePath.Length > 0 ? "Sonuç kaydı: " + filePath : "Sonuç dosyası yazılamadı.", ProfessionalGUI.Muted);
            if (NetworkingManager.Instance != null && GUILayout.Button("Ana menüye dön", ProfessionalGUI.PrimaryButton)) NetworkingManager.Instance.ReturnToMainMenu();
        }
        GUILayout.EndScrollView(); GUILayout.EndArea();
    }
    void OnDestroy()
    {
        vrHud.Dispose();
        if (!finished) { drivingRules?.Finish(Time.time, body != null ? CurrentSpeed() : 0f); observation?.End("interrupted", "Oturum tamamlanmadan kapatıldı"); }
        if (collisionProbe != null) { collisionProbe.Contact = null; Destroy(collisionProbe); }
        if (notificationClip != null) ReleaseOwned(notificationClip);
        foreach (var material in ownedMaterials) if (material != null) ReleaseOwned(material);
    }
    static void ReleaseOwned(UnityEngine.Object item)
    {
        if (Application.isPlaying) Destroy(item); else DestroyImmediate(item);
    }
}
