using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using InputAction = UnityEngine.InputSystem.InputAction;
using InputActionType = UnityEngine.InputSystem.InputActionType;
using InputActionProperty = UnityEngine.InputSystem.InputActionProperty;
using XrPoseDriver = UnityEngine.InputSystem.XR.TrackedPoseDriver;

/// <summary>A separate first-person pedestrian course on MainScene's northern street.</summary>
public sealed class PedestrianRouteScenario : MonoBehaviour
{
    public GameObject carPrefab, truckPrefab;
    public bool Ready { get; private set; }
    public bool Finished { get; private set; }
    public int Stage { get; private set; }
    public Transform Player => walker != null ? walker.transform : null;
    public PedestrianEncounterTracker Encounter => tracker;
    public Vector3 Target => roads.TransformPoint(points[Mathf.Min(waypoint, points.Count - 1)]);
    public bool Green => Stage > 0 || (armed && Time.time - armedAt >= settings.pedestrian_red_seconds);
    readonly List<Vector3> points = new List<Vector3>();
    readonly List<Material> materials = new List<Material>();
    readonly List<ObservationEvent> results = new List<ObservationEvent>();
    readonly List<Renderer> redLamps = new List<Renderer>(), greenLamps = new List<Renderer>();
    public const int WinterStage = PedestrianEncounterTracker.WinterStage, CrossingCount = WinterStage + 1;
    public const float WinterCrossingX = 66f;
    readonly float[] crossingX = { -30f, 0f, 34.5f, 60f, WinterCrossingX };
    WinterStageEnvironment winter;
    Transform roads, view, vehicle;
    CharacterController walker;
    DrivingExperimentSettings settings;
    DrivingObservationRecorder recorder;
    PedestrianEncounterTracker tracker;
    AudioSource notification;
    AudioClip clip;
    LineRenderer guidance;
    bool armed, phone, saved, contact, notificationVisible, finalComplete;
    string finalReason;
    float armedAt, started, finishedAt, yaw, pitch, gravity, carOriginX, carZ, carStarted, carSpeed;
    float nextLook, routeDistance, travelled, lastCrossProgress;
    int waypoint = 1;
    string message = "İşaretli güzergâhı takip ederek varış noktasına yürüyün.";
    Vector3 previous;
    Material redOn, greenOn, lampOff;
    bool vrActive, turnHeld;
    XrPoseDriver headTracking;
    InputAction walkAction, turnAction;

    // XR owns the camera pose; only the participant's locomotion rig is rotated here.
    Vector2 ControllerAxis(XRNode hand)
    {
        var action = hand == XRNode.LeftHand ? walkAction : turnAction;
        if (action != null && action.activeControl != null) return action.ReadValue<Vector2>();
        var device = InputDevices.GetDeviceAtXRNode(hand);
        return device.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 axis) ? axis : Vector2.zero;
    }

    internal static Vector2 WalkingStick(Vector2 axis)
    {
        const float deadzone = 0.2f;
        float magnitude = axis.magnitude;
        return magnitude <= deadzone ? Vector2.zero : axis.normalized * Mathf.Clamp01((magnitude - deadzone) / (1 - deadzone));
    }

    internal static Vector3 WalkingDirection(Vector3 forward, Vector2 axis)
    {
        forward.y = 0;
        if (forward.sqrMagnitude < 0.0001f) return Vector3.zero;
        forward.Normalize();
        return forward * axis.y + Vector3.Cross(Vector3.up, forward) * axis.x;
    }

    void Start()
    {
        G29ButtonBindings.Ensure();
        try { Prepare(); }
        catch (Exception e)
        {
            Debug.LogException(e); message = "Yaya bölümü hazırlanamadı: " + e.Message;
            if (recorder == null) recorder = new DrivingObservationRecorder(null, 50, "pedestrian_route_v1", CrossingCount);
            Finish(false, message);
        }
    }
    public void Prepare()
    {
        if (Ready) return;
        settings = RemoteDrivingSession.Request != null ? RemoteDrivingSession.Request.configuration : new DrivingExperimentSettings { simulation_type = "pedestrian" };
        recorder = new DrivingObservationRecorder(null, settings.speed_limit_kmh, "pedestrian_route_v1", CrossingCount);
        foreach (var candidate in FindObjectsOfType<Transform>())
            if (candidate.name == "Roads" && candidate.parent != null && candidate.parent.name == "Streets") { roads = candidate; break; }
        if (roads == null || carPrefab == null || truckPrefab == null) throw new InvalidOperationException("Şehir veya araç modelleri eksik.");
        // Both modes reuse MainScene; none of the driver encounter objects are instantiated here.
        foreach (var camera in FindObjectsOfType<Camera>()) camera.gameObject.SetActive(false);
        points.Add(new Vector3(-44, 0.12f, 130.55f));
        for (int i = 0; i < CrossingCount; i++)
        {
            float near = i % 2 == 0 ? 130.55f : 119.25f;
            float far = i % 2 == 0 ? 119.25f : 130.55f;
            points.Add(new Vector3(crossingX[i], 0.12f, near));
            points.Add(new Vector3(crossingX[i], 0.12f, far));
            MakeCrosswalk(crossingX[i], i != 2);
        }
        points.Add(new Vector3(68, 0.12f, 119.25f));
        MakeSignal();
        MakeVehicle(truckPrefab, new Vector3(24, 0.1f, 127.5f), new Vector3(2.6f, 3.5f, 8.5f), true);
        var player = new GameObject("PedestrianParticipant"); player.transform.SetParent(transform);
        walker = player.AddComponent<CharacterController>(); walker.height = 1.75f; walker.radius = 0.28f;
        walker.center = Vector3.up * 0.89f; walker.stepOffset = 0.3f; walker.skinWidth = 0.04f;
        player.transform.position = roads.TransformPoint(points[0]);
        yaw = roads.eulerAngles.y + 90f; player.transform.rotation = Quaternion.Euler(0, yaw, 0);
        var cameraRoot = new GameObject("PedestrianCamera"); cameraRoot.tag = "MainCamera"; cameraRoot.transform.SetParent(player.transform, false);
        cameraRoot.transform.localPosition = Vector3.up * 1.65f;
        var cameraComponent = cameraRoot.AddComponent<Camera>(); cameraComponent.nearClipPlane = 0.05f; cameraComponent.fieldOfView = 75;
        cameraRoot.AddComponent<AudioListener>(); view = cameraRoot.transform;
        headTracking = cameraRoot.AddComponent<XrPoseDriver>();
        headTracking.enabled = false;
        headTracking.rotationInput = new InputActionProperty(new InputAction("PedestrianHeadRotation", InputActionType.Value, "<XRHMD>/centerEyeRotation"));
        headTracking.trackingStateInput = new InputActionProperty(new InputAction("PedestrianHeadTracking", InputActionType.Value, "<XRHMD>/trackingState"));
        headTracking.trackingType = XrPoseDriver.TrackingType.RotationOnly;
        headTracking.updateType = XrPoseDriver.UpdateType.UpdateAndBeforeRender;
        headTracking.enabled = XRSettings.isDeviceActive;
        walkAction = new InputAction("PedestrianWalk", InputActionType.Value, "<XRController>{LeftHand}/primary2DAxis");
        turnAction = new InputAction("PedestrianTurn", InputActionType.Value, "<XRController>{RightHand}/primary2DAxis");
        walkAction.Enable(); turnAction.Enable();
        notification = player.AddComponent<AudioSource>(); notification.spatialBlend = 0;
        clip = AudioClip.Create("PedestrianNotification", 8800, 1, 22000, false);
        var sound = new float[8800]; for (int i = 0; i < sound.Length; i++) sound[i] = Mathf.Sin(i * 2 * Mathf.PI * 880 / 22000) * 0.12f * (1f - i / (float)sound.Length);
        clip.SetData(sound, 0); notification.clip = clip;
        var line = new GameObject("NextWaypointGuide"); line.transform.SetParent(transform);
        guidance = line.AddComponent<LineRenderer>(); guidance.material = Material(new Color(0.05f, 0.65f, 0.58f), true);
        guidance.widthMultiplier = 0.08f; guidance.positionCount = 2;
        MakeSign(new Vector3(68, 1.7f, 130.55f), "VARIŞ", new Color(0.05f, 0.5f, 0.38f));
        previous = player.transform.position; started = Time.time;
        Ready = true; LockCursor(true);
        recorder.Action("pedestrian_course_started", "WASD/fare; P: oyun içi telefon; Tab: imleç. Beş geçiş, tek güzergâh.");
        Physics.SyncTransforms();
    }

    readonly ScenarioVrHud vrHud = new ScenarioVrHud();
    void LateUpdate()
    {
        if (!Ready || view == null) { vrHud.Hide(); return; }
        vrHud.Show(view.GetComponent<Camera>(), "YAYA  |  " + Mathf.Min(Stage + 1, CrossingCount) + " / " + CrossingCount,
            message, !Finished && phone ? "MESAJ\nMüsait olduğunda yanıt verir misin?\nBoşluk: yanıt  |  P: kapat"
            : !Finished && notificationVisible ? "YENİ MESAJ\nTelefonu aç: " + G29ButtonBindings.Hint(G29ButtonBindings.Action.Phone, "P") : "");
    }
    void OnDisable() { vrHud.Hide(); }

    void Update()
    {
        if (Finished)
        {
            if (!saved) { recorder?.End(finalComplete ? "completed" : "interrupted", finalReason); saved = recorder != null && recorder.Closed; }
            if (saved && (Time.time - finishedAt > 6f || Input.GetKeyDown(KeyCode.Return))) NetworkingManager.Instance?.ReturnToMainMenu();
            return;
        }
        if (!Ready || Time.deltaTime <= 0) return;
        float dt = Time.deltaTime;
        if (!G29ButtonBindings.InputSuppressed && Input.GetKeyDown(KeyCode.Tab)) LockCursor(Cursor.lockState != CursorLockMode.Locked);
        bool xr = XRSettings.isDeviceActive;
        if (xr != vrActive)
        {
            vrActive = xr; turnHeld = false;
            headTracking.enabled = xr;
            // Clear the desktop pitch once on entry, never overwrite a tracked pose per frame.
            view.localRotation = Quaternion.identity;
            if (!xr) { view.localPosition = Vector3.up * 1.65f; pitch = 0; }
        }
        bool focused = !G29ButtonBindings.InputSuppressed && Application.isFocused && (xr || Cursor.lockState == CursorLockMode.Locked);
        if (focused)
        {
            if (!xr)
            {
                yaw += Input.GetAxis("Mouse X") * 2.2f; pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * 2.2f, -75, 75);
                walker.transform.rotation = Quaternion.Euler(0, yaw, 0); view.localRotation = Quaternion.Euler(pitch, 0, 0);
            }
            else
            {
                float turn = ControllerAxis(XRNode.RightHand).x;
                if (Mathf.Abs(turn) < 0.3f) turnHeld = false;
                if (!turnHeld && Mathf.Abs(turn) > 0.7f)
                {
                    float angle = Mathf.Sign(turn) * 30f;
                    walker.transform.RotateAround(view.position, Vector3.up, angle);
                    yaw = walker.transform.eulerAngles.y;
                    turnHeld = true;
                }
            }
            if (G29ButtonBindings.Pressed(G29ButtonBindings.Action.Phone)) SetPhone(!phone);
            if (phone && G29ButtonBindings.Pressed(G29ButtonBindings.Action.Reply)) recorder.Action("phone_interaction", "Oyun içi mesaja yanıt verildi.");
        }
        // Legacy Horizontal also binds the first axis of every joystick (including wheels).
        // Read keyboard keys separately so they cannot override or cancel an XR stick axis.
        Vector3 input = focused ? Vector3.ClampMagnitude(new Vector3(
            (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1 : 0) - (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1 : 0), 0,
            (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) ? 1 : 0) - (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) ? 1 : 0)), 1) : Vector3.zero;
        Vector3 movement = walker.transform.TransformDirection(input);
        if (xr && focused)
        {
            Vector2 stick = WalkingStick(ControllerAxis(XRNode.LeftHand));
            Vector2 combined = Vector2.ClampMagnitude(new Vector2(input.x, input.z) + stick, 1);
            movement = WalkingDirection(view.forward, combined);
        }
        gravity = walker.isGrounded ? -2 : Mathf.Max(-20, gravity - 9.81f * dt);
        walker.Move((movement * settings.pedestrian_speed_mps + Vector3.up * gravity) * dt);
        TickCourse(dt);
    }

    public void TickCourse(float dt)
    {
        if (!Ready || Finished) return;
        Vector3 local = roads.InverseTransformPoint(walker.transform.position);
        float speed = Horizontal(walker.transform.position - previous).magnitude / Mathf.Max(dt, 0.0001f);
        travelled += Horizontal(walker.transform.position - previous).magnitude;
        previous = walker.transform.position;
        routeDistance = DistanceToRoute(local);
        if (Time.time - started > 900 || local.y < -3 || routeDistance > 15)
        { Finish(false, "Süre doldu veya yaya güzergâhının dışına çıkıldı."); return; }
        if (Stage == WinterStage && winter == null)
        {
            winter = new WinterStageEnvironment(Player);
            message = "Gece ve kar. Kaldırımda görüşü kontrol edin, güvenli boşluğu bekleyin.";
            recorder.Action("winter_stage_started", "Yaya geçidi · gece ve kar · görüş ayarı 36 m");
        }
        winter?.Follow(Player);
        if (Stage < CrossingCount)
        {
            Vector3 near = points[Stage * 2 + 1];
            if (!armed && Horizontal(local - near).magnitude < 4.5f) Arm();
            if (armed)
            {
                MoveTraffic(local);
                float direction = Stage % 2 == 0 ? -1 : 1;
                float nearEdge = Stage % 2 == 0 ? 129.1f : 120.7f;
                float progress = (local.z - nearEdge) * direction;
                var look = roads.InverseTransformDirection(view.forward);
                float crossingXPosition = Stage == WinterStage ? crossingX[Stage] : local.x;
                float distance = vehicle != null ? crossingXPosition - roads.InverseTransformPoint(vehicle.position).x - 2.2f : -1;
                bool passed = vehicle != null && distance < -4.4f;
                float ttc = vehicle != null && distance >= 0 ? distance / carSpeed : -1;
                bool vehicleVisible = false, lookingAtVehicle = false;
                if (Stage == WinterStage && vehicle != null && !passed)
                {
                    Vector3 aim = vehicle.position + Vector3.up * 0.8f;
                    Vector3 directionToVehicle = aim - view.position;
                    vehicleVisible = directionToVehicle.sqrMagnitude <= 30f * 30f &&
                        !Physics.Linecast(view.position, aim, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                    lookingAtVehicle = vehicleVisible && Vector3.Dot(view.forward, directionToVehicle.normalized) >= 0.92f;
                }
                tracker.Tick(new PedestrianEncounterTracker.Frame { delta_s = dt, time_s = Time.time - started,
                    progress_m = progress, lateral_m = local.x - crossingX[Stage], speed_mps = speed, green = Green, phone = phone,
                    looking_left = look.x < -0.65f, looking_right = look.x > 0.65f, vehicle_passed = passed,
                    vehicle_distance_m = vehicle != null ? Mathf.Max(0, distance) : -1, vehicle_ttc_s = ttc,
                    vehicle_clearance_m = VehicleClearance(local), contact = contact,
                    vehicle_visible = vehicleVisible, looking_at_vehicle = lookingAtVehicle,
                    inside_blind_zone = Stage == 2 && local.x >= 28.25f && local.x <= 32.25f && local.z >= 126.2f && local.z <= 129.1f });
                lastCrossProgress = progress;
                if (tracker.Entered && Time.time >= nextLook)
                {
                    recorder.Action("camera_direction", "Geçiş " + (Stage + 1) + ": yön " + view.eulerAngles.y.ToString("F0") + "°");
                    nextLook = Time.time + 1;
                }
                if (tracker.Exited && Horizontal(local - points[Stage * 2 + 2]).magnitude < (Stage == 2 ? 6.5f : 3f))
                {
                    var result = tracker.Result(); results.Add(result); recorder.Event(result);
                    Stage++; waypoint = Stage * 2 + 1; armed = false; tracker = null;
                    if (vehicle != null) { Destroy(vehicle.gameObject); vehicle = null; }
                    message = Stage < CrossingCount ? "Kaldırımı takip ederek sıradaki geçişe ilerleyin." : "Son geçiş tamamlandı. Varış işaretine yürüyün.";
                    notificationVisible = false;
                }
            }
        }
        if (Stage < CrossingCount && waypoint == Stage * 2 + 1 && Horizontal(local - points[waypoint]).magnitude < 1.2f) waypoint++;
        if (Stage >= CrossingCount && Horizontal(local - points[points.Count - 1]).magnitude < 1.5f) { Finish(true, "Beş yaya karşılaşması ve güzergâh tamamlandı."); return; }
        foreach (var lamp in redLamps) lamp.sharedMaterial = Green ? lampOff : redOn;
        foreach (var lamp in greenLamps) lamp.sharedMaterial = Green ? greenOn : lampOff;
        guidance.SetPosition(0, walker.transform.position + Vector3.up * 0.08f);
        guidance.SetPosition(1, Target + Vector3.up * 0.08f);
        recorder.PedestrianSample(new ObservationSample { x = Player.position.x, y = Player.position.y, z = Player.position.z,
            speed_kmh = speed * 3.6f, heading_deg = view.eulerAngles.y, route_m = travelled, route_distance_m = routeDistance,
            scenario_id = Stage + 1, phase = armed ? "Crossing" : "Walking", phone_opened = phone, blinker = "not_applicable" });
    }
    void Arm()
    {
        armed = true; armedAt = Time.time; tracker = new PedestrianEncounterTracker(Stage); contact = false; lastCrossProgress = -2;
        recorder.Action("pedestrian_encounter_armed", "Geçiş " + (Stage + 1));
        if (Stage == 1)
        {
            notificationVisible = true; notification.Play();
            recorder.Action("phone_notification", "Yeni mesaj: Müsait olduğunda yanıt verir misin?");
        }
        if (Stage == 2 || Stage == 3 || Stage == WinterStage)
        {
            carSpeed = (Stage == 3 ? settings.fast_vehicle_speed_kmh : 30) / 3.6f;
            carOriginX = crossingX[Stage] - carSpeed * (Stage == 3 ? 5.5f : Stage == WinterStage ? 6f : 8f) - 2.2f;
            carZ = 122.65f; carStarted = Time.time;
            vehicle = MakeVehicle(carPrefab, new Vector3(carOriginX, 0.1f, carZ), new Vector3(1.8f, 1.5f, 4.4f), false);
            if (Stage == WinterStage)
            {
                WinterStageEnvironment.AddHeadlight(vehicle, new Vector3(-0.58f, 0.63f, 2.05f), 42f);
                WinterStageEnvironment.AddHeadlight(vehicle, new Vector3(0.58f, 0.63f, 2.05f), 42f);
            }
        }
    }
    void MoveTraffic(Vector3 player)
    {
        if (vehicle == null) return;
        float old = roads.InverseTransformPoint(vehicle.position).x;
        float x = carOriginX + (Time.time - carStarted) * carSpeed;
        Vector3 trafficPosition = new Vector3(x, 0.1f, carZ), forward = Vector3.right;
        // Continue around the existing east bend after passing the pedestrian, rather than
        // driving straight through the buildings at the end of the northern street.
        if (x > 69.1f)
        {
            const float radius = 48.75f;
            float arcLength = radius * Mathf.PI * 0.5f, beyond = x - 69.1f;
            float angle = Mathf.Min(beyond / radius, Mathf.PI * 0.5f);
            trafficPosition = new Vector3(69.1f + Mathf.Sin(angle) * radius, 0.1f, 73.9f + Mathf.Cos(angle) * radius - Mathf.Max(0, beyond - arcLength));
            forward = new Vector3(Mathf.Cos(angle), 0, -Mathf.Sin(angle));
        }
        vehicle.position = roads.TransformPoint(trafficPosition);
        vehicle.rotation = roads.rotation * Quaternion.LookRotation(forward);
        // Swept footprint catches contacts even on a slow frame; vehicles do not teleport through the participant.
        bool hit = Mathf.Abs(player.z - carZ) < 1.18f && player.x >= Mathf.Min(old, x) - 2.48f && player.x <= Mathf.Max(old, x) + 2.48f;
        if (hit && !contact) { contact = true; recorder.Action("vehicle_contact", "Yaya ve araç gövdeleri örtüştü."); }
    }
    float VehicleClearance(Vector3 player)
    {
        if (vehicle == null) return -1;
        Vector3 car = roads.InverseTransformPoint(vehicle.position);
        float dx = Mathf.Max(0, Mathf.Abs(player.x - car.x) - 2.2f), dz = Mathf.Max(0, Mathf.Abs(player.z - car.z) - 0.9f);
        return Mathf.Max(0, Mathf.Sqrt(dx * dx + dz * dz) - 0.28f);
    }
    public void SetPhone(bool open)
    {
        if (phone == open) return;
        phone = open; recorder?.Action(open ? "phone_opened" : "phone_closed", "Geçiş " + (Stage + 1));
    }
    public void EndInterrupted() { if (!saved) Finish(false, "Yaya oturumu tamamlanmadan kapatıldı."); }
    void Finish(bool complete, string reason)
    {
        if (saved) return;
        winter?.Dispose();
        winter = null;
        if (!Finished && tracker != null && !tracker.Exited) recorder?.Event(tracker.Result());
        if (!Finished) { finalComplete = complete; finalReason = reason; }
        Finished = true; finishedAt = Time.time; LockCursor(false);
        recorder?.End(finalComplete ? "completed" : "interrupted", finalReason); saved = recorder != null && recorder.Closed;
        message = finalReason;
    }
    void OnApplicationQuit() { EndInterrupted(); }
    void OnDestroy()
    {
        walkAction?.Dispose(); turnAction?.Dispose();
        if (headTracking != null)
        {
            headTracking.enabled = false;
            headTracking.rotationInput.action?.Dispose();
            headTracking.trackingStateInput.action?.Dispose();
        }
        vrHud.Dispose();
        EndInterrupted(); LockCursor(false);
        foreach (var material in materials) if (material != null) Destroy(material);
        if (clip != null) Destroy(clip);
    }
    void OnApplicationFocus(bool focus) { if (!focus) LockCursor(false); }
    static void LockCursor(bool locked) { Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None; Cursor.visible = !locked; }
    static Vector3 Horizontal(Vector3 value) { value.y = 0; return value; }
    float DistanceToRoute(Vector3 position)
    {
        float distance = float.MaxValue;
        for (int i = 1; i < points.Count; i++)
        {
            Vector3 a = Horizontal(points[i - 1]), delta = Horizontal(points[i] - a);
            float t = Mathf.Clamp01(Vector3.Dot(Horizontal(position) - a, delta) / delta.sqrMagnitude);
            distance = Mathf.Min(distance, (Horizontal(position) - a - delta * t).magnitude);
        }
        return distance;
    }

    Transform MakeVehicle(GameObject prefab, Vector3 position, Vector3 size, bool solid)
    {
        var root = new GameObject(solid ? "PedestrianParkedTruck" : "PedestrianApproachingCar"); root.transform.SetParent(transform);
        root.transform.position = roads.TransformPoint(position); root.transform.rotation = roads.rotation * Quaternion.Euler(0, 90, 0);
        // A visual-only clone prevents inherited autonomous scripts and rigidbodies from driving the course actors.
        var model = Instantiate(prefab, root.transform); model.SetActive(false);
        foreach (var behaviour in model.GetComponentsInChildren<MonoBehaviour>(true)) behaviour.enabled = false;
        foreach (var collider in model.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
        foreach (var body in model.GetComponentsInChildren<Rigidbody>(true)) { body.isKinematic = true; body.detectCollisions = false; }
        model.transform.localPosition = Vector3.zero; model.transform.localRotation = Quaternion.identity; model.SetActive(true);
        var renderers = model.GetComponentsInChildren<Renderer>();
        if (renderers.Length > 0)
        {
            var bounds = renderers[0].bounds; foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            // Root faces +X; its world dimensions are width=length and depth=width.
            float factor = Mathf.Min(size.z / Mathf.Max(bounds.size.x, 0.01f), size.x / Mathf.Max(bounds.size.z, 0.01f));
            model.transform.localScale *= factor;
            bounds = renderers[0].bounds; foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            model.transform.position += root.transform.position - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        }
        var box = root.AddComponent<BoxCollider>(); box.size = size; box.center = Vector3.up * size.y * 0.5f; box.isTrigger = !solid;
        if (solid)
        {
            // The supplied vehicle mesh is a pickup. A full-height closed cargo body makes this a
            // delivery truck and gives the visible occluder the same height as its collision geometry.
            CargoPart(root.transform, new Vector3(0, 2.05f, -1.35f), new Vector3(2.55f, 2.6f, 5.2f), new Color(0.88f, 0.9f, 0.91f));
            CargoPart(root.transform, new Vector3(0, 1.35f, -1.35f), new Vector3(2.58f, 0.35f, 5.23f), new Color(0.05f, 0.3f, 0.4f));
            CargoPart(root.transform, new Vector3(0, 1.9f, -3.98f), new Vector3(0.04f, 2.3f, 0.03f), new Color(0.3f, 0.35f, 0.38f));
        }
        return root.transform;
    }
    void CargoPart(Transform parent, Vector3 position, Vector3 size, Color color)
    {
        var part = GameObject.CreatePrimitive(PrimitiveType.Cube); part.name = "TruckCargoBody";
        part.transform.SetParent(parent, false); part.transform.localPosition = position; part.transform.localScale = size;
        part.GetComponent<Collider>().enabled = false; part.GetComponent<Renderer>().sharedMaterial = Material(color);
    }
    Material Material(Color color, bool unlit = false)
    {
        var material = new Material(Shader.Find(unlit ? "Sprites/Default" : "Standard")); material.color = color;
        materials.Add(material); return material;
    }
    GameObject Box(string name, Vector3 position, Vector3 scale, Material material, bool solid = false)
    {
        var box = GameObject.CreatePrimitive(PrimitiveType.Cube); box.name = name; box.transform.SetParent(transform);
        box.transform.position = roads.TransformPoint(position); box.transform.rotation = roads.rotation; box.transform.localScale = scale;
        box.GetComponent<Renderer>().sharedMaterial = material; box.GetComponent<Collider>().enabled = solid; return box;
    }
    void MakeCrosswalk(float x, bool striped)
    {
        if (striped)
        {
            var white = Material(new Color(0.93f, 0.92f, 0.86f));
            for (float z = 120.9f; z < 129; z += 1.2f) Box("PedestrianZebra", new Vector3(x, 0.09f, z), new Vector3(3.4f, 0.025f, 0.6f), white);
        }
        // Small kerb ramps ensure the existing raised pavements remain walkable with CharacterController.
        var pavement = Material(new Color(0.53f, 0.55f, 0.55f));
        Box("CrossingLanding", new Vector3(x, 0.04f, 130.1f), new Vector3(3.8f, 0.12f, 1.6f), pavement, true);
        Box("CrossingLanding", new Vector3(x, 0.04f, 119.7f), new Vector3(3.8f, 0.12f, 1.6f), pavement, true);
    }
    void MakeSignal()
    {
        var dark = Material(new Color(0.08f, 0.1f, 0.12f));
        redOn = Material(new Color(1, 0.08f, 0.06f), true); greenOn = Material(new Color(0.1f, 1, 0.35f), true); lampOff = Material(new Color(0.1f, 0.12f, 0.12f));
        foreach (float z in new[] { 118.65f, 131.15f })
        {
            Box("PedestrianSignalPole", new Vector3(-32.3f, 1.4f, z), new Vector3(0.12f, 2.8f, 0.12f), dark);
            Box("PedestrianSignalHead", new Vector3(-32.3f, 2.45f, z), new Vector3(0.6f, 0.95f, 0.3f), dark);
            // Two-sided light faces are visible from both crossing approaches.
            foreach (float side in new[] { -0.17f, 0.17f })
            {
                redLamps.Add(Box("PedestrianRed", new Vector3(-32.3f, 2.67f, z + side), new Vector3(0.38f, 0.28f, 0.04f), redOn).GetComponent<Renderer>());
                greenLamps.Add(Box("PedestrianGreen", new Vector3(-32.3f, 2.22f, z + side), new Vector3(0.38f, 0.28f, 0.04f), lampOff).GetComponent<Renderer>());
            }
        }
    }
    void MakeSign(Vector3 point, string text, Color color)
    {
        var root = new GameObject("PedestrianFinishSign"); root.transform.SetParent(transform); root.transform.position = roads.TransformPoint(point);
        root.transform.rotation = roads.rotation * Quaternion.Euler(0, 270, 0);
        var label = root.AddComponent<TextMesh>(); label.text = text; label.fontSize = 60; label.characterSize = 0.12f; label.color = color; label.anchor = TextAnchor.MiddleCenter;
    }
    void OnGUI()
    {
        var old = GUI.matrix; float scale = Mathf.Max(0.7f, Screen.height / 900f); GUI.matrix = Matrix4x4.Scale(Vector3.one * scale);
        float width = Screen.width / scale, height = Screen.height / scale;
        var title = new GUIStyle(GUI.skin.label) { fontSize = 23, wordWrap = true, normal = { textColor = Color.white } };
        var body = new GUIStyle(title) { fontSize = 16 };
        GUI.Box(new Rect(22, 20, Mathf.Min(width - 44, 680), 148), GUIContent.none);
        GUI.Label(new Rect(40, 30, 620, 34), "BUP / YAYA   ·   " + (Finished ? "Oturum sonu" : "Güzergâh " + Mathf.Min(Stage + 1, CrossingCount) + "/" + CrossingCount), title);
        GUI.Label(new Rect(40, 70, Mathf.Min(width - 90, 610), 60), message, body);
        GUI.Label(new Rect(40, 133, 620, 30), "WASD: yürü  ·  Fare: bak  ·  P: telefon  ·  Tab: imleç  ·  Esc: bitir", body);
        if (notificationVisible && !phone) GUI.Box(new Rect(width - 330, 30, 300, 80), "Yeni mesaj\nP tuşuyla telefonu açabilirsin.");
        if (phone && !Finished)
        {
            GUI.Box(new Rect(width - 330, height - 440, 290, 400), GUIContent.none);
            GUI.Label(new Rect(width - 310, height - 420, 250, 50), "MESAJLAR", title);
            GUI.Label(new Rect(width - 310, height - 350, 245, 160), "Müsait olduğunda yanıt verir misin?\n\nBoşluk: yanıt ver\nP: telefonu kapat", body);
        }
        if (Finished) GUI.Label(new Rect(40, 190, width - 80, 90), results.Count + "/" + CrossingCount + " karşılaşma tamamlandı. Sonuçlar kaydediliyor.\nEnter ile veya birkaç saniye sonra bekleme ekranına dönülür.", body);
        else if (Cursor.lockState != CursorLockMode.Locked && GUI.Button(new Rect(width / 2 - 140, height / 2 - 25, 280, 50), "Yürümeye devam et")) LockCursor(true);
        GUI.matrix = old;
    }
}
