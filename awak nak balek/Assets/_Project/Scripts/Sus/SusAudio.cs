using System;
using UnityEngine;
using UnityEngine.Audio;

namespace SusSystem
{
    /// <summary>
    /// Feedback audio untuk sus system. Langsung mendengarkan SusManager.Changed (seperti SusHud),
    /// jadi tidak perlu menyambung UnityEvent.
    ///
    /// Sus hanya bisa naik, jadi audionya dibuat seperti "ratchet": tiap bar menambah lapisan baru
    /// yang tidak hilang lagi sampai scene dimuat ulang.
    ///   1) Stinger  : suara pendek sekali bunyi tiap sus naik (dan satu lagi saat penuh).
    ///   2) Layers   : loop (detak jantung, bisikan) yang volumenya naik per bar.
    ///   3) Muffle   : ambience dan musik makin teredam (low-pass) dan pelan saat sus naik.
    ///
    /// Semua array diindeks dengan JUMLAH BAR TERISI: index 0 = 0 bar, index 1 = 1 bar, dst sampai Max.
    /// Kalau array lebih pendek, nilai terakhir dipakai. Normalnya diisi otomatis oleh
    /// Tools > Audio > Pasang Audio Game.
    /// </summary>
    public class SusAudio : MonoBehaviour
    {
        [Serializable]
        public class Layer
        {
            public string name = "Layer";

            [Tooltip("AudioSource dengan klip loop. Play On Awake dimatikan, volume awal 0.")]
            public AudioSource source;

            [Tooltip("Volume per jumlah bar terisi. Saat bar penuh semua layer dipaksa 0.")]
            public float[] volumeByLevel;

            [Tooltip("Pitch per jumlah bar terisi. Kosong = pitch 1.")]
            public float[] pitchByLevel;
        }

        [Serializable]
        public class MuffleTarget
        {
            [Tooltip("AudioSource ambience/musik yang diredam.")]
            public AudioSource source;

            [Tooltip("AudioLowPassFilter di objek yang sama dengan source.")]
            public AudioLowPassFilter filter;

            [NonSerialized] public float baseVolume;
        }

        [Header("Stinger (sekali tiap sus naik)")]
        [Tooltip("AudioSource untuk SFX sekali bunyi. Play On Awake dimatikan.")]
        [SerializeField] private AudioSource sfxSource;

        [Tooltip("Index 0 = saat naik ke 1 bar, index 1 = ke 2 bar, dst. Kalau kurang, klip terakhir dipakai.")]
        [SerializeField] private AudioClip[] riseStingers;

        [Tooltip("Dibunyikan sekali saat bar penuh (sebelum layar game over).")]
        [SerializeField] private AudioClip maxedStinger;

        [SerializeField, Range(0f, 1f)] private float stingerVolume = .9f;
        [SerializeField] private Vector2 pitchJitter = new Vector2(.97f, 1.03f);

        [Header("Layer loop (naik tiap bar)")]
        [SerializeField] private Layer[] layers;

        [Tooltip("Kecepatan fade volume (per detik).")]
        [SerializeField, Min(.01f)] private float fadeSpeed = .6f;

        [Header("Meredam dunia (ambience + musik)")]
        [SerializeField] private MuffleTarget[] muffleTargets;

        [Tooltip("Frekuensi low-pass (Hz) per jumlah bar. 22000 = tidak diredam, makin kecil makin teredam.")]
        [SerializeField] private float[] cutoffByLevel;

        [Tooltip("Pengali volume ambience/musik per jumlah bar. 1 = normal.")]
        [SerializeField] private float[] volumeScaleByLevel;

        [Tooltip("Kecepatan perubahan low-pass (Hz per detik).")]
        [SerializeField, Min(100f)] private float cutoffSpeed = 9000f;

        [Header("AudioMixer (opsional)")]
        [Tooltip("Snapshot per jumlah bar (index 0..Max). Kosong = dilewati.")]
        [SerializeField] private AudioMixerSnapshot[] snapshots;
        [SerializeField, Min(0f)] private float snapshotTransition = 1.5f;

        private const float NoFilter = 22000f;

        private SusManager _manager;
        private float[] _layerVolume;
        private float[] _layerPitch;
        private float _cutoffTarget = NoFilter;
        private float _scaleTarget = 1f;

        private void Start()
        {
            _manager = SusManager.Instance;
            if (_manager == null)
            {
                Debug.LogWarning($"{name}: SusAudio tidak menemukan SusManager di scene.", this);
                enabled = false;
                return;
            }

            int layerCount = layers != null ? layers.Length : 0;
            _layerVolume = new float[layerCount];
            _layerPitch = new float[layerCount];

            if (muffleTargets != null)
            {
                for (int i = 0; i < muffleTargets.Length; i++)
                {
                    MuffleTarget target = muffleTargets[i];
                    if (target != null && target.source != null) target.baseVolume = target.source.volume;
                }
            }

            _manager.Changed += OnChanged;

            // Keadaan awal langsung, tanpa stinger dan tanpa fade.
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

            if (layers != null)
                for (int i = 0; i < layers.Length; i++) DriveLayer(i, dt);

            DriveMuffle(dt);
        }

        // ---------- Menerapkan level ----------

        private void ApplyLevel(int current, int max, bool playStinger)
        {
            bool maxed = current >= max;

            if (layers != null)
            {
                for (int i = 0; i < layers.Length; i++)
                {
                    Layer layer = layers[i];
                    if (layer == null) continue;

                    _layerVolume[i] = maxed ? 0f : Pick(layer.volumeByLevel, current, 0f);
                    _layerPitch[i] = Pick(layer.pitchByLevel, current, 1f);
                }
            }

            _cutoffTarget = Pick(cutoffByLevel, current, NoFilter);
            _scaleTarget = Pick(volumeScaleByLevel, current, 1f);

            if (snapshots != null && snapshots.Length > 0)
            {
                AudioMixerSnapshot snapshot = snapshots[Mathf.Clamp(current, 0, snapshots.Length - 1)];
                if (snapshot != null) snapshot.TransitionTo(snapshotTransition);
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

            sfxSource.pitch = maxed ? 1f : UnityEngine.Random.Range(pitchJitter.x, pitchJitter.y);
            sfxSource.PlayOneShot(clip, stingerVolume);
        }

        // ---------- Menggerakkan nilai ----------

        private void DriveLayer(int index, float dt)
        {
            Layer layer = layers[index];
            if (layer == null || layer.source == null) return;

            AudioSource src = layer.source;
            src.volume = Mathf.MoveTowards(src.volume, _layerVolume[index], fadeSpeed * dt);
            src.pitch = Mathf.MoveTowards(src.pitch, _layerPitch[index], .5f * dt);

            if (src.volume > 0f && !src.isPlaying) src.Play();
            else if (src.volume <= 0f && _layerVolume[index] <= 0f && src.isPlaying) src.Stop();
        }

        private void DriveMuffle(float dt)
        {
            if (muffleTargets == null) return;

            for (int i = 0; i < muffleTargets.Length; i++)
            {
                MuffleTarget target = muffleTargets[i];
                if (target == null) continue;

                if (target.filter != null)
                {
                    target.filter.cutoffFrequency =
                        Mathf.MoveTowards(target.filter.cutoffFrequency, _cutoffTarget, cutoffSpeed * dt);

                    // Filter dimatikan saat tidak meredam supaya tidak memakan CPU.
                    target.filter.enabled = target.filter.cutoffFrequency < NoFilter - 100f
                                            || _cutoffTarget < NoFilter - 100f;
                }

                if (target.source != null)
                {
                    target.source.volume = Mathf.MoveTowards(
                        target.source.volume, target.baseVolume * _scaleTarget, fadeSpeed * dt);
                }
            }
        }

        private void SnapToTargets()
        {
            if (layers != null)
            {
                for (int i = 0; i < layers.Length; i++)
                {
                    Layer layer = layers[i];
                    if (layer == null || layer.source == null) continue;

                    layer.source.volume = _layerVolume[i];
                    layer.source.pitch = _layerPitch[i];
                    if (_layerVolume[i] > 0f && !layer.source.isPlaying) layer.source.Play();
                }
            }

            if (muffleTargets == null) return;

            for (int i = 0; i < muffleTargets.Length; i++)
            {
                MuffleTarget target = muffleTargets[i];
                if (target == null) continue;

                if (target.filter != null)
                {
                    target.filter.cutoffFrequency = _cutoffTarget;
                    target.filter.enabled = _cutoffTarget < NoFilter - 100f;
                }

                if (target.source != null) target.source.volume = target.baseVolume * _scaleTarget;
            }
        }

        private static float Pick(float[] values, int index, float fallback)
        {
            if (values == null || values.Length == 0) return fallback;
            return values[Mathf.Clamp(index, 0, values.Length - 1)];
        }
    }
}
