using System.Collections;
using UnityEngine;
using UnityEngine.Audio;

namespace TrustSystem
{
    /// <summary>
    /// Feedback WORLD SPACE di NPC setelah pemain memilih pendekatan: Sangat Tepat / Tepat / Silence / Salah.
    /// Pasang di NPC (satu komponen per NPC, bersama TrustNpc). Gambar muncul di sekitar 'anchor' yang bisa
    /// kamu geser per NPC, selalu menghadap kamera, dengan posisi dan kemiringan acak tiap kali muncul.
    ///
    /// Efek: pop membal dari kecil sambil berputar mengendap, melayang naik pelan, memudar. Reject ditambah getar.
    /// Waktu pakai unscaled dan tidak ada alokasi saat game jalan.
    ///
    /// Dipanggil dari TrustNpc: _feedback.Play(result.Mood). 'Lifetime' harus lebih pendek dari 'resultDelay'
    /// di TrustNpc (default 1.2 detik).
    /// </summary>
    public class TrustNpcFeedback : MonoBehaviour
    {
        [Header("Isi")]
        [Tooltip("Gambar, ukuran, dan suara per mood. Satu asset dipakai semua NPC.")]
        [SerializeField] private TrustFeedbackSet set;

        [Header("Tempat muncul")]
        [Tooltip("Titik pusat tempat feedback muncul (geser per NPC, mis. di atas kepala). " +
                 "Kosong = 1.7 m di atas posisi NPC.")]
        [SerializeField] private Transform anchor;
        [Tooltip("Sebaran acak dari anchor, dalam meter, ke arah kanan dan atas kamera (X, Y).")]
        [SerializeField] private Vector2 spread = new Vector2(.6f, .3f);
        [Tooltip("Digeser sedikit ke arah kamera supaya tidak tenggelam di dalam sprite NPC.")]
        [SerializeField, Min(0f)] private float towardCamera = .3f;
        [SerializeField] private int sortingOrder = 100;

        [Header("Acak")]
        [Tooltip("Kemiringan acak (derajat): dipilih antara Min dan Max, arahnya kiri/kanan acak.")]
        [SerializeField] private Vector2 tiltRange = new Vector2(4f, 14f);
        [Tooltip("Variasi ukuran acak (+/-), mis. .08 = 92%..108%.")]
        [SerializeField, Range(0f, .3f)] private float scaleJitter = .08f;
        [Tooltip("Pengali ukuran khusus NPC ini, di atas 'World Width' di Set. 0.5 = setengah, 2 = dua kali.")]
        [SerializeField, Min(.05f)] private float sizeMultiplier = 1f;

        [Header("Animasi")]
        [SerializeField, Min(.2f)] private float lifetime = 1f;
        [SerializeField, Min(.01f)] private float popInTime = .22f;
        [SerializeField, Min(.01f)] private float fadeOutTime = .25f;
        [Tooltip("Putaran tambahan saat muncul (derajat) yang mengendap ke kemiringan akhir.")]
        [SerializeField] private float spinIn = 18f;
        [Tooltip("Jarak melayang naik selama hidup, dalam meter.")]
        [SerializeField] private float floatHeight = .25f;
        [SerializeField, Min(1f)] private float shakeFrequency = 22f;
        [SerializeField, Min(.05f)] private float shakeDuration = .4f;

        [Header("Suara")]
        [SerializeField] private AudioMixerGroup output;
        [Tooltip("0 = terdengar sama di mana pun (2D), 1 = penuh 3D. Selama encounter kamera dekat, jadi 0 aman.")]
        [SerializeField, Range(0f, 1f)] private float spatialBlend;

        private SpriteRenderer _renderer;
        private Transform _sprite;
        private AudioSource _source;
        private Coroutine _routine;
        private Vector2 _lastOffset;
        private bool _hasLast;

        private Vector3 AnchorPosition =>
            anchor != null ? anchor.position : transform.position + Vector3.up * 1.7f;

        private void Awake()
        {
            // Objek gambar dibuat tanpa parent supaya skala/rotasi NPC tidak ikut memengaruhi.
            GameObject go = new GameObject("TrustFeedbackSprite");
            go.hideFlags = HideFlags.DontSave;
            _sprite = go.transform;

            _renderer = go.AddComponent<SpriteRenderer>();
            _renderer.sortingOrder = sortingOrder;
            _renderer.enabled = false;

            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = false;
            _source.spatialBlend = spatialBlend;
            _source.outputAudioMixerGroup = output;
        }

        private void OnDisable()
        {
            _routine = null;   // coroutine berhenti sendiri saat objek nonaktif
            if (_renderer != null) _renderer.enabled = false;
        }

        private void OnDestroy()
        {
            if (_sprite != null) Destroy(_sprite.gameObject);
        }

        private void OnDrawGizmosSelected()
        {
            Vector3 center = AnchorPosition;
            Gizmos.color = new Color(1f, .8f, .2f, 1f);
            Gizmos.DrawWireSphere(center, .08f);

            Camera cam = Camera.main;
            Quaternion rotation = cam != null ? cam.transform.rotation : Quaternion.identity;
            Gizmos.matrix = Matrix4x4.TRS(center, rotation, Vector3.one);
            Gizmos.color = new Color(1f, .8f, .2f, .6f);
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(spread.x * 2f, spread.y * 2f, .01f));
        }

        /// <summary>Dipanggil TrustNpc tepat setelah pemain memilih. Mood = reaksi NPC pada pilihan itu.</summary>
        public void Play(NpcMood mood)
        {
            if (!isActiveAndEnabled) return;

            if (set == null)
            {
                Debug.LogWarning($"{name}: TrustNpcFeedback belum diberi 'Set' (TrustFeedbackSet).", this);
                return;
            }

            TrustFeedbackSet.Entry entry = set.Get(mood);
            if (entry == null || entry.sprite == null)
            {
                Debug.LogWarning($"{name}: TrustFeedbackSet tidak punya sprite untuk mood {mood}.", this);
                return;
            }

            Camera cam = Camera.main;
            if (cam == null)
            {
                Debug.LogWarning($"{name}: tidak ada Camera dengan tag MainCamera.", this);
                return;
            }

            if (_routine != null) StopCoroutine(_routine);

            _renderer.sprite = entry.sprite;

            float spriteWidth = Mathf.Max(.0001f, entry.sprite.bounds.size.x);
            float scale = entry.worldWidth * sizeMultiplier / spriteWidth * (1f + Random.Range(-scaleJitter, scaleJitter));

            Vector2 offset = PickOffset();

            float tilt = Random.Range(tiltRange.x, tiltRange.y) * entry.rotationMultiplier;
            float angle = Random.value < .5f ? -tilt : tilt;
            float spin = (Random.value < .5f ? -1f : 1f) * spinIn * entry.rotationMultiplier;

            PlaySound(entry);
            _routine = StartCoroutine(Animate(entry, cam, offset, angle, spin, scale));
        }

        private void PlaySound(TrustFeedbackSet.Entry entry)
        {
            if (_source == null || entry.clips == null || entry.clips.Length == 0) return;

            AudioClip clip = entry.clips[Random.Range(0, entry.clips.Length)];
            if (clip == null) return;

            _source.pitch = Random.Range(entry.pitchRange.x, entry.pitchRange.y);
            _source.PlayOneShot(clip, entry.volume);
        }

        // Titik acak di dalam sebaran, tidak terlalu dekat dengan yang sebelumnya (supaya terasa acak).
        private Vector2 PickOffset()
        {
            Vector2 best = Vector2.zero;
            float bestDistance = -1f;
            float minDistance = Mathf.Max(spread.x, spread.y) * .8f;

            for (int i = 0; i < 6; i++)
            {
                Vector2 candidate = new Vector2(Random.Range(-spread.x, spread.x), Random.Range(-spread.y, spread.y));
                float distance = _hasLast ? (candidate - _lastOffset).magnitude : float.MaxValue;
                if (distance > bestDistance)
                {
                    best = candidate;
                    bestDistance = distance;
                }
                if (distance >= minDistance) break;
            }

            _lastOffset = best;
            _hasLast = true;
            return best;
        }

        private IEnumerator Animate(TrustFeedbackSet.Entry entry, Camera cam, Vector2 offset,
            float angle, float spin, float scale)
        {
            float elapsed = 0f;
            _renderer.enabled = true;

            while (elapsed < lifetime)
            {
                elapsed += Time.unscaledDeltaTime;
                if (cam == null) break;   // kamera hilang (ganti scene)

                float pop = Mathf.Clamp01(elapsed / popInTime);
                float life = Mathf.Clamp01(elapsed / lifetime);

                float s = scale * EaseOutBack(pop, entry.overshoot);
                float rotation = angle + spin * (1f - EaseOutCubic(pop));
                float rise = floatHeight * EaseOutCubic(life);

                float sway = 0f;
                if (entry.shake > 0f)
                {
                    float decay = 1f - Mathf.Clamp01(elapsed / shakeDuration);
                    sway = Mathf.Sin(elapsed * shakeFrequency * Mathf.PI * 2f) * entry.shake * decay;
                }

                float alpha = Mathf.Clamp01(elapsed / .06f) * Mathf.Clamp01((lifetime - elapsed) / fadeOutTime);

                // Posisi dihitung ulang tiap frame: ikut anchor kalau NPC bergerak, dan ikut kamera yang masih bergeser.
                Transform camTransform = cam.transform;
                _sprite.position = AnchorPosition
                                   + camTransform.right * (offset.x + sway)
                                   + camTransform.up * (offset.y + rise)
                                   - camTransform.forward * towardCamera;
                _sprite.rotation = camTransform.rotation * Quaternion.Euler(0f, 0f, rotation);
                _sprite.localScale = Vector3.one * Mathf.Max(0f, s);

                Color color = _renderer.color;
                color.a = alpha;
                _renderer.color = color;

                yield return null;
            }

            _routine = null;
            _renderer.enabled = false;
        }

        private static float EaseOutCubic(float t)
        {
            float u = 1f - t;
            return 1f - u * u * u;
        }

        private static float EaseOutBack(float t, float overshoot)
        {
            float c3 = overshoot + 1f;
            float u = t - 1f;
            return 1f + c3 * u * u * u + overshoot * u * u;
        }
    }
}
