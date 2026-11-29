using System.Collections;
using TrustSystem;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

/// <summary>
/// Urutan ending game. Dua versi, semuanya lewat kode (tanpa Animator/Animation), dan masing-masing berakhir
/// di scene Credits sendiri (ending biasa -> CreditsGood, game over -> CreditsBad):
///
///   ENDING BIASA (PlayGoodEnding): gerbang terbuka, pemain berjalan otomatis ke luar, layar memutih pelan
///   seperti cahaya di ujung Portal 2, musik mereda, lalu langsung memuat scene Credits.
///
///   GAME OVER (PlayGameOver): layar langsung hitam, encounter yang sedang jalan ditutup, lalu selagi hitam
///   Sebastian dipindah ke ambang gerbang dan kamera pemain dipindah ke titik "terduduk" di luar. Layar
///   memudar dari hitam: pemain sudah di luar, mendongak ke Sebastian yang berdiri di pintu. Lalu dialogue penutup
///   (CutsceneDialogue, opsional) -> layar hitam sebentar -> suara keluar (opsional) -> scene Credits.
///
/// Cara pasang:
///   1. Buat GameObject kosong "EndingSequence" dan pasang script ini.
///   2. Isi Good Credits Scene dan Game Over Credits Scene (drag file scene dari Project window) dan, kalau mau
///      dialogue di game over, Ending Dialogue.
///   3. Buat dua objek kosong: "SebastianDoorwayPoint" (di ambang gerbang) dan "SitCameraPoint" (di luar gerbang,
///      rendah setinggi mata orang yang duduk, ARAH PANAH BIRU/Z menghadap Sebastian). Seret ke field-nya.
///      Pilih EndingSequence untuk melihat gizmo kerucut kamera dan titiknya di Scene view.
///   4. Sambungkan event: Pintu Keluar (Door) > On Opened  -> EndingSequence > PlayGoodEnding
///                        SusManager > On Maxed            -> EndingSequence > PlayGameOver
///
/// Hanya satu ending yang jalan per sesi: panggilan kedua diabaikan (mis. Door.Open() saat game over memicu
/// On Opened, tapi tidak akan memulai ending biasa).
/// Suara: volume master dipelankan sampai hening (Fade Audio). Menu utama memulihkannya dari PlayerPrefs saat scene dimuat ulang.
/// Semua Canvas dengan Sort Order di bawah 'Overlay Order' dimatikan selama urutan ini (HUD, prompt, UI encounter).
/// Canvas panel ending buatan sendiri harus bersort order >= Overlay Order (disarankan 100).
/// </summary>
public class EndingSequence : MonoBehaviour
{
    // Harus sama dengan VolumeKey di MainMenuController.
    private const string VolumeKey = "opt_volume";

    [Header("Umum")]
    [Tooltip("Matikan semua Canvas lain (HUD, prompt, sus bar, UI encounter) selama urutan ending.")]
    [SerializeField] private bool hideOtherUi = true;
    [Tooltip("Sort Order layar penutup (putih/hitam). Harus di bawah kotak dialogue ending (95).")]
    [SerializeField] private int overlayOrder = 90;
    [Tooltip("Pelankan SEMUA suara (volume master) sampai hening selama urutan ending. Sengaja bukan per AudioSource: " +
             "SusAudio mengatur volume musik/ambience tiap frame dan akan berebut. Volume dipulihkan MainMenuController saat scene dimuat ulang.")]
    [SerializeField] private bool fadeAudio = true;

    [Header("Scene Credits")]
    [Tooltip("Scene yang dimuat di akhir ENDING BIASA, langsung setelah layar putih (mis. CreditsGood). Seret file " +
             "scene dari Project window. Harus terdaftar di File > Build Settings untuk build.")]
    [SerializeField] private SceneReference goodCreditsScene;
    [Tooltip("Scene yang dimuat di akhir GAME OVER, setelah dialogue dan layar hitam (mis. CreditsBad). Harus " +
             "terdaftar di File > Build Settings untuk build.")]
    [FormerlySerializedAs("creditsScene")]   // isi lama (satu field untuk kedua ending) pindah ke sini
    [SerializeField] private SceneReference gameOverCreditsScene;

    [Header("Ending biasa: cahaya putih")]
    [Tooltip("Jeda setelah gerbang mulai terbuka sebelum pemain berjalan. Samakan dengan 'Open Duration' di Door.")]
    [SerializeField, Min(0f)] private float waitAfterGateOpen = 1f;
    [Tooltip("Titik-titik yang dilewati pemain, berurutan. Titik pertama = di luar gerbang. Kosong = pemain diam.")]
    [SerializeField] private Transform[] walkTargets;
    [SerializeField, Min(0.1f)] private float walkSpeed = 1.6f;
    [SerializeField, Min(0.01f)] private float stopDistance = 0.2f;
    [SerializeField, Min(10f)] private float turnSpeed = 120f;
    [SerializeField, Min(1f)] private float walkTimeout = 8f;
    [Tooltip("Lama layar memutih penuh.")]
    [SerializeField, Min(0.1f)] private float whiteDuration = 3.5f;
    [Tooltip("Kurva putihnya: sumbu X = waktu, sumbu Y = seberapa putih (0-1). Landai di awal lalu cepat = silau mendadak.")]
    [SerializeField] private AnimationCurve whiteCurve = new AnimationCurve(
        new Keyframe(0f, 0f, 0f, 0.2f), new Keyframe(0.7f, 0.35f, 1.2f, 1.2f), new Keyframe(1f, 1f, 3f, 0f));
    [SerializeField] private Color whiteColor = new Color(1f, 0.99f, 0.96f, 1f);
    [Tooltip("Putih penuh ditahan sebentar sebelum layar ending.")]
    [SerializeField, Min(0f)] private float whiteHold = 1f;
    [Tooltip("Opsional: lampu di luar gerbang yang makin terang selama layar memutih.")]
    [SerializeField] private Light exitLight;
    [SerializeField, Min(0f)] private float exitLightPeak = 8f;

    [Header("Game over: terduduk di luar pintu")]
    [Tooltip("Sebastian (NPC_Concierge). Dipindah ke Doorway Point saat layar hitam.")]
    [SerializeField] private Transform sebastian;
    [Tooltip("Tempat Sebastian berdiri: di ambang gerbang.")]
    [SerializeField] private Transform doorwayPoint;
    [Tooltip("Pose kamera pemain yang terduduk di luar: rendah, menghadap Sebastian (panah biru/Z).")]
    [SerializeField] private Transform sitCameraPoint;
    [Tooltip("Opsional: gerbang yang dibuka selagi hitam supaya Sebastian terlihat berdiri di pintu yang terbuka.")]
    [SerializeField] private Door gateDoor;
    [Tooltip("Layar hitam ditahan segini lama sebelum memudar. Bagian dari jeda sebelum dialogue.")]
    [SerializeField, Min(0f)] private float blackHold = 1.6f;
    [Tooltip("Lama layar memudar dari hitam ke pemandangan. Bagian dari jeda sebelum dialogue.")]
    [SerializeField, Min(0.1f)] private float revealDuration = 2.5f;
    [Tooltip("Lama pemain menatap Sebastian sebelum dialogue mulai. Ini jeda terbesar sebelum dialogue game over.")]
    [SerializeField, Min(0f)] private float holdAfterReveal = 3f;

    [Header("Game over: dialogue, layar hitam, credits")]
    [Tooltip("Dialogue penutup (komponen CutsceneDialogue), tampil di atas pemandangan Sebastian di pintu. Kosong = tanpa dialogue.")]
    [SerializeField] private CutsceneDialogue endingDialogue;
    [Tooltip("Lama layar berubah dari pemandangan ke hitam setelah dialogue.")]
    [SerializeField, Min(0f)] private float fadeToBlackDuration = 1.2f;
    [Tooltip("Layar hitam ditahan segini lama sebelum scene Credits dimuat.")]
    [SerializeField, Min(0f)] private float creditsBlackHold = 1.5f;

    [Header("Suara ending (satu suara per ending)")]
    [Tooltip("Suara ENDING BIASA. Dibunyikan sekali, saat layar sudah putih penuh. Kosong = tanpa suara.")]
    [SerializeField] private AudioClip goodEndingSound;
    [Tooltip("Suara GAME OVER. Dibunyikan sekali, saat layar mulai menghitam setelah dialogue. Kosong = tanpa suara.")]
    [FormerlySerializedAs("gameOverClip")]
    [SerializeField] private AudioClip gameOverSound;
    [FormerlySerializedAs("exitVolume")]
    [SerializeField, Range(0f, 1f)] private float endingSoundVolume = 1f;
    [Tooltip("Jeda (detik) dari saat layar mulai putih penuh / mulai menghitam sampai suara berbunyi. 0 = langsung. " +
             "Untuk game over, isi sama dengan 'Fade To Black Duration' kalau mau suara baru muncul saat layar sudah hitam penuh.")]
    [FormerlySerializedAs("exitSoundDelay")]
    [SerializeField, Min(0f)] private float endingSoundDelay;
    [Tooltip("Tahan layar sampai suara selesai, supaya tidak terpotong saat scene Credits dimuat.")]
    [FormerlySerializedAs("waitForExitSound")]
    [SerializeField] private bool waitForEndingSound = true;
    [Tooltip("Opsional: AudioSource untuk suara ending. Kosong = dibuat otomatis.")]
    [SerializeField] private AudioSource sfxSource;

    private bool _started;
    private AudioSource _exitSource;   // sfxSource (atau yang dibuat otomatis): suara ending
    private bool _sfxAudible;
    private Canvas _overlayCanvas;
    private Image _overlay;

    private PlayerInputReader _input;
    private PlayerLook _look;
    private CharacterController _controller;
    private PlayerCameraFocus _cameraFocus;

    public bool HasStarted => _started;

    // ---------- Pintu masuk (dipanggil dari UnityEvent) ----------

    /// <summary>Ending biasa. Sambungkan ke Door (gerbang akhir) > On Opened.</summary>
    public void PlayGoodEnding()
    {
        if (_started) return;
        _started = true;
        StartCoroutine(GoodRoutine());
    }

    /// <summary>Game over. Sambungkan ke SusManager > On Maxed.</summary>
    public void PlayGameOver()
    {
        if (_started) return;
        _started = true;
        StartCoroutine(GameOverRoutine());
    }

    [ContextMenu("Tes: ending biasa (saat Play)")]
    private void TestGood()
    {
        if (Application.isPlaying) PlayGoodEnding();
        else Debug.Log("Tes ending hanya jalan saat Play Mode.", this);
    }

    [ContextMenu("Tes: game over (saat Play)")]
    private void TestGameOver()
    {
        if (Application.isPlaying) PlayGameOver();
        else Debug.Log("Tes ending hanya jalan saat Play Mode.", this);
    }

    // ================= ENDING BIASA =================

    private IEnumerator GoodRoutine()
    {
        PreparePlayer();
        EnsureOverlay();
        SetOverlay(whiteColor, 0f);
        HideOtherUi();

        yield return new WaitForSecondsRealtime(waitAfterGateOpen);

        Coroutine walk = StartCoroutine(WalkRoute());
        Coroutine white = StartCoroutine(WhiteRoutine());
        StartCoroutine(FadeOutAudio(whiteDuration));

        yield return walk;
        yield return white;

        // Layar sudah putih penuh: inilah satu-satunya suara ending biasa.
        Coroutine endSound = StartEndingSound(goodEndingSound);

        if (whiteHold > 0f) yield return new WaitForSecondsRealtime(whiteHold);
        if (waitForEndingSound && endSound != null) yield return endSound;

        LoadCredits(goodCreditsScene);   // layar sudah putih penuh: langsung pindah scene
    }

    private IEnumerator WhiteRoutine()
    {
        float lightStart = exitLight != null ? exitLight.intensity : 0f;

        for (float t = 0f; t < whiteDuration; t += Time.unscaledDeltaTime)
        {
            float k = Mathf.Clamp01(whiteCurve.Evaluate(t / whiteDuration));
            SetOverlay(whiteColor, k);
            if (exitLight != null) exitLight.intensity = Mathf.Lerp(lightStart, exitLightPeak, k);
            yield return null;
        }

        SetOverlay(whiteColor, 1f);
        if (exitLight != null) exitLight.intensity = exitLightPeak;
    }

    // Pemain berjalan sendiri melewati titik-titik tujuan (pola yang sama dengan IntroCutscene).
    private IEnumerator WalkRoute()
    {
        if (walkTargets == null || walkTargets.Length == 0)
        {
            Debug.LogWarning($"{name}: 'Walk Targets' kosong, pemain tidak berjalan keluar.", this);
            yield break;
        }

        if (_input == null) yield break;
        Transform body = _input.transform;

        for (int i = 0; i < walkTargets.Length; i++)
        {
            Transform target = walkTargets[i];
            if (target == null) continue;

            for (float elapsed = 0f; elapsed < walkTimeout; elapsed += Time.deltaTime)
            {
                Vector3 toTarget = target.position - body.position;
                toTarget.y = 0f;
                if (toTarget.magnitude <= stopDistance) break;

                Quaternion goal = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
                body.rotation = Quaternion.RotateTowards(body.rotation, goal, turnSpeed * Time.deltaTime);

                Vector3 step = toTarget.normalized * (walkSpeed * Time.deltaTime);
                if (_controller != null) _controller.Move(step);
                else body.position += step;

                // Pandangan pelan-pelan lurus ke depan.
                if (_look != null) _look.Pitch = Mathf.MoveTowards(_look.Pitch, 0f, 40f * Time.deltaTime);

                yield return null;
            }
        }
    }

    // ================= GAME OVER =================

    private IEnumerator GameOverRoutine()
    {
        // Dipanggil dari SusManager.onMaxed, yaitu di tengah TrustNpc.ResolveRoutine. Layar ditutup SEKARANG,
        // pembersihan encounter baru jalan frame berikutnya supaya tidak ikut menghentikan coroutine yang sedang memanggil.
        PreparePlayer();
        EnsureOverlay();
        SetOverlay(Color.black, 1f);
        HideOtherUi();

        StartCoroutine(FadeOutAudio(0.25f));

        yield return null;

        // Tutup encounter yang sedang berjalan: UI hilang, kamera dilepas, input TETAP terkunci.
        TrustNpc[] npcs = FindObjectsByType<TrustNpc>(FindObjectsSortMode.None);
        for (int i = 0; i < npcs.Length; i++) npcs[i].AbortEncounter();

        // Selagi hitam: gerbang dibuka, Sebastian ke ambang pintu, kamera ke titik terduduk di luar.
        if (gateDoor != null) gateDoor.Open();

        if (sebastian != null && doorwayPoint != null) sebastian.position = doorwayPoint.position;
        else Debug.LogWarning($"{name}: 'Sebastian' atau 'Doorway Point' kosong, Sebastian tidak dipindah.", this);

        // Sprite Sebastian biasanya menghadap pivot pemain (badan di dalam), padahal kamera sekarang ada di luar
        // gerbang di Sit Camera Point, jadi sprite akan tampak miring. Arahkan ke titik kamera dan putar seketika
        // selagi layar masih hitam.
        if (sebastian != null && sitCameraPoint != null)
        {
            WorldSpaceSpriteLookAt[] looks = sebastian.GetComponentsInChildren<WorldSpaceSpriteLookAt>(true);
            for (int i = 0; i < looks.Length; i++) looks[i].SetTarget(sitCameraPoint, snap: true);
        }

        bool reached = false;
        if (_cameraFocus != null && sitCameraPoint != null)
        {
            _cameraFocus.FocusOn(sitCameraPoint, () => reached = true);
            for (float t = 0f; !reached && t < 3f; t += Time.unscaledDeltaTime) yield return null;
        }
        else
        {
            Debug.LogWarning($"{name}: 'Sit Camera Point' kosong atau Player tidak punya PlayerCameraFocus, kamera tidak dipindah.", this);
        }

        yield return new WaitForSecondsRealtime(blackHold);

        // Layar memudar dari hitam: pemain sudah di luar, menghadap Sebastian di pintu.
        for (float t = 0f; t < revealDuration; t += Time.unscaledDeltaTime)
        {
            SetOverlay(Color.black, 1f - Mathf.SmoothStep(0f, 1f, t / revealDuration));
            yield return null;
        }
        SetOverlay(Color.black, 0f);

        if (holdAfterReveal > 0f) yield return new WaitForSecondsRealtime(holdAfterReveal);

        yield return GameOverTail();
    }

    // Dialogue (di atas pemandangan) -> layar hitam -> (suara keluar) -> scene Credits.
    private IEnumerator GameOverTail()
    {
        PrepareEndingAudio();

        if (endingDialogue != null) yield return endingDialogue.Play();

        // Satu-satunya suara game over: berbunyi saat layar mulai menghitam (jeda dihitung dari dialogue selesai).
        Coroutine endSound = StartEndingSound(gameOverSound);

        yield return FadeOverlayToBlack();

        if (creditsBlackHold > 0f) yield return new WaitForSecondsRealtime(creditsBlackHold);
        if (waitForEndingSound && endSound != null) yield return endSound;

        LoadCredits(gameOverCreditsScene);
    }

    private IEnumerator FadeOverlayToBlack()
    {
        Color from = _overlay != null ? _overlay.color : new Color(0f, 0f, 0f, 0f);

        for (float t = 0f; t < fadeToBlackDuration; t += Time.unscaledDeltaTime)
        {
            Color c = Color.Lerp(from, Color.black, Mathf.SmoothStep(0f, 1f, t / fadeToBlackDuration));
            SetOverlay(c, c.a);
            yield return null;
        }

        SetOverlay(Color.black, 1f);
    }

    // Mulai suara ending. Null kalau klipnya kosong. Coroutine selesai setelah suara habis.
    private Coroutine StartEndingSound(AudioClip clip)
    {
        if (clip == null) return null;

        GetSfxSource();   // pastikan sumbernya ada dan mengabaikan volume master yang sedang di-fade
        return StartCoroutine(EndingSoundRoutine(clip));
    }

    private IEnumerator EndingSoundRoutine(AudioClip clip)
    {
        if (endingSoundDelay > 0f) yield return new WaitForSecondsRealtime(endingSoundDelay);

        _exitSource.PlayOneShot(clip, endingSoundVolume);
        yield return new WaitForSecondsRealtime(clip.length);
    }

    // Volume master sudah di-fade ke 0 di awal game over. Voice over dialogue harus tetap terdengar,
    // jadi AudioSource-nya mengabaikan volume master dan memakai volume Settings pemain secara manual.
    private void PrepareEndingAudio()
    {
        float userVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, 1f));

        if (endingDialogue != null) MakeAudible(endingDialogue.VoiceSource, userVolume);
    }

    // AudioSource untuk SFX ending. Mengabaikan volume master (yang di-fade ke 0 selama ending) dan memakai
    // volume Settings pemain secara manual. Dibuat otomatis kalau 'Sfx Source' kosong.
    private AudioSource GetSfxSource()
    {
        if (_exitSource == null)
        {
            _exitSource = sfxSource;
            if (_exitSource == null)
            {
                _exitSource = gameObject.AddComponent<AudioSource>();
                _exitSource.playOnAwake = false;
                _exitSource.spatialBlend = 0f;
            }
        }

        if (!_sfxAudible)
        {
            MakeAudible(_exitSource, Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, 1f)));
            _sfxAudible = true;
        }

        return _exitSource;
    }

    private static void MakeAudible(AudioSource source, float userVolume)
    {
        if (source == null) return;
        source.ignoreListenerVolume = true;
        source.volume *= userVolume;
    }

    private void LoadCredits(SceneReference credits)
    {
        if (credits == null || !credits.IsAssigned)
        {
            Debug.LogError($"{name}: scene Credits untuk ending ini belum diisi (Good Credits Scene / " +
                           "Game Over Credits Scene), urutan ending berhenti di layar ini.", this);
            return;
        }

        // Hentikan semua suara scene ini, baru pulihkan volume master (AudioListener.volume bersifat global,
        // kalau dibiarkan 0 scene Credits akan bisu). Kursor dibebaskan kalau Credits punya tombol.
        AudioSource[] sources = FindObjectsByType<AudioSource>(FindObjectsSortMode.None);
        for (int i = 0; i < sources.Length; i++) sources[i].Stop();

        AudioListener.volume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, 1f));
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        credits.Load();
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        goodCreditsScene?.SyncPath();
        gameOverCreditsScene?.SyncPath();
    }
#endif

    // ================= BANTUAN =================

    private void PreparePlayer()
    {
        _input = FindFirstObjectByType<PlayerInputReader>();
        _cameraFocus = FindFirstObjectByType<PlayerCameraFocus>();

        if (_input != null)
        {
            _look = _input.GetComponent<PlayerLook>();
            _controller = _input.GetComponent<CharacterController>();

            // Kunci gerak/interact, kursor disembunyikan sampai layar ending tampil.
            _input.SetGameplayEnabled(false, updateCursor: false);
            _input.SetCursorFree(false);
        }
        else
        {
            Debug.LogWarning($"{name}: PlayerInputReader tidak ditemukan di scene.", this);
        }
    }

    private void HideOtherUi()
    {
        if (!hideOtherUi) return;

        Canvas[] canvases = FindObjectsByType<Canvas>(FindObjectsSortMode.None);
        for (int i = 0; i < canvases.Length; i++)
        {
            Canvas canvas = canvases[i];
            if (canvas == null || canvas == _overlayCanvas) continue;
            if (canvas.sortingOrder >= overlayOrder) continue;   // layar ending (100) tidak disentuh

            canvas.enabled = false;
        }
    }

    private IEnumerator FadeOutAudio(float duration)
    {
        if (!fadeAudio) yield break;

        duration = Mathf.Max(duration, 0.01f);
        float start = AudioListener.volume;

        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            AudioListener.volume = start * (1f - t / duration);
            yield return null;
        }

        AudioListener.volume = 0f;
    }

    // ---------- Layar penutup (putih/hitam, dibuat lewat kode) ----------

    private void EnsureOverlay()
    {
        if (_overlay != null) return;

        GameObject root = new GameObject("EndingOverlay", typeof(RectTransform), typeof(Canvas));
        root.layer = LayerMask.NameToLayer("UI");
        root.transform.SetParent(transform, false);

        _overlayCanvas = root.GetComponent<Canvas>();
        _overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _overlayCanvas.sortingOrder = overlayOrder;

        GameObject fill = new GameObject("Fill", typeof(RectTransform), typeof(Image));
        fill.layer = LayerMask.NameToLayer("UI");
        RectTransform rect = (RectTransform)fill.transform;
        rect.SetParent(root.transform, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        _overlay = fill.GetComponent<Image>();
        _overlay.raycastTarget = false;
        _overlay.color = new Color(0f, 0f, 0f, 0f);
    }

    private void SetOverlay(Color color, float alpha)
    {
        if (_overlay == null) return;
        _overlay.color = new Color(color.r, color.g, color.b, Mathf.Clamp01(alpha));
    }

    // ---------- Gizmo ----------

    private void OnDrawGizmosSelected()
    {
        if (walkTargets != null)
        {
            Gizmos.color = Color.green;
            Vector3 previous = Vector3.zero;
            bool hasPrevious = false;
            for (int i = 0; i < walkTargets.Length; i++)
            {
                if (walkTargets[i] == null) continue;
                Gizmos.DrawSphere(walkTargets[i].position, 0.1f);
                if (hasPrevious) Gizmos.DrawLine(previous, walkTargets[i].position);
                previous = walkTargets[i].position;
                hasPrevious = true;
            }
        }

        if (doorwayPoint != null)
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawLine(doorwayPoint.position, doorwayPoint.position + Vector3.up * 2f);
            Gizmos.DrawWireSphere(doorwayPoint.position + Vector3.up, 0.35f);
        }

        if (sitCameraPoint != null)
        {
            Camera cam = Camera.main;
            Gizmos.color = Color.cyan;
            Gizmos.matrix = Matrix4x4.TRS(sitCameraPoint.position, sitCameraPoint.rotation, Vector3.one);
            Gizmos.DrawFrustum(Vector3.zero, cam != null ? cam.fieldOfView : 60f, 4f, .1f, 16f / 9f);
            Gizmos.matrix = Matrix4x4.identity;
        }
    }
}
