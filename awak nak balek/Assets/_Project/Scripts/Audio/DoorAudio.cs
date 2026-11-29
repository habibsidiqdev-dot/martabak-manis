using UnityEngine;
using UnityEngine.Audio;

namespace AudioSystem
{
    /// <summary>
    /// Suara buka/tutup pintu. Pasang di objek yang punya komponen Door (builder memasangnya di semua Door).
    /// Door tidak punya event C#, jadi script ini memantau Door.IsOpen: berubah ke true = pintu mulai
    /// membuka, berubah ke false = mulai menutup. Berlaku untuk pintu yang dibuka pemain MAUPUN lewat
    /// kode lain (mis. cutscene intro memanggil Door.Open).
    /// Suaranya 3D: makin jauh dari pintu makin pelan, habis di Max Distance.
    /// </summary>
    [RequireComponent(typeof(Door))]
    public class DoorAudio : MonoBehaviour
    {
        [SerializeField] private AudioClip openClip;
        [SerializeField] private AudioClip closeClip;
        [SerializeField, Range(0f, 1f)] private float volume = .9f;
        [SerializeField] private AudioMixerGroup output;

        [Header("Jangkauan (meter)")]
        [Tooltip("Di dalam jarak ini suara penuh.")]
        [SerializeField, Min(.1f)] private float minDistance = 2f;

        [Tooltip("Di jarak ini suara sudah habis.")]
        [SerializeField, Min(.2f)] private float maxDistance = 14f;

        private Door _door;
        private AudioSource _source;
        private bool _wasOpen;

        private void Awake()
        {
            _door = GetComponent<Door>();

            GameObject child = new GameObject("DoorSound");
            child.transform.SetParent(transform, false);

            _source = child.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = false;
            _source.spatialBlend = 1f;
            _source.rolloffMode = AudioRolloffMode.Linear;
            _source.minDistance = minDistance;
            _source.maxDistance = Mathf.Max(maxDistance, minDistance + .1f);
            _source.dopplerLevel = 0f;
            _source.spread = 60f;
            _source.outputAudioMixerGroup = output;
        }

        private void Start() => _wasOpen = _door.IsOpen;

        private void Update()
        {
            bool open = _door.IsOpen;
            if (open == _wasOpen) return;

            _wasOpen = open;
            AudioClip clip = open ? openClip : closeClip;
            if (clip != null) _source.PlayOneShot(clip, volume);
        }
    }
}
