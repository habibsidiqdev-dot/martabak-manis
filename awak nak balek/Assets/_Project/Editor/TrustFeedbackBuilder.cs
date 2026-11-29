using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TrustSystem.EditorTools
{
    /// <summary>
    /// Menu: Tools > Trust > Tambah Feedback ke NPC Terpilih.
    /// Pilih satu atau banyak NPC (yang punya TrustNpc) di Hierarchy, lalu jalankan menu ini. Untuk tiap NPC:
    ///   - menambah TrustNpcFeedback,
    ///   - membuat anak "FeedbackAnchor" di atas kepala NPC (geser sesuka hati per NPC),
    ///   - mengisi 'Set' dengan TrustFeedbackSet bersama (dibuat otomatis kalau belum ada).
    /// Gambar di Art/UI/Feedback Trust otomatis diubah menjadi Sprite kalau belum.
    /// Aman dijalankan ulang: NPC yang sudah punya TrustNpcFeedback hanya dilengkapi field kosongnya.
    /// Letakkan file ini di folder bernama "Editor" (mis. _Project/Editor/).
    /// </summary>
    public static class TrustFeedbackBuilder
    {
        private const string SetPath = "Assets/_Project/Data/TrustFeedbackSet.asset";
        private const string Folder = "Assets/_Project/Art/UI/Feedback Trust/";
        private const string VeryLikePath = Folder + "Sangat Tepat.png";
        private const string LikePath = Folder + "Tepat.png";
        private const string NeutralPath = Folder + "Silence.png";
        private const string RejectPath = Folder + "Salah FX.png";

        [MenuItem("Tools/Trust/Tambah Feedback ke NPC Terpilih")]
        private static void Build()
        {
            List<TrustNpc> npcs = CollectSelectedNpcs();
            if (npcs.Count == 0)
            {
                EditorUtility.DisplayDialog("Feedback Trust",
                    "Pilih dulu satu atau beberapa NPC (objek yang punya TrustNpc) di Hierarchy, lalu jalankan menu ini lagi.",
                    "OK");
                return;
            }

            TrustFeedbackSet set = GetOrCreateSet();

            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Tambah feedback trust ke NPC");
            int undoGroup = Undo.GetCurrentGroup();

            foreach (TrustNpc npc in npcs)
                Setup(npc, set);

            Undo.CollapseUndoOperations(undoGroup);
            Debug.Log($"Feedback trust dipasang di {npcs.Count} NPC. Geser 'FeedbackAnchor' tiap NPC ke posisi yang kamu mau. " +
                      "Jangan lupa: di TrustNpc.cs panggil _feedback.Play(result.Mood) (lihat petunjuk).");
        }

        private static List<TrustNpc> CollectSelectedNpcs()
        {
            var result = new List<TrustNpc>();

            foreach (GameObject selected in Selection.gameObjects)
            {
                if (selected == null || EditorUtility.IsPersistent(selected)) continue;   // hanya objek di scene

                TrustNpc npc = selected.GetComponentInParent<TrustNpc>(true);
                if (npc == null) npc = selected.GetComponentInChildren<TrustNpc>(true);
                if (npc != null && !result.Contains(npc)) result.Add(npc);
            }

            return result;
        }

        private static void Setup(TrustNpc npc, TrustFeedbackSet set)
        {
            TrustNpcFeedback feedback = npc.GetComponent<TrustNpcFeedback>();
            if (feedback == null) feedback = Undo.AddComponent<TrustNpcFeedback>(npc.gameObject);

            SerializedObject so = new SerializedObject(feedback);

            SerializedProperty setProperty = so.FindProperty("set");
            if (setProperty.objectReferenceValue == null) setProperty.objectReferenceValue = set;

            SerializedProperty anchorProperty = so.FindProperty("anchor");
            if (anchorProperty.objectReferenceValue == null)
            {
                GameObject anchor = new GameObject("FeedbackAnchor");
                Undo.RegisterCreatedObjectUndo(anchor, "Buat FeedbackAnchor");
                anchor.transform.SetParent(npc.transform, false);
                anchor.transform.position = DefaultAnchorPosition(npc);
                anchorProperty.objectReferenceValue = anchor.transform;
            }

            so.ApplyModifiedProperties();
            EditorSceneManager.MarkSceneDirty(npc.gameObject.scene);
        }

        // Sedikit di atas bagian teratas collider NPC; kalau tidak ada collider, 1.8 m di atas pijakan NPC.
        private static Vector3 DefaultAnchorPosition(TrustNpc npc)
        {
            Collider collider = npc.GetComponentInChildren<Collider>();
            if (collider != null)
            {
                Bounds b = collider.bounds;
                return new Vector3(b.center.x, b.max.y + .15f, b.center.z);
            }

            return npc.transform.position + Vector3.up * 1.8f;
        }

        private static TrustFeedbackSet GetOrCreateSet()
        {
            TrustFeedbackSet set = AssetDatabase.LoadAssetAtPath<TrustFeedbackSet>(SetPath);
            if (set != null) return set;

            Sprite veryLike = ImportAsSprite(VeryLikePath);
            Sprite like = ImportAsSprite(LikePath);
            Sprite neutral = ImportAsSprite(NeutralPath);
            Sprite reject = ImportAsSprite(RejectPath);

            if (veryLike == null || like == null || neutral == null || reject == null)
                Debug.LogWarning("Sebagian gambar feedback tidak ditemukan di " + Folder +
                                 ". Isi sprite yang kosong di asset TrustFeedbackSet.");

            set = ScriptableObject.CreateInstance<TrustFeedbackSet>();
            AssetDatabase.CreateAsset(set, SetPath);

            SerializedObject so = new SerializedObject(set);
            SerializedProperty entries = so.FindProperty("entries");
            entries.arraySize = 4;
            //                index  mood               sprite    width  rotMul  overshoot  shake(m)
            SetEntry(entries, 0, NpcMood.VeryLike, veryLike, 1.30f, 1.0f, 2.6f, 0f);
            SetEntry(entries, 1, NpcMood.Like,     like,     .80f,  1.0f, 1.8f, 0f);
            SetEntry(entries, 2, NpcMood.Neutral,  neutral,  .70f,  .35f, 1.0f, 0f);
            SetEntry(entries, 3, NpcMood.Reject,   reject,   .60f,  1.2f, 2.0f, .04f);
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(set);
            AssetDatabase.SaveAssets();
            return set;
        }

        private static void SetEntry(SerializedProperty array, int index, NpcMood mood, Sprite sprite,
            float worldWidth, float rotationMultiplier, float overshoot, float shake)
        {
            SerializedProperty entry = array.GetArrayElementAtIndex(index);
            entry.FindPropertyRelative("mood").enumValueIndex = (int)mood;
            entry.FindPropertyRelative("sprite").objectReferenceValue = sprite;
            entry.FindPropertyRelative("worldWidth").floatValue = worldWidth;
            entry.FindPropertyRelative("rotationMultiplier").floatValue = rotationMultiplier;
            entry.FindPropertyRelative("overshoot").floatValue = overshoot;
            entry.FindPropertyRelative("shake").floatValue = shake;
        }

        /// <summary>Pastikan gambar diimpor sebagai Sprite (2D and UI), lalu kembalikan sprite-nya.</summary>
        private static Sprite ImportAsSprite(string path)
        {
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) return null;

            if (importer.textureType != TextureImporterType.Sprite ||
                importer.spriteImportMode != SpriteImportMode.Single)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
    }
}
