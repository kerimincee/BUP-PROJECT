using System;
using UnityEngine;

/// <summary>Device-specific, persistent button bindings shared by driving and walking.</summary>
public sealed class G29ButtonBindings : MonoBehaviour
{
    public enum Action { LeftSignal, RightSignal, ClearSignals, Forward, Reverse, Phone, Reply, Horn }
    public static readonly string[] Labels = { "Sol sinyal", "Sağ sinyal", "Sinyali kapat", "İleri vites", "Geri vites", "Telefon", "Mesaja yanıt", "Korna" };
    static readonly int[] Defaults = { 5, 4, 16, 6, 7, 0, 1, 3 };
    static G29ButtonBindings instance;
    readonly int[] buttons = new int[Defaults.Length];
    int joystick, capture = -1, blockedThroughFrame = -1;
    float nextScan;
    bool panel;
    string device = "G29 bağlı değil", message = "Bir işlem seçin, ardından direksiyondaki düğmeye basın.";
    Rect window = new Rect(40, 80, 520, 490);
    CursorLockMode previousLock;
    bool previousVisible;

    public static void Ensure()
    {
        if (instance != null) return;
        var root = new GameObject("G29 button bindings");
        instance = root.AddComponent<G29ButtonBindings>(); DontDestroyOnLoad(root);
    }
    void Awake()
    {
        instance = this;
        for (int i = 0; i < buttons.Length; i++) buttons[i] = Mathf.Clamp(PlayerPrefs.GetInt("BUP.G29.Button." + i, Defaults[i]), -1, 19);
        // Sanitize old/manual preferences into one action per button.
        for (int i = 0; i < buttons.Length; i++) for (int j = 0; j < i; j++)
            if (buttons[i] >= 0 && buttons[i] == buttons[j]) buttons[i] = -1;
        Scan();
    }
    void Scan()
    {
        int previous = joystick; joystick = 0; device = "G29 bağlı değil — klavye kullanılabilir";
        var names = Input.GetJoystickNames();
        for (int i = 0; i < names.Length && i < 8; i++)
            if (!string.IsNullOrEmpty(names[i]) && names[i].ToUpperInvariant().Contains("G29"))
            { joystick = i + 1; device = names[i]; break; }
        if (previous != joystick) capture = -1;
        nextScan = Time.unscaledTime + 1f;
    }
    public static KeyCode ButtonKey(int joystickSlot, int button)
    {
        if (joystickSlot < 1 || joystickSlot > 8 || button < 0 || button > 19) return KeyCode.None;
        return (KeyCode)((int)KeyCode.Joystick1Button0 + (joystickSlot - 1) * 20 + button);
    }
    public static void AssignUnique(int[] mapping, int action, int button)
    {
        if (action < 0 || action >= mapping.Length || button < -1 || button > 19) throw new ArgumentOutOfRangeException();
        for (int i = 0; i < mapping.Length; i++) if (i != action && button >= 0 && mapping[i] == button) mapping[i] = -1;
        mapping[action] = button;
    }
    public static string Hint(Action action, string keyboard)
    {
        if (instance == null || instance.joystick == 0 || instance.buttons[(int)action] < 0) return keyboard;
        return keyboard + " / G29 düğme " + (instance.buttons[(int)action] + 1);
    }
    public static bool InputSuppressed => instance != null && (instance.panel || Time.frameCount <= instance.blockedThroughFrame);
    public static bool Pressed(Action action)
    {
        if (InputSuppressed) return false;
        bool keyboard = action == Action.LeftSignal ? Input.GetKeyDown(KeyCode.Q) || Input.GetKeyDown(KeyCode.Delete)
            : action == Action.RightSignal ? Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.PageDown)
            : action == Action.ClearSignals ? Input.GetKeyDown(KeyCode.Alpha2)
            : action == Action.Forward ? Input.GetKeyDown(KeyCode.F) || Input.GetKeyDown(KeyCode.End)
            : action == Action.Reverse ? Input.GetKeyDown(KeyCode.R) || Input.GetKeyDown(KeyCode.Home)
            : action == Action.Phone ? Input.GetKeyDown(KeyCode.P) : action == Action.Horn ? Input.GetKeyDown(KeyCode.H) : Input.GetKeyDown(KeyCode.Space);
        if (keyboard || instance == null) return keyboard;
        var key = ButtonKey(instance.joystick, instance.buttons[(int)action]);
        return key != KeyCode.None && Input.GetKeyDown(key);
    }
    void Close()
    {
        panel = false; capture = -1; blockedThroughFrame = Time.frameCount + 1;
        Cursor.lockState = previousLock; Cursor.visible = previousVisible;
    }
    void Update()
    {
        if (Time.unscaledTime >= nextScan) Scan();
        if (Input.GetKeyDown(KeyCode.F9))
        {
            if (panel) Close();
            else
            {
                panel = true; previousLock = Cursor.lockState; previousVisible = Cursor.visible;
                Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            }
        }
        if (!panel) return;
        if (Input.GetKeyDown(KeyCode.Escape)) { if (capture >= 0) capture = -1; else Close(); return; }
        if (capture < 0 || joystick == 0) return;
        for (int button = 0; button < 20; button++) if (Input.GetKeyDown(ButtonKey(joystick, button)))
        {
            AssignUnique(buttons, capture, button); Save();
            message = Labels[capture] + " → Düğme " + (button + 1) + " kaydedildi. Aynı düğmenin eski ataması kaldırıldı.";
            capture = -1; blockedThroughFrame = Time.frameCount + 1; break;
        }
    }
    void Save()
    {
        for (int i = 0; i < buttons.Length; i++) PlayerPrefs.SetInt("BUP.G29.Button." + i, buttons[i]);
        PlayerPrefs.Save();
    }
    void OnGUI()
    {
        if (!panel) return;
        window.width = Mathf.Min(520, Screen.width - 10); window.height = Mathf.Min(490, Screen.height - 10);
        window.x = Mathf.Clamp(window.x, 0, Mathf.Max(0, Screen.width - window.width));
        window.y = Mathf.Clamp(window.y, 0, Mathf.Max(0, Screen.height - window.height));
        window = GUI.Window(GetInstanceID(), window, DrawWindow, "G29 düğme atamaları · F9");
    }
    void DrawWindow(int id)
    {
        GUILayout.Label(device);
        GUILayout.Label(message, new GUIStyle(GUI.skin.label) { wordWrap = true });
        GUILayout.Label("Düğme numaraları 1'den başlar. Atarken oyun eylemleri çalışmaz.");
        for (int i = 0; i < buttons.Length; i++)
        {
            GUILayout.BeginHorizontal(); GUILayout.Label(Labels[i], GUILayout.Width(155));
            GUI.enabled = joystick != 0;
            if (GUILayout.Button(capture == i ? "Düğmeye basın… (Esc: iptal)" : buttons[i] < 0 ? "Atanmamış · Ata" : "Düğme " + (buttons[i] + 1) + " · Değiştir")) capture = i;
            GUI.enabled = true;
            if (GUILayout.Button("Sil", GUILayout.Width(45))) { buttons[i] = -1; capture = -1; Save(); }
            GUILayout.EndHorizontal();
        }
        GUILayout.Label("Sinyale tekrar basınca kapanır. Vitesler ileri/geri yön seçer.\nKlavye: Q/E sinyal · 2 kapat · F/R vites · P telefon · Boşluk yanıt · H korna.", new GUIStyle(GUI.skin.label) { wordWrap = true });
        if (GUILayout.Button("Varsayılan düğmelere dön")) { Array.Copy(Defaults, buttons, Defaults.Length); capture = -1; Save(); }
        if (GUILayout.Button("Kaydet ve kapat")) { Save(); Close(); }
        GUI.DragWindow(new Rect(0, 0, window.width, 22));
    }
}
