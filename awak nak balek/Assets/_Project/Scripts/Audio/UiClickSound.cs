using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace AudioSystem
{
    /// <summary>
    /// Suara klik untuk SEMUA tombol dan toggle UI, termasuk UI yang dibuat lewat kode saat game jalan
    /// (dialog, encounter). Pasang SATU saja di scene. Cara kerjanya: tiap klik kiri, cek apa yang ada
    /// di bawah kursor; kalau Button/Toggle yang aktif, bunyikan klik.
    /// Tombol di 'Confirm Buttons' (mis. Start Game) memakai klip 'Confirm Clip', sisanya 'Click Clip'.
    /// </summary>
    public class UiClickSound : MonoBehaviour
    {
        [SerializeField] private AudioClip clickClip;

        [Tooltip("Dipakai untuk tombol di 'Confirm Buttons'. Kosong = pakai Click Clip.")]
        [SerializeField] private AudioClip confirmClip;
        [SerializeField] private Button[] confirmButtons;

        [SerializeField, Range(0f, 1f)] private float volume = .8f;
        [SerializeField] private AudioMixerGroup output;

        private AudioSource _source;
        private readonly System.Collections.Generic.List<RaycastResult> _hits =
            new System.Collections.Generic.List<RaycastResult>();

        private void Awake()
        {
            GameObject child = new GameObject("UiClick");
            child.transform.SetParent(transform, false);

            _source = child.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = false;
            _source.spatialBlend = 0f;
            _source.outputAudioMixerGroup = output;
        }

        private void Update()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;

            EventSystem eventSystem = EventSystem.current;
            if (eventSystem == null) return;

            PointerEventData pointer = new PointerEventData(eventSystem) { position = mouse.position.ReadValue() };
            _hits.Clear();
            eventSystem.RaycastAll(pointer, _hits);
            if (_hits.Count == 0) return;

            // Hanya yang paling atas yang dihitung, sama seperti yang akan menerima klik.
            Selectable selectable = _hits[0].gameObject.GetComponentInParent<Selectable>();
            if (selectable == null || !selectable.IsInteractable()) return;
            if (!(selectable is Button) && !(selectable is Toggle)) return;

            AudioClip clip = IsConfirm(selectable) && confirmClip != null ? confirmClip : clickClip;
            if (clip == null) return;

            _source.pitch = Random.Range(.97f, 1.03f);
            _source.PlayOneShot(clip, volume);
        }

        private bool IsConfirm(Selectable selectable)
        {
            if (confirmButtons == null) return false;

            for (int i = 0; i < confirmButtons.Length; i++)
                if (confirmButtons[i] == selectable) return true;

            return false;
        }
    }
}
