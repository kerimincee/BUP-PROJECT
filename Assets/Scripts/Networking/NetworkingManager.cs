using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

//logic entry point 
// - presents main menu
// - updates client/host logic
public class NetworkingManager : MonoBehaviour
{
    [System.Serializable]
    public class ExperimentParameter
    {
        public string name;
        public string value;
    }

    [System.Serializable]
    public class Trial
    {
        public int experimentIndex;
        public int roleIndex;
        public PlayerSystem.InputMode InputMode;
        public ExperimentParameter [] experimentParameters;
        public float recordingStartTime;
        public float recordingDuration;
    }

    public static NetworkingManager Instance
    {
        get;
        private set;
    }

    NetworkSystem _netSystem;
    LevelManager _levelManager;
    PlayerSystem _playerSystem;
    public PlayerSystem PlayerSystem => _playerSystem;
    WorldLogger _logger;
    WorldLogger _fixedLogger;
    LogConverter _logConverter;
    public float RealtimeLogInterval = 0.2f;

    [SerializeField]
    AICarSyncSystem _aiCarSystem;
    public ExperimentDefinition[] Experiments;

    void Awake()
    {
        if (Instance == null) {
            Instance = this;
        }
        DontDestroyOnLoad(gameObject);
        _playerSystem = GetComponent<PlayerSystem>();
        _levelManager = new LevelManager(_playerSystem, Experiments);
        _logger = new WorldLogger(_playerSystem, _aiCarSystem);
        _logger.RealtimeLogInterval = RealtimeLogInterval;
        _fixedLogger = new WorldLogger(_playerSystem, _aiCarSystem);
        _logConverter = new LogConverter(_playerSystem.PedestrianPrefab);
    }

    public bool hideGui = false;
    public bool RunTrialSequenceAutomatically;
    public bool recordVideos = false;
    public string participantCode = "";
    Vector2 launchScroll;
    bool showLogTools;
    bool pedestrianRunning;

    static int CurrentTrialIndex;

    void NextTrial()
    {
        if (RemoteDrivingSession.Persistent) { ReturnToWaitingRoom(); return; }
        if (RemoteDrivingSession.Requested) { Application.Quit(); return; }
        CurrentTrialIndex++;
        Destroy(gameObject);
        if (CurrentTrialIndex < trials.Length)
        {
            _netSystem?.Shutdown();
            SceneManager.LoadScene(0);
        } else
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            //Application.Quit();
            NextTrial();
        }
        if (Input.GetKeyDown(KeyCode.Tab))
        {
            hideGui = !hideGui;
        }
        if (_netSystem != null)
        {
            _netSystem.Update();
        }
    }
    void FixedUpdate()
    {
        if (_netSystem != null)
        {
            _netSystem.FixedUpdate();
        }
    }

    public Trial[] trials;

    IEnumerator Start()
    {
        if (!RemoteDrivingSession.Requested) yield break;
        yield return null;
        while (RemoteDrivingSession.Persistent && RemoteDrivingSession.Request == null) yield return null;
        if (RemoteDrivingSession.Request == null) { Application.Quit(2); yield break; }
        if (RemoteDrivingSession.Request.configuration.IsPedestrian)
        {
            pedestrianRunning = true; hideGui = true; RunTrialSequenceAutomatically = false;
            participantCode = RemoteDrivingSession.Request.participant_code;
            yield return SceneManager.LoadSceneAsync("MainScene");
            var course = Resources.Load<GameObject>("PedestrianCourse");
            if (course == null)
            {
                var failed = new DrivingObservationRecorder(participantCode, 50, "pedestrian_route_v1");
                failed.End("interrupted", "Yaya güzergâhı build içinde bulunamadı.");
                Debug.LogError("Yaya güzergâhı build içinde bulunamadı."); ReturnToMainMenu(); yield break;
            }
            Instantiate(course);
            yield break;
        }
        int experimentIndex = Array.FindIndex(Experiments, e => e != null && e.GetComponent<FiveEventDrivingScenario>() != null);
        if (experimentIndex < 0) { Debug.LogError("Bu build uzak şehir deneyini içermiyor."); Application.Quit(3); yield break; }
        int driverRole = Array.FindIndex(Experiments[experimentIndex].Roles, r => r.Name == "Driver");
        if (driverRole < 0) { Debug.LogError("Driver rolü bulunamadı."); Application.Quit(3); yield break; }
        participantCode = RemoteDrivingSession.Request.participant_code;
        hideGui = true;
        RunTrialSequenceAutomatically = false;
        var remoteTrial = new Trial { experimentIndex = experimentIndex, roleIndex = driverRole,
            InputMode = global::PlayerSystem.InputMode.Flat, experimentParameters = new ExperimentParameter[0] };
        var host = new Host(_levelManager, _playerSystem, _aiCarSystem, _logger, _fixedLogger, remoteTrial);
        _netSystem = host;
        host.StartRemote(remoteTrial);
    }

    void ReturnToWaitingRoom()
    {
        FindObjectOfType<PedestrianRouteScenario>()?.EndInterrupted();
        Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        _netSystem?.Shutdown();
        _netSystem = null;
        Time.timeScale = 1f;
        RemoteDrivingSession.Clear();
        // Awake on the replacement scene runs before this object's deferred destruction.
        if (Instance == this) Instance = null;
        Destroy(gameObject);
        SceneManager.LoadScene(0);
    }

    public void ReturnToMainMenu()
    {
        if (RemoteDrivingSession.Persistent) { ReturnToWaitingRoom(); return; }
        if (RemoteDrivingSession.Requested) { Application.Quit(); return; }
        _netSystem?.Shutdown();
        Time.timeScale = 1f;
        Destroy(gameObject);
        SceneManager.LoadScene(0);
    }

    void OnGUI()
    {
        if (pedestrianRunning) return;
        if (RemoteDrivingSession.Persistent && _netSystem == null)
        {
            LaunchMenuGUI.Begin("Simülasyonun başlatılması bekleniyor…", "Simülasyon masaüstü uygulamasından başlatılacak.", 1, ref launchScroll);
            GUILayout.Label(RemoteDrivingSession.Error ?? (RemoteDrivingSession.DirectMode ? CloudSimulationRunner.StatusMessage : "Oyun hazır. Operatörün başlatma komutu bekleniyor."), ProfessionalGUI.Label);
            LaunchMenuGUI.End();
            return;
        }
        if (hideGui)
        {
            if (_netSystem == null)
            {
                if (RunTrialSequenceAutomatically)
                {
                    _netSystem = new Host(_levelManager, _playerSystem, _aiCarSystem, _logger, _fixedLogger, trials[CurrentTrialIndex]);
                }
            } else
            {
                _netSystem.OnGUI(RunTrialSequenceAutomatically);
            }
        }
        else
        {
            if (_netSystem == null)
            {
                LaunchMenuGUI.Begin("Oturumunu başlat", "Yeni bir sürüş oturumu oluştur veya mevcut bir oturuma katıl.", 1, ref launchScroll);
                GUILayout.Label("KATILIMCI KODU", ProfessionalGUI.Section);
                participantCode = GUILayout.TextField(participantCode, 64, LaunchMenuGUI.TextField);
                GUILayout.Label("Örn. P001. Boş bırakırsan oturum için rastgele kod oluşturulur.", ProfessionalGUI.Muted);
                GUILayout.Label("NASIL DEVAM ETMEK İSTERSİN?", ProfessionalGUI.Section);
                GUILayout.Label("Bu bilgisayarda senaryonu seçip sürüşü yönet.", ProfessionalGUI.Muted);

                if (RunTrialSequenceAutomatically || GUILayout.Button("Sürüş oturumu oluştur", LaunchMenuGUI.PrimaryButton))
                {
                    _netSystem = new Host(_levelManager, _playerSystem, _aiCarSystem, _logger, _fixedLogger, trials[CurrentTrialIndex]);
                }
                GUILayout.Space(14f);
                GUILayout.Label("Başka bir bilgisayardaki oturuma bağlan.", ProfessionalGUI.Muted);
                if (!RunTrialSequenceAutomatically && GUILayout.Button("Bir oturuma katıl", LaunchMenuGUI.Button))
                {
                    _netSystem = new Client(_levelManager, _playerSystem, _aiCarSystem, _logger, _fixedLogger);
                }

                GUILayout.Space(12f);
                if (GUILayout.Button(showLogTools ? "Kayıt araçlarını gizle" : "Kayıt araçları", LaunchMenuGUI.Button)) showLogTools = !showLogTools;
                if (showLogTools) _logConverter?.OnGUI();
                LaunchMenuGUI.End();
            }
            else
            {
                _netSystem.OnGUI(RunTrialSequenceAutomatically);
            }
        }
    }

    private void OnDestroy()
    {
        _netSystem?.Shutdown();
        _netSystem = null;

        if (Instance == this)
        {
            Instance = null;
        }
        _logger?.EndLog();
        _fixedLogger?.EndLog();
    }

    internal void StartRecording()
    {
#if UNITY_EDITOR
        if (recordVideos) {
            StartCoroutine(RecordAndRunNextTrial());
        }
#endif
    }

#if UNITY_EDITOR
    public Recorder recorder;
    private IEnumerator RecordAndRunNextTrial()
    {
        var trial = trials[CurrentTrialIndex];
        recorder.Init();
        yield return new WaitForSeconds(trial.recordingStartTime);
        recorder.StartRecording(_levelManager.GetFilename(trial, CurrentTrialIndex));
        yield return new WaitForSeconds(trial.recordingDuration);
        recorder.StopRecording();
        yield return null;
        NextTrial();
    }
#endif

}
