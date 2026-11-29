using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>
/// Dialogue cutscene yang berdiri sendiri: kotak teks fade in, teks diketik per huruf (typewriter),
/// voice over opsional per baris, tekan E untuk lanjut ke baris berikutnya, lalu kotak fade out.
/// Logikanya sama dengan bagian dialog di IntroCutscene (memakai kelas CutsceneLine yang sama),
/// tapi tidak terikat ke WC / pintu / jalan, jadi bisa dipakai di mana saja (sekarang: ending).
///
/// Cara pasang:
///   1. Buat GameObject AKTIF (mis. "EndingDialogue") dan pasang script ini.
///   2. Duplikat kotak subtitle intro-mu (Ctrl+D) ke Canvas dengan Sort Order 95, lalu seret ke 'Subtitle Root'
///      dan 'Subtitle Label'. Sort Order harus di atas 90 supaya tidak ikut dimatikan EndingSequence
///      dan tampil di atas layar putih/hitam.
///   3. Isi 'Voice Source' (AudioSource, Play On Awake mati) kalau ada voice over, lalu isi Lines.
///   4. Seret objek ini ke EndingSequence > Ending Dialogue.
///
/// Dipanggil dengan: yield return dialogue.Play();   (selesai setelah baris terakhir dan kotak menghilang)
/// </summary>
public class CutsceneDialogue : MonoBehaviour
{
    [Header("Kotak teks")]
    [Tooltip("Panel kotak dialog. CanvasGroup ditambahkan otomatis kalau belum ada, untuk fade.")]
    [SerializeField] private GameObject subtitleRoot;
    [SerializeField] private TMP_Text subtitleLabel;
    [SerializeField, Min(0f)] private float subtitleFadeDuration = 0.4f;

    [Header("Voice over")]
    [Tooltip("AudioSource suara. Kosong = tanpa voice over (teks tetap jalan).")]
    [SerializeField] private AudioSource voiceSource;

    [Header("Typewriter")]
    [Tooltip("Detik per karakter, dipakai kalau baris tidak punya voice over.")]
    [SerializeField, Min(0.01f)] private float secondsPerCharacter = 0.06f;
    [Tooltip("Durasi minimum baris tanpa voice over.")]
    [SerializeField, Min(0.5f)] private float minLineDuration = 1.6f;

    [Header("Baris dialog")]
    [SerializeField] private CutsceneLine[] lines =
    {
        new CutsceneLine { text = "Akhirnya... aku bisa pulang." },
    };

    [Header("Lewati")]
    [Tooltip("Tekan E saat satu baris tampil untuk langsung lanjut ke baris berikutnya.")]
    [SerializeField] private bool allowSkip = true;
    [Tooltip("Opsional: objek petunjuk (mis. \"[E] Lewati\") yang tampil selama kotak terlihat.")]
    [SerializeField] private GameObject skipHint;

    private CanvasGroup _group;
    private bool _ready;
    private bool _boxVisible;
    private bool _lineActive;
    private bool _skipRequested;

    /// <summary>Dipakai EndingSequence supaya suara tetap terdengar walau volume master sedang di-fade ke 0.</summary>
    public AudioSource VoiceSource => voiceSource;

    private bool EnsureReady()
    {
        if (_ready) return true;

        if (subtitleRoot != null)
        {
            if (!subtitleRoot.TryGetComponent(out _group))
                _group = subtitleRoot.AddComponent<CanvasGroup>();
            _group.alpha = 0f;
            subtitleRoot.SetActive(false);
        }
        else
        {
            Debug.LogWarning($"{name}: 'Subtitle Root' kosong, dialogue tidak punya kotak teks.", this);
        }

        if (skipHint != null) skipHint.SetActive(false);
        _ready = true;
        return true;
    }

    private void Awake() => EnsureReady();

    private void Update()
    {
        if (!allowSkip || !_lineActive) return;

        UnityEngine.InputSystem.Keyboard keyboard = UnityEngine.InputSystem.Keyboard.current;
        if (keyboard != null && keyboard.eKey.wasPressedThisFrame) _skipRequested = true;
    }

    [ContextMenu("Tes: mainkan dialogue (saat Play)")]
    private void TestPlay()
    {
        if (Application.isPlaying) StartCoroutine(Play());
        else Debug.Log("Tes dialogue hanya jalan saat Play Mode.", this);
    }

    /// <summary>Mainkan semua baris. Selesai setelah baris terakhir habis dan kotak sudah fade out.</summary>
    public IEnumerator Play()
    {
        EnsureReady();

        if (lines != null)
            for (int i = 0; i < lines.Length; i++)
                yield return SpeakLine(lines[i]);

        yield return HideBox();
    }

    // ---------- Satu baris ----------

    private IEnumerator SpeakLine(CutsceneLine line)
    {
        if (line == null || string.IsNullOrEmpty(line.text)) yield break;

        yield return ShowBox();

        _skipRequested = false;   // E yang ditekan sebelum baris ini tampil tidak dihitung
        _lineActive = true;

        int totalChars = line.text.Length;
        if (subtitleLabel != null)
        {
            subtitleLabel.text = line.text;
            subtitleLabel.maxVisibleCharacters = 0;
            subtitleLabel.ForceMeshUpdate();
            totalChars = subtitleLabel.textInfo.characterCount;   // tag rich text tidak dihitung
        }

        bool hasVoice = line.voice != null && voiceSource != null;
        float typeDuration;
        float lineDuration;
        if (hasVoice)
        {
            voiceSource.Stop();
            voiceSource.clip = line.voice;
            voiceSource.Play();
            typeDuration = line.voice.length;   // teks selesai diketik bareng voice over
            lineDuration = typeDuration;
        }
        else
        {
            typeDuration = totalChars * secondsPerCharacter;
            lineDuration = Mathf.Max(minLineDuration, typeDuration);
        }

        if (subtitleLabel != null && typeDuration > 0f)
        {
            for (float t = 0f; t < typeDuration && !_skipRequested; t += Time.unscaledDeltaTime)
            {
                subtitleLabel.maxVisibleCharacters = Mathf.CeilToInt(totalChars * (t / typeDuration));
                yield return null;
            }
        }
        if (subtitleLabel != null) subtitleLabel.maxVisibleCharacters = totalChars;

        float hold = lineDuration - typeDuration;
        if (hold > 0f) yield return WaitOrSkip(hold);
        if (line.pauseAfter > 0f) yield return WaitOrSkip(line.pauseAfter);

        // Baris dilewati lewat E: potong voice over-nya.
        if (_skipRequested && voiceSource != null) voiceSource.Stop();

        _lineActive = false;
        _skipRequested = false;
    }

    private IEnumerator WaitOrSkip(float seconds)
    {
        for (float t = 0f; t < seconds && !_skipRequested; t += Time.unscaledDeltaTime)
            yield return null;
    }

    // ---------- Kotak ----------

    private IEnumerator ShowBox()
    {
        if (_boxVisible || subtitleRoot == null) yield break;
        _boxVisible = true;

        if (subtitleLabel != null) subtitleLabel.text = "";
        if (_group != null) _group.alpha = 0f;
        subtitleRoot.SetActive(true);
        if (allowSkip && skipHint != null) skipHint.SetActive(true);
        yield return Fade(0f, 1f);
    }

    private IEnumerator HideBox()
    {
        if (!_boxVisible || subtitleRoot == null) yield break;

        if (skipHint != null) skipHint.SetActive(false);
        yield return Fade(1f, 0f);
        subtitleRoot.SetActive(false);
        _boxVisible = false;
    }

    private IEnumerator Fade(float from, float to)
    {
        if (_group == null) yield break;

        if (subtitleFadeDuration <= 0f)
        {
            _group.alpha = to;
            yield break;
        }

        for (float t = 0f; t < subtitleFadeDuration; t += Time.unscaledDeltaTime)
        {
            _group.alpha = Mathf.Lerp(from, to, t / subtitleFadeDuration);
            yield return null;
        }
        _group.alpha = to;
    }

    private void OnDisable()
    {
        if (subtitleRoot != null) subtitleRoot.SetActive(false);
        if (_group != null) _group.alpha = 0f;
        if (skipHint != null) skipHint.SetActive(false);
        _boxVisible = false;
        _lineActive = false;
        _skipRequested = false;
    }
}
