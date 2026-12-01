using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Memasang UiHoverScale ke SEMUA Button di bawah GameObject ini (termasuk yang sedang nonaktif, mis. panel
/// Settings dan How to Play), jadi tidak perlu menambah komponen ke tombol satu per satu.
///
/// Pasang di GameObject "MainMenu" (yang berisi MainMenuRoot, Settings, How to Play).
/// Tombol yang sudah punya UiHoverScale sendiri tidak diubah. Tombol yang tidak mau membesar: masukkan ke 'Exclude'.
/// </summary>
[DefaultExecutionOrder(-50)]
public class UiHoverScaleAutoApply : MonoBehaviour
{
    [Tooltip("Skala saat di-hover (1.1 = 10% lebih besar).")]
    [SerializeField, Min(1f)] private float hoverScale = 1.1f;
    [SerializeField, Min(0.01f)] private float duration = 0.12f;

    [Tooltip("Tombol yang dikecualikan (tidak membesar saat di-hover).")]
    [SerializeField] private Button[] exclude;

    private void Awake()
    {
        Button[] buttons = GetComponentsInChildren<Button>(true);
        for (int i = 0; i < buttons.Length; i++)
        {
            Button button = buttons[i];
            if (IsExcluded(button)) continue;
            if (button.TryGetComponent(out UiHoverScale existing)) continue;

            UiHoverScale hover = button.gameObject.AddComponent<UiHoverScale>();
            hover.Configure(hoverScale, duration);
        }
    }

    private bool IsExcluded(Button button)
    {
        if (exclude == null) return false;
        for (int i = 0; i < exclude.Length; i++)
            if (exclude[i] == button) return true;
        return false;
    }
}
