using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Pause lewat ESC.
///   - ESC ditekan sebentar : buka panel Settings yang sudah ada (milik MainMenuController) di atas layar gelap,
///                            game berhenti (Time.timeScale = 0). Tekan ESC lagi atau tombol Back untuk lanjut main.
///   - ESC ditahan          : lingkaran kecil di kanan bawah terisi; penuh = keluar game. Dilepas sebelum penuh = batal.
///                            Berlaku di mana saja. Saat pause, lingkaran + teks petunjuk selalu terlihat supaya pemain tahu.
///
/// Layar gelap dan UI keluar dibuat otomatis lewat kode, jadi tidak ada yang perlu disusun manual di scene.
/// Pasang script ini di satu GameObject di scene Prototype (mis. GameObject kosong "PauseMenu").
///
/// Pause TIDAK aktif saat menu utama, intro cutscene, dan ending (tahan ESC untuk keluar tetap jalan).
/// Saat pause saat dialog/encounter, status input dan kursor dipulihkan persis seperti sebelumnya.
/// </summary>
[DefaultExecutionOrder(200)]   // setelah MainMenuController
public class PauseMenuController : MonoBehaviour
{
    /// <summary>true selama game di-pause. Dipakai script lain untuk mengabaikan input (klik/tombol) saat pause.</summary>
    public static bool IsPaused { get; private set; }

    [Header("Referensi (kosong = dicari otomatis di scene)")]
    [SerializeField] private MainMenuController mainMenu;
    [SerializeField] private IntroCutscene introCutscene;
    [SerializeField] private EndingSequence endingSequence;

    [Header("Tombol")]
    [SerializeField] private Key pauseKey = Key.Escape;
    [Tooltip("Ditekan lebih singkat dari ini = dianggap 'tap' (buka/tutup Settings). Lebih lama = mulai menghitung keluar game.")]
    [SerializeField, Min(0.05f)] private float tapMaxDuration = 0.25f;
    [Tooltip("Lama menahan (setelah lewat batas tap) sampai game benar-benar keluar.")]
    [SerializeField, Min(0.2f)] private float holdToQuitDuration = 1.2f;

    [Header("Layar gelap saat pause")]
    [SerializeField] private Color dimColor = new Color(0f, 0f, 0f, 0.7f);
    [Tooltip("Sort Order HUDCanvas selama pause. Harus lebih tinggi dari canvas lain (TrustScreenUI = 10, EndingCanvas = 95).")]
    [SerializeField] private int pausedCanvasSortOrder = 100;

    [Header("UI tahan-untuk-keluar (dibuat otomatis, kanan bawah)")]
    [SerializeField] private string quitHintText = "Tahan untuk keluar";
    [SerializeField] private string keyLabelText = "ESC";
    [Tooltip("Ukuran teks petunjuk di sebelah lingkaran (satuan canvas 1920x1080).")]
    [SerializeField, Min(6f)] private float hintFontSize = 20f;
    [Tooltip("Ukuran tulisan 'ESC' di tengah lingkaran.")]
    [SerializeField, Min(6f)] private float keyFontSize = 18f;
    [Tooltip("Jarak antara teks petunjuk dan lingkaran.")]
    [SerializeField, Min(0f)] private float hintGap = 14f;
    [Tooltip("Diameter lingkaran (satuan canvas 1920x1080).")]
    [SerializeField, Min(24f)] private float quitCircleSize = 72f;
    [Tooltip("Jarak lingkaran dari tepi kanan dan bawah layar.")]
    [SerializeField] private Vector2 quitCircleMargin = new Vector2(56f, 52f);
    [Tooltip("Kosong = font default TMP. Isi dengan font yang sama dengan UI lain (mis. AlegreyaSans-Bold SDF).")]
    [SerializeField] private TMP_FontAsset font;
    [Tooltip("Harus lebih tinggi dari Sort Order pause di atas supaya UI ini selalu paling depan.")]
    [SerializeField] private int quitCanvasSortOrder = 200;

    private PlayerInputReader _input;
    private Canvas _hudCanvas;          // canvas tempat panel Settings berada (HUDCanvas)

    // UI buatan kode
    private RectTransform _dim;
    private GameObject _quitCanvasObject;
    private GameObject _quitRoot;
    private Image _quitFill;

    // Tombol ESC
    private bool _keyDown;
    private float _pressTime;

    // Status yang disimpan saat pause lalu dipulihkan saat lanjut
    private bool _prevGameplayEnabled;
    private CursorLockMode _prevCursorLock;
    private bool _prevCursorVisible;
    private float _prevTimeScale = 1f;
    private int _prevCanvasOrder;
    private int _prevMenuSibling;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => IsPaused = false;

    // ---------- Siklus hidup ----------

    private void Awake()
    {
        if (mainMenu == null) mainMenu = FindFirstObjectByType<MainMenuController>();
        if (introCutscene == null) introCutscene = FindFirstObjectByType<IntroCutscene>();
        if (endingSequence == null) endingSequence = FindFirstObjectByType<EndingSequence>();
    }

    private void Start()
    {
        _input = FindFirstObjectByType<PlayerInputReader>();

        if (mainMenu != null)
        {
            Canvas parentCanvas = mainMenu.GetComponentInParent<Canvas>();
            if (parentCanvas != null) _hudCanvas = parentCanvas.rootCanvas;
            mainMenu.InGameSettingsClosed += OnSettingsClosed;
        }
        else
        {
            Debug.LogWarning($"{name}: MainMenuController tidak ditemukan, ESC tidak bisa membuka Settings " +
                             "(tahan ESC untuk keluar tetap jalan).", this);
        }

        if (_input == null) Debug.LogWarning($"{name}: PlayerInputReader tidak ditemukan, pause dinonaktifkan.", this);

        BuildDim();
        BuildQuitUi();
    }

    private void OnDestroy()
    {
        if (mainMenu != null) mainMenu.InGameSettingsClosed -= OnSettingsClosed;

        if (_quitCanvasObject != null) Destroy(_quitCanvasObject);

        // Jangan biarkan game macet di timeScale 0 kalau scene berganti saat pause.
        if (IsPaused)
        {
            IsPaused = false;
            Time.timeScale = _prevTimeScale;
        }
    }

    // ---------- Input ESC ----------

    private void Update()
    {
        if (IsPaused) KeepPausedState();

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;
        var key = keyboard[pauseKey];

        if (key.wasPressedThisFrame)
        {
            _keyDown = true;
            _pressTime = Time.unscaledTime;
        }

        if (!_keyDown) return;

        // unscaledTime: timeScale = 0 saat pause, tapi hitungan tahan harus tetap jalan.
        float held = Time.unscaledTime - _pressTime;

        if (key.isPressed)
        {
            if (held < tapMaxDuration) return;

            float progress = Mathf.Clamp01((held - tapMaxDuration) / holdToQuitDuration);
            ShowQuitHold(progress);

            if (progress >= 1f)
            {
                _keyDown = false;
                EndQuitHold();
                QuitGame();
            }
            return;
        }

        // Tombol dilepas
        _keyDown = false;
        EndQuitHold();
        if (held < tapMaxDuration) TogglePause();   // tap singkat; kalau sudah sempat tahan lama = batal keluar
    }

    // ---------- Pause / lanjut ----------

    private void TogglePause()
    {
        if (IsPaused) Resume();
        else if (CanPause()) Pause();
    }

    private bool CanPause()
    {
        if (_input == null || mainMenu == null) return false;
        if (mainMenu.IsMenuPhase) return false;                                       // menu utama / transisi Start
        if (introCutscene != null && introCutscene.IsRunning) return false;           // intro cutscene
        if (endingSequence != null && endingSequence.HasStarted) return false;        // ending
        return true;
    }

    private void Pause()
    {
        // Simpan kondisi sekarang supaya bisa dipulihkan persis (dialog/encounter punya status input & kursor sendiri).
        _prevGameplayEnabled = _input.GameplayEnabled;
        _prevCursorLock = Cursor.lockState;
        _prevCursorVisible = Cursor.visible;
        _prevTimeScale = Time.timeScale;

        IsPaused = true;
        Time.timeScale = 0f;
        _input.SetGameplayEnabled(false);   // gerak/look/interact terkunci, kursor bebas

        // Naikkan HUDCanvas di atas semua canvas, lalu: layar gelap -> Settings (urutan sibling: yang terakhir paling depan).
        if (_hudCanvas != null)
        {
            _prevCanvasOrder = _hudCanvas.sortingOrder;
            _hudCanvas.sortingOrder = pausedCanvasSortOrder;
        }

        _prevMenuSibling = mainMenu.transform.GetSiblingIndex();
        if (_dim != null)
        {
            _dim.gameObject.SetActive(true);
            _dim.SetAsLastSibling();
        }
        mainMenu.transform.SetAsLastSibling();

        mainMenu.OpenSettingsInGame();
        ShowQuitHold(0f);   // petunjuk "tahan ESC untuk keluar" tampil selama pause
    }

    public void Resume()
    {
        if (!IsPaused) return;
        IsPaused = false;   // dulu, supaya OnSettingsClosed() yang dipicu CloseSettingsInGame() tidak masuk dua kali

        mainMenu.CloseSettingsInGame();   // simpan setelan + sembunyikan panel
        if (_quitRoot != null) _quitRoot.SetActive(false);

        if (_dim != null) _dim.gameObject.SetActive(false);
        mainMenu.transform.SetSiblingIndex(_prevMenuSibling);
        if (_hudCanvas != null) _hudCanvas.sortingOrder = _prevCanvasOrder;

        Time.timeScale = _prevTimeScale;

        if (_prevGameplayEnabled)
        {
            _input.SetGameplayEnabled(true);   // kunci kursor lagi
        }
        else
        {
            // Sedang dialog/encounter: biarkan input tetap terkunci dan kembalikan kursor seperti semula.
            _input.SetGameplayEnabled(false, updateCursor: false);
            Cursor.lockState = _prevCursorLock;
            Cursor.visible = _prevCursorVisible;
        }
    }

    // Tombol Back di panel Settings.
    private void OnSettingsClosed()
    {
        if (IsPaused) Resume();
    }

    // Selama pause, script lain (akhir dialog, camera focus) bisa saja membuka input / mengunci kursor lagi.
    private void KeepPausedState()
    {
        if (_input == null) return;

        if (_input.GameplayEnabled)
        {
            _prevGameplayEnabled = true;       // sistem itu memang ingin gameplay jalan; terapkan nanti saat lanjut
            _input.SetGameplayEnabled(false);
        }

        if (Cursor.lockState != CursorLockMode.None || !Cursor.visible) _input.SetCursorFree(true);
    }

    // ---------- Keluar game ----------

    private void QuitGame()
    {
        PlayerPrefs.Save();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void ShowQuitHold(float progress)
    {
        if (_quitRoot == null) return;
        if (!_quitRoot.activeSelf) _quitRoot.SetActive(true);
        if (_quitFill != null) _quitFill.fillAmount = progress;
    }

    // Tombol dilepas / batal: saat pause kembali ke kondisi kosong (petunjuk tetap tampil), saat main disembunyikan.
    private void EndQuitHold()
    {
        if (_quitRoot == null) return;
        if (IsPaused) ShowQuitHold(0f);
        else _quitRoot.SetActive(false);
    }

    // ---------- UI buatan kode ----------

    private void BuildDim()
    {
        if (_hudCanvas == null) return;

        _dim = CreateRect("PauseDim", _hudCanvas.transform);
        Stretch(_dim);

        Image image = _dim.gameObject.AddComponent<Image>();
        image.color = dimColor;
        image.raycastTarget = true;   // menahan klik ke UI di belakangnya (tombol encounter, dll.)

        _dim.gameObject.SetActive(false);
    }

    private void BuildQuitUi()
    {
        // Canvas sendiri (root, tidak jadi anak GameObject ini) di paling depan, supaya terlihat juga di atas
        // encounter/ending, tidak ikut layar gelap, dan tetap benar walau script ini ditaruh di dalam sebuah Canvas.
        GameObject canvasObject = new GameObject("QuitHoldCanvas", typeof(Canvas), typeof(CanvasScaler));
        _quitCanvasObject = canvasObject;

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = quitCanvasSortOrder;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;   // sama dengan HUDCanvas (1920x1080)
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        // Root di kanan bawah: [teks petunjuk]  (O)
        RectTransform root = CreateRect("QuitHold", canvasObject.transform);
        root.anchorMin = root.anchorMax = new Vector2(1f, 0f);
        root.pivot = new Vector2(1f, 0f);
        root.anchoredPosition = new Vector2(-quitCircleMargin.x, quitCircleMargin.y);
        root.sizeDelta = new Vector2(420f, quitCircleSize);

        // Lingkaran
        RectTransform circle = CreateRect("Circle", root);
        circle.anchorMin = circle.anchorMax = new Vector2(1f, 0.5f);
        circle.pivot = new Vector2(1f, 0.5f);
        circle.anchoredPosition = Vector2.zero;
        circle.sizeDelta = new Vector2(quitCircleSize, quitCircleSize);

        float ringThickness = Mathf.Max(4f, quitCircleSize * 0.09f);
        Sprite discSprite = CreateCircleSprite(128, 0f);                                  // cakram penuh
        Sprite ringSprite = CreateCircleSprite(128, 128f * (ringThickness / quitCircleSize));   // cincin

        AddCircleImage(circle, "Disc", discSprite, new Color(0f, 0f, 0f, 0.55f));
        AddCircleImage(circle, "Track", ringSprite, new Color(1f, 1f, 1f, 0.25f));
        _quitFill = AddCircleImage(circle, "Fill", ringSprite, Color.white);
        _quitFill.type = Image.Type.Filled;
        _quitFill.fillMethod = Image.FillMethod.Radial360;
        _quitFill.fillOrigin = (int)Image.Origin360.Top;
        _quitFill.fillClockwise = true;
        _quitFill.fillAmount = 0f;

        // Tulisan tombol di tengah lingkaran
        RectTransform keyRect = CreateRect("KeyLabel", circle);
        Stretch(keyRect);
        TextMeshProUGUI keyLabel = keyRect.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) keyLabel.font = font;
        keyLabel.text = keyLabelText;
        keyLabel.fontSize = keyFontSize;
        keyLabel.alignment = TextAlignmentOptions.Center;
        keyLabel.color = Color.white;
        keyLabel.raycastTarget = false;

        // Teks petunjuk di kiri lingkaran
        RectTransform hintRect = CreateRect("Hint", root);
        hintRect.anchorMin = Vector2.zero;
        hintRect.anchorMax = Vector2.one;
        hintRect.offsetMin = Vector2.zero;
        hintRect.offsetMax = new Vector2(-(quitCircleSize + hintGap), 0f);
        TextMeshProUGUI hint = hintRect.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) hint.font = font;
        hint.text = quitHintText;
        hint.fontSize = hintFontSize;
        hint.alignment = TextAlignmentOptions.MidlineRight;
        hint.color = new Color(1f, 1f, 1f, 0.92f);
        hint.outlineColor = new Color32(0, 0, 0, 255);   // kontur tipis supaya terbaca di latar terang
        hint.outlineWidth = 0.22f;
        hint.raycastTarget = false;

        _quitRoot = root.gameObject;
        _quitRoot.SetActive(false);
    }

    private static Image AddCircleImage(RectTransform parent, string objectName, Sprite sprite, Color color)
    {
        RectTransform rect = CreateRect(objectName, parent);
        Stretch(rect);
        Image image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    // Sprite lingkaran buatan kode (tepi halus). thickness = tebal cincin dalam piksel; 0 = cakram penuh.
    private static Sprite CreateCircleSprite(int size, float thickness)
    {
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };

        float center = (size - 1) * 0.5f;
        float outer = size * 0.5f - 1f;
        float inner = thickness <= 0f ? -1f : outer - thickness;
        Color32[] pixels = new Color32[size * size];

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float distance = Mathf.Sqrt((x - center) * (x - center) + (y - center) * (y - center));
                float alpha = Mathf.Clamp01(outer - distance + 0.5f) * Mathf.Clamp01(distance - inner + 0.5f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply();
        return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    private static RectTransform CreateRect(string objectName, Transform parent)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform));
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        return rect;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }
}
