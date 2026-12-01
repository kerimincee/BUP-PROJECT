using UnityEngine;
using VehicleBehaviour;

/// <summary>Dedicated raw G29 axis; keyboard and other controllers retain their existing mapping.</summary>
public sealed class G29SteeringProfile : MonoBehaviour
{
    const string Prefix = "BUP.G29.";
    WheelVehicle vehicle;
    int joystick;
    bool acceleratorReady, brakeReady;
    float nextScan, raw;
    float degrees = 900f, gain = 1f, deadzone = 0.02f;
    bool inverted, panel, enabledProfile = true;
    string device = "G29 bulunamadı";
    Rect window = new Rect(20, 180, 420, 420);

    void Awake()
    {
        vehicle = GetComponent<WheelVehicle>();
        degrees = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "Degrees", 900), 180, 900);
        gain = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "Gain", 1), 0.6f, 1.4f);
        deadzone = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "Deadzone", 0.02f), 0, 0.1f);
        inverted = PlayerPrefs.GetInt(Prefix + "Invert", 0) != 0;
        enabledProfile = PlayerPrefs.GetInt(Prefix + "Enabled", 1) != 0;
        Scan();
    }
    void Scan()
    {
        int previousJoystick = joystick;
        joystick = 0; device = "G29 bulunamadı — standart kontrol etkin";
        var names = Input.GetJoystickNames();
        for (int i = 0; i < names.Length && i < 8; i++)
            if (!string.IsNullOrEmpty(names[i]) && names[i].ToUpperInvariant().Contains("G29"))
            { joystick = i + 1; device = names[i]; break; }
        if (joystick != previousJoystick) acceleratorReady = brakeReady = false;
        nextScan = Time.unscaledTime + 2f;
    }
    void Update()
    {
        if (vehicle == null || !vehicle.IsPlayer) return;
        if (Time.unscaledTime >= nextScan) Scan();
        if (Input.GetKeyDown(KeyCode.F8)) panel = !panel;
    }
    public static float Map(float rawValue, float dead, float sensitivity, bool invert)
    {
        if (float.IsNaN(rawValue) || float.IsInfinity(rawValue)) return 0;
        float x = Mathf.Clamp(rawValue, -1, 1) * (invert ? -1 : 1);
        float magnitude = Mathf.Max(0, Mathf.Abs(x) - dead) / (1 - Mathf.Clamp(dead, 0, 0.1f));
        return Mathf.Clamp(Mathf.Sign(x) * magnitude * sensitivity, -1, 1);
    }
    public bool TryReadPedals(out float accelerator, out float brake)
    {
        accelerator = brake = 0f;
        if (joystick == 0) return false;
        // These inverted DirectInput axes read -1 at rest and +1 fully pressed.
        float rawAccelerator = Input.GetAxisRaw("BupG29Accelerator" + joystick);
        float rawBrake = Input.GetAxisRaw("BupG29Brake" + joystick);
        // An unread axis can initially report zero. Wait for each released pedal before using it.
        acceleratorReady |= rawAccelerator <= -0.90f;
        brakeReady |= rawBrake <= -0.90f;
        if (acceleratorReady) accelerator = Mathf.InverseLerp(-0.96f, 0.96f, rawAccelerator);
        if (brakeReady) brake = Mathf.InverseLerp(-0.96f, 0.96f, rawBrake);
        return true;
    }

    public bool TryRead(out float normalized, out float visualDegrees)
    {
        normalized = visualDegrees = 0;
        if (!enabledProfile || joystick == 0) return false;
        raw = Input.GetAxisRaw("BupG29Steering" + joystick);
        normalized = Map(raw, deadzone, gain, inverted);
        // The visual wheel follows physical travel, even when road-wheel sensitivity is adjusted.
        visualDegrees = -raw * (inverted ? -1 : 1) * degrees * 0.5f;
        return true;
    }
    void Save()
    {
        PlayerPrefs.SetFloat(Prefix + "Degrees", degrees); PlayerPrefs.SetFloat(Prefix + "Gain", gain);
        PlayerPrefs.SetFloat(Prefix + "Deadzone", deadzone); PlayerPrefs.SetInt(Prefix + "Invert", inverted ? 1 : 0);
        PlayerPrefs.SetInt(Prefix + "Enabled", enabledProfile ? 1 : 0); PlayerPrefs.Save();
    }
    void OnGUI()
    {
        if (!panel || vehicle == null || !vehicle.IsPlayer) return;
        window.x = Mathf.Clamp(window.x, 0, Mathf.Max(0, Screen.width - window.width));
        window.y = Mathf.Clamp(window.y, 0, Mathf.Max(0, Screen.height - window.height));
        window = GUI.Window(GetInstanceID(), window, DrawWindow, "G29 direksiyon ayarları · F8");
    }
    void DrawWindow(int id)
    {
        GUILayout.Label(device);
        if (Mathf.Abs(vehicle.Speed) > 1f)
        {
            GUILayout.Label("Ayarları değiştirmek için aracı durdurun.");
            if (GUILayout.Button("Kapat")) panel = false;
            GUI.DragWindow(new Rect(0, 0, 420, 22)); return;
        }
        bool oldEnabled = enabledProfile, oldInverted = inverted;
        float oldDegrees = degrees, oldGain = gain, oldDeadzone = deadzone;
        enabledProfile = GUILayout.Toggle(enabledProfile, "G29 için doğrusal direksiyon profili");
        GUILayout.Label("Dönüş aralığı: " + degrees.ToString("0") + "° (G HUB ile aynı olmalı)");
        GUILayout.BeginHorizontal();
        foreach (float preset in new[] { 540f, 720f, 900f })
            if (GUILayout.Button(preset + "°")) degrees = preset;
        GUILayout.EndHorizontal();
        GUILayout.Label("Tepki çarpanı: " + gain.ToString("0.00") + " · Başlangıç: 1,00");
        gain = GUILayout.HorizontalSlider(gain, 0.6f, 1.4f);
        GUILayout.Label("Merkez ölü bölgesi: %" + (deadzone * 100).ToString("0"));
        deadzone = GUILayout.HorizontalSlider(deadzone, 0, 0.1f);
        inverted = GUILayout.Toggle(inverted, "Dönüş yönünü ters çevir");
        GUILayout.Label("Ham giriş: " + raw.ToString("0.000") + " · Görsel açı: " + (raw * degrees / 2).ToString("0") + "°");
        GUILayout.Label("G HUB: 900° / hassasiyet 50 ile başlayın.\nFiziksel sertlik G HUB merkezleme yayı ayarından gelir.\nBu oyun G29 motoruna force feedback komutu göndermez.");
        if (GUILayout.Button("Önerilen ayarlara dön")) { degrees = 900; gain = 1; deadzone = 0.02f; inverted = false; enabledProfile = true; }
        if (GUILayout.Button("Kaydet ve kapat")) { Save(); panel = false; }
        if (oldEnabled != enabledProfile || oldInverted != inverted || oldDegrees != degrees || oldGain != gain || oldDeadzone != deadzone) Save();
        GUI.DragWindow(new Rect(0, 0, 420, 22));
    }
}
