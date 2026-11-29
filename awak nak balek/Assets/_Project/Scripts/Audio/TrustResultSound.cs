using System.Collections;
using UnityEngine;
using UnityEngine.Audio;

namespace AudioSystem
{
    /// <summary>
    /// Suara hasil encounter trust: berhasil dan gagal. Pasang SATU saja di scene (builder memasangnya).
    /// Dipanggil dari TrustScreenEncounterUI.ShowResult lewat TrustResultSound.Play(won),
    /// jadi berlaku untuk semua NPC. Kalau tidak ada komponen ini di scene, Play tidak melakukan apa-apa.
    ///
    /// Catatan: saat kalah, Sus naik di saat yang sama dan SusAudio ikut membunyikan stinger-nya.
    /// Kalau dua suara itu terdengar terlalu ramai, kosongkan Lose Clips atau Rise Stingers.
    /// Saat Sus penuh (game over) panel hasil tidak muncul, jadi suara kalah tidak dibunyikan;
    /// yang berbunyi adalah Maxed Stinger di SusAudio.
    /// </summary>
    public class TrustResultSound : MonoBehaviour
    {
        [Header("Berhasil")]
        [SerializeField] private AudioClip[] winClips;
        [SerializeField, Range(0f, 1f)] private float winVolume = .9f;

        [Tooltip("Jeda sebelum suara menang, supaya tidak menabrak suara 'ambil item' dari hadiah NPC.")]
        [SerializeField, Min(0f)] private float winDelay = .25f;

        [Header("Gagal")]
        [SerializeField] private AudioClip[] loseClips;
        [SerializeField, Range(0f, 1f)] private float loseVolume = .9f;
        [SerializeField, Min(0f)] private float loseDelay;

        [SerializeField] private AudioMixerGroup output;

        private static TrustResultSound _instance;
        private AudioSource _source;

        // Aman kalau Domain Reload dimatikan di Project Settings.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _instance = null;

        /// <summary>Dipanggil saat hasil encounter ditampilkan. true = berhasil, false = gagal.</summary>
        public static void Play(bool won)
        {
            if (_instance != null) _instance.PlayInternal(won);
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Debug.LogWarning($"{name}: sudah ada TrustResultSound lain di scene. Yang ini diabaikan.", this);
                return;
            }

            _instance = this;

            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = false;
            _source.spatialBlend = 0f;
            _source.outputAudioMixerGroup = output;
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        private void PlayInternal(bool won)
        {
            AudioClip[] clips = won ? winClips : loseClips;
            if (_source == null || clips == null || clips.Length == 0) return;

            AudioClip clip = clips[Random.Range(0, clips.Length)];
            if (clip == null) return;

            float volume = won ? winVolume : loseVolume;
            float delay = won ? winDelay : loseDelay;

            if (delay <= 0f) _source.PlayOneShot(clip, volume);
            else StartCoroutine(PlayAfter(clip, volume, delay));
        }

        private IEnumerator PlayAfter(AudioClip clip, float volume, float delay)
        {
            yield return new WaitForSecondsRealtime(delay);
            if (_source != null) _source.PlayOneShot(clip, volume);
        }
    }
}
