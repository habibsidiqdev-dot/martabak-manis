using System;
using UnityEngine;

namespace TrustSystem
{
    /// <summary>
    /// Satu set feedback (gambar + ukuran + suara) untuk 4 mood. Dibuat SEKALI lalu dipakai semua NPC,
    /// jadi mengganti gambar atau suara cukup di satu tempat. Dibuat otomatis oleh
    /// Tools > Trust > Tambah Feedback ke NPC Terpilih, atau manual lewat Create > Trust > Feedback Set.
    /// </summary>
    [CreateAssetMenu(fileName = "TrustFeedbackSet", menuName = "Trust/Feedback Set")]
    public class TrustFeedbackSet : ScriptableObject
    {
        [Serializable]
        public class Entry
        {
            public NpcMood mood;
            public Sprite sprite;

            [Tooltip("Lebar gambar di dunia, dalam meter. NPC setinggi sekitar 1.8 m.")]
            [Min(.05f)] public float worldWidth = .9f;

            [Tooltip("Pengali rentang kemiringan acak. 0 = selalu lurus, 1 = penuh. Neutral enaknya kecil.")]
            [Range(0f, 2f)] public float rotationMultiplier = 1f;

            [Tooltip("Seberapa 'membal' saat muncul. 1.7 = standar, 2.5+ = sangat membal.")]
            [Range(0f, 4f)] public float overshoot = 1.7f;

            [Tooltip("Getar ke samping dalam meter. 0 = tidak bergetar. Dipakai untuk Reject.")]
            [Min(0f)] public float shake;

            [Header("Suara (opsional)")]
            [Tooltip("Satu klip dipilih acak tiap kali muncul. Kosong = tanpa suara.")]
            public AudioClip[] clips;
            [Range(0f, 1f)] public float volume = .9f;
            public Vector2 pitchRange = new Vector2(.97f, 1.03f);
        }

        [SerializeField] private Entry[] entries = new Entry[0];

        public Entry Get(NpcMood mood)
        {
            if (entries == null) return null;

            for (int i = 0; i < entries.Length; i++)
                if (entries[i] != null && entries[i].mood == mood) return entries[i];

            return null;
        }
    }
}
