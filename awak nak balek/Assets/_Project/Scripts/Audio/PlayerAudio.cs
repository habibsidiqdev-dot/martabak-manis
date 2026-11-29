using UnityEngine;
using UnityEngine.Audio;

namespace AudioSystem
{
    /// <summary>
    /// Suara pemain: langkah kaki dan ambil item. Pasang di root Player (yang punya PlayerInventory).
    ///
    /// Langkah kaki: klip "Foot steps" di project adalah rekaman jalan yang PANJANG (2 sampai 48 detik),
    /// bukan satu langkah. Jadi dipakai sebagai loop: menyala dengan fade saat pemain bergerak, memudar saat
    /// diam, dan dimulai dari titik acak supaya tidak selalu sama. Pitch mengikuti kecepatan jalan.
    /// Kecepatan dihitung dari perpindahan posisi, jadi ikut berbunyi saat MC berjalan di cutscene intro.
    ///
    /// Ambil item: dibunyikan tiap PlayerInventory.ItemAdded (ambil di dunia maupun hadiah NPC).
    /// </summary>
    public class PlayerAudio : MonoBehaviour
    {
        [Header("Langkah kaki")]
        [Tooltip("Klip jalan yang di-loop. Satu dipilih acak tiap pemain mulai berjalan.")]
        [SerializeField] private AudioClip[] footstepLoops;
        [SerializeField, Range(0f, 1f)] private float footstepVolume = .5f;
        [SerializeField] private AudioMixerGroup footstepOutput;

        [Tooltip("Kecepatan (m/detik) di bawah ini dianggap diam.")]
        [SerializeField, Min(0f)] private float minSpeed = .3f;

        [Tooltip("Kecepatan jalan normal pemain (samakan dengan Walk Speed). Di kecepatan ini pitch = 1.")]
        [SerializeField, Min(.1f)] private float normalSpeed = 4f;

        [Tooltip("Batas pitch supaya langkah tidak terdengar aneh saat jalan pelan atau cepat.")]
        [SerializeField] private Vector2 pitchRange = new Vector2(.85f, 1.15f);

        [Tooltip("Kecepatan fade volume langkah kaki (per detik).")]
        [SerializeField, Min(.1f)] private float fadeSpeed = 4f;

        [Header("Ambil item")]
        [Tooltip("Satu dipilih acak tiap item masuk.")]
        [SerializeField] private AudioClip[] itemClips;
        [SerializeField, Range(0f, 1f)] private float itemVolume = .9f;
        [SerializeField] private AudioMixerGroup itemOutput;

        private AudioSource _steps;
        private AudioSource _items;
        private PlayerInventory _inventory;
        private Vector3 _lastPosition;

        private void Awake()
        {
            _steps = CreateSource("Footsteps", footstepOutput, loop: true);
            _items = CreateSource("ItemSfx", itemOutput, loop: false);
        }

        private void Start()
        {
            _lastPosition = transform.position;

            if (!TryGetComponent(out _inventory))
                _inventory = FindFirstObjectByType<PlayerInventory>();

            if (_inventory != null) _inventory.ItemAdded += OnItemAdded;
        }

        private void OnDestroy()
        {
            if (_inventory != null) _inventory.ItemAdded -= OnItemAdded;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;   // game di-pause

            Vector3 position = transform.position;
            Vector3 delta = position - _lastPosition;
            delta.y = 0f;
            _lastPosition = position;

            float speed = delta.magnitude / dt;
            if (speed > 25f) speed = 0f;   // teleport atau respawn, bukan berjalan

            UpdateFootsteps(speed, dt);
        }

        // ---------- Langkah kaki ----------

        private void UpdateFootsteps(float speed, float dt)
        {
            if (_steps == null || footstepLoops == null || footstepLoops.Length == 0) return;

            bool moving = speed > minSpeed;
            float target = moving ? footstepVolume : 0f;
            _steps.volume = Mathf.MoveTowards(_steps.volume, target, fadeSpeed * dt);

            if (moving)
            {
                _steps.pitch = Mathf.Clamp(speed / normalSpeed, pitchRange.x, pitchRange.y);

                if (!_steps.isPlaying)
                {
                    AudioClip clip = footstepLoops[Random.Range(0, footstepLoops.Length)];
                    if (clip == null) return;

                    _steps.clip = clip;
                    _steps.time = Random.Range(0f, clip.length * .9f);
                    _steps.Play();
                }
            }
            else if (_steps.isPlaying && _steps.volume <= 0f)
            {
                _steps.Stop();
            }
        }

        // ---------- Ambil item ----------

        private void OnItemAdded(ItemData item)
        {
            if (_items == null || itemClips == null || itemClips.Length == 0) return;

            AudioClip clip = itemClips[Random.Range(0, itemClips.Length)];
            if (clip != null) _items.PlayOneShot(clip, itemVolume);
        }

        // ---------- Helper ----------

        private AudioSource CreateSource(string objectName, AudioMixerGroup output, bool loop)
        {
            GameObject child = new GameObject(objectName);
            child.transform.SetParent(transform, false);

            AudioSource source = child.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0f;   // 2D: suara pemain tidak bergantung posisi
            source.volume = loop ? 0f : 1f;
            source.outputAudioMixerGroup = output;
            return source;
        }
    }
}
