using UnityEngine;
using UnityEngine.Audio;

namespace SusSystem
{
    /// <summary>
    /// Feedback audio untuk sus system. Pasang di objek mana pun (mis. sama dengan SusManager).
    /// Tidak perlu sambung UnityEvent: script ini langsung mendengarkan SusManager.Changed,
    /// sama seperti SusHud.
    ///
    /// Karena sus hanya bisa naik, audio dibuat seperti "ratchet": tiap bar menambah lapisan baru
    /// yang tidak pernah hilang sampai scene dimuat ulang.
    ///
    /// Isi array di Inspector, index = jumlah bar terisi (0..Max). Contoh untuk Max Bars = 4:
    ///   Heartbeat Volume  = 0, 0, .35, .8, 0
    ///   Heartbeat Pitch   = 1, 1, 1, 1.25, 1
    ///   Whisper Volume    = 0, .10, .30, .45, 0
    /// Index terakhir (4/4) sengaja 0: semua lapisan dipotong, lalu stinger "maxed" berbunyi.
    /// Kalau array lebih pendek dari Max + 1, nilai terakhir dipakai untuk bar berikutnya.
    /// </summary>
    public class SusAudio : MonoBehaviour
    {
        [Header("Stinger (sekali tiap sus naik)")]
        [Tooltip("AudioSource untuk SFX sekali bunyi. Play On Awake dimatikan.")]
        [SerializeField] private AudioSource sfxSource;

        [Tooltip("Index 0 = saat naik ke 1/4, index 1 = ke 2/4, dst. Kalau kurang, klip terakhir dipakai.")]
        [SerializeField] private AudioClip[] riseStingers;

        [Tooltip("Dibunyikan sekali saat bar penuh (sebelum layar game over).")]
        [SerializeField] private AudioClip maxedStinger;

        [SerializeField, Range(0f, 1f)] private float stingerVolume = .9f;
        [SerializeField] private Vector2 pitchJitter = new Vector2(.97f, 1.03f);

        [Header("Lapisan loop (naik tiap bar)")]
        [Tooltip("AudioSource dengan klip detak jantung, centang Loop, Play On Awake dimatikan.")]
        [SerializeField] private AudioSource heartbeatSource;
        [SerializeField] private float[] heartbeatVolume = { 0f, 0f, .35f, .8f, 0f };
        [SerializeField] private float[] heartbeatPitch = { 1f, 1f, 1f, 1.25f, 1f };

        [Tooltip("AudioSource dengan klip bisikan, centang Loop, Play On Awake dimatikan.")]
        [SerializeField] private AudioSource whisperSource;
        [SerializeField] private float[] whisperVolume = { 0f, .10f, .30f, .45f, 0f };

        [Tooltip("Kecepatan fade volume (per detik).")]
        [SerializeField, Min(.01f)] private float fadeSpeed = .6f;

        [Header("AudioMixer (opsional)")]
        [Tooltip("Snapshot per jumlah bar (index 0..Max), mis. Calm, Sus1, Sus2, Sus3-Muffled, Maxed. " +
                 "Dipakai untuk meredam ambience dan musik lewat low-pass. Kosong = dilewati.")]
        [SerializeField] private AudioMixerSnapshot[] snapshots;
        [SerializeField, Min(0f)] private float snapshotTransition = 1.5f;

        private SusManager _manager;
        private float _heartTarget;
        private float _heartPitchTarget = 1f;
        private float _whisperTarget;

        private void Start()
        {
            _manager = SusManager.Instance;
            if (_manager == null)
            {
                Debug.LogWarning($"{name}: SusAudio tidak menemukan SusManager di scene.", this);
                enabled = false;
                return;
            }

            _manager.Changed += OnChanged;

            // Keadaan awal langsung tanpa stinger dan tanpa fade.
            ApplyLevel(_manager.Current, _manager.Max, playStinger: false);
            SnapToTargets();
        }

        private void OnDestroy()
        {
            if (_manager != null) _manager.Changed -= OnChanged;
        }

        private void OnChanged(int current, int max) => ApplyLevel(current, max, playStinger: true);

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            Drive(heartbeatSource, _heartTarget, dt, _heartPitchTarget);
            Drive(whisperSource, _whisperTarget, dt, 0f);
        }

        // ---------- Menerapkan level ----------

        private void ApplyLevel(int current, int max, bool playStinger)
        {
            bool maxed = current >= max;

            _heartTarget = maxed ? 0f : Pick(heartbeatVolume, current, 0f);
            _heartPitchTarget = Pick(heartbeatPitch, current, 1f);
            _whisperTarget = maxed ? 0f : Pick(whisperVolume, current, 0f);

            if (snapshots != null && snapshots.Length > 0)
            {
                AudioMixerSnapshot snap = snapshots[Mathf.Clamp(current, 0, snapshots.Length - 1)];
                if (snap != null) snap.TransitionTo(snapshotTransition);
            }

            if (playStinger) PlayStinger(current, maxed);
        }

        private void PlayStinger(int current, bool maxed)
        {
            if (sfxSource == null) return;

            AudioClip clip = null;
            if (maxed) clip = maxedStinger;
            else if (riseStingers != null && riseStingers.Length > 0)
                clip = riseStingers[Mathf.Clamp(current - 1, 0, riseStingers.Length - 1)];

            if (clip == null) return;

            sfxSource.pitch = maxed ? 1f : Random.Range(pitchJitter.x, pitchJitter.y);
            sfxSource.PlayOneShot(clip, stingerVolume);
        }

        private void SnapToTargets()
        {
            SetImmediate(heartbeatSource, _heartTarget, _heartPitchTarget);
            SetImmediate(whisperSource, _whisperTarget, 0f);
        }

        // ---------- Helper ----------

        private void Drive(AudioSource src, float targetVolume, float dt, float targetPitch)
        {
            if (src == null) return;

            src.volume = Mathf.MoveTowards(src.volume, targetVolume, fadeSpeed * dt);
            if (targetPitch > 0f)
                src.pitch = Mathf.MoveTowards(src.pitch, targetPitch, .5f * dt);

            if (src.volume > 0f && !src.isPlaying) src.Play();
            else if (src.volume <= 0f && targetVolume <= 0f && src.isPlaying) src.Stop();
        }

        private static void SetImmediate(AudioSource src, float volume, float pitch)
        {
            if (src == null) return;

            src.volume = volume;
            if (pitch > 0f) src.pitch = pitch;
            if (volume > 0f && !src.isPlaying) src.Play();
        }

        private static float Pick(float[] values, int index, float fallback)
        {
            if (values == null || values.Length == 0) return fallback;
            return values[Mathf.Clamp(index, 0, values.Length - 1)];
        }
    }
}
