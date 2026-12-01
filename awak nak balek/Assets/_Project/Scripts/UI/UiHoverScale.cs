using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Membesarkan elemen UI dengan halus saat kursor di atasnya, mengecil lagi saat kursor pergi.
/// Pasang di tombol mana pun, atau biarkan UiHoverScaleAutoApply yang memasangnya otomatis.
/// Memakai waktu unscaled, jadi tetap jalan saat game di-pause (Time.timeScale = 0).
/// </summary>
public class UiHoverScale : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [Tooltip("Skala saat di-hover (1 = tidak berubah, 1.1 = 10% lebih besar).")]
    [SerializeField, Min(1f)] private float hoverScale = 1.1f;
    [Tooltip("Lama transisi membesar/mengecil, dalam detik.")]
    [SerializeField, Min(0.01f)] private float duration = 0.12f;

    private Selectable _selectable;
    private Vector3 _baseScale = Vector3.one;
    private float _t;          // 0 = ukuran asli, 1 = ukuran hover
    private bool _hovering;

    /// <summary>Dipakai UiHoverScaleAutoApply untuk mengatur komponen yang dipasang lewat kode.</summary>
    public void Configure(float scale, float seconds)
    {
        hoverScale = Mathf.Max(1f, scale);
        duration = Mathf.Max(0.01f, seconds);
    }

    private void Awake()
    {
        _selectable = GetComponent<Selectable>();
        _baseScale = transform.localScale;
    }

    private void OnDisable()
    {
        // Panel disembunyikan saat kursor masih di atas tombol -> PointerExit tidak terpanggil. Reset di sini.
        _hovering = false;
        _t = 0f;
        transform.localScale = _baseScale;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (_selectable != null && !_selectable.IsInteractable()) return;
        _hovering = true;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        _hovering = false;
    }

    private void Update()
    {
        float target = _hovering ? 1f : 0f;
        if (Mathf.Approximately(_t, target)) return;

        _t = Mathf.MoveTowards(_t, target, Time.unscaledDeltaTime / duration);
        float eased = _t * _t * (3f - 2f * _t);   // smoothstep
        transform.localScale = _baseScale * Mathf.Lerp(1f, hoverScale, eased);
    }
}
