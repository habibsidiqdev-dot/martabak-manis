using System.Collections.Generic;
using System.Reflection;
using SusSystem;
using TrustSystem;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

namespace EndingSystem.EditorTools
{
    /// <summary>
    /// Menu: Tools > Ending > Bangun Urutan Ending...
    /// Memasang urutan ending LENGKAP di scene yang sedang terbuka:
    ///   - Objek "EndingSequence" + komponen EndingSequence (dipakai ulang kalau sudah ada).
    ///   - "SebastianDoorwayPoint" dan "SitCameraPoint" (dipakai apa adanya kalau sudah ada; kalau belum,
    ///     dibuat dengan posisi/rotasi di jendela ini).
    ///   - Mengisi referensi: Sebastian (NPC dengan TrustNpc) dan gerbang akhir
    ///     (Door yang butuh Item_KunciGerbang, atau bernama "Pintu Keluar"). Field yang sudah kamu isi tidak ditimpa.
    ///   - Menyambung event: Pintu Keluar > On Opened -> PlayGoodEnding dan SusManager > On Maxed -> PlayGameOver.
    ///     Pemanggilan "Show" lama di kedua event itu dibuang kalau targetnya sudah hilang (sisa EndingScreen).
    ///
    /// Good Credits Scene, Game Over Credits Scene, dan Ending Dialogue TIDAK diisi di sini: isi sendiri di Inspector EndingSequence.
    /// Walk Targets (jalan keluar ending biasa) TIDAK dibuat: susun sendiri setelah area luar jadi.
    /// Aman dijalankan berulang kali. Letakkan file ini di folder bernama "Editor".
    /// </summary>
    public class EndingSequenceBuilder : EditorWindow
    {
        private Vector3 _doorwayPosition = new Vector3(11.47f, 0f, 12.382f);
        private Vector3 _doorwayEuler = new Vector3(0f, -90f, 0f);
        private Vector3 _sitPosition = new Vector3(12.913f, 0.431f, 12.382f);
        private Vector3 _sitEuler = new Vector3(-21.549f, -90f, 0f);

        private string _report;
        private Vector2 _scroll;

        [MenuItem("Tools/Ending/Bangun Urutan Ending...")]
        private static void Open()
        {
            var window = GetWindow<EndingSequenceBuilder>(true, "Ending Builder", true);
            window.minSize = new Vector2(420f, 460f);
        }

        private void OnGUI()
        {
            EditorGUILayout.HelpBox(
                "Memasang EndingSequence di scene yang sedang terbuka, mengisi referensinya, dan menyambung event " +
                "gerbang akhir (ending biasa) dan SusManager (game over). Walk Targets kamu susun sendiri.",
                MessageType.Info);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Titik (dipakai hanya kalau objeknya belum ada di scene)", EditorStyles.boldLabel);
            _doorwayPosition = EditorGUILayout.Vector3Field("Doorway: posisi", _doorwayPosition);
            _doorwayEuler = EditorGUILayout.Vector3Field("Doorway: rotasi", _doorwayEuler);
            _sitPosition = EditorGUILayout.Vector3Field("Sit Camera: posisi", _sitPosition);
            _sitEuler = EditorGUILayout.Vector3Field("Sit Camera: rotasi", _sitEuler);

            EditorGUILayout.Space();
            if (GUILayout.Button("Bangun di scene aktif", GUILayout.Height(32f)))
                Build();

            if (!string.IsNullOrEmpty(_report))
            {
                EditorGUILayout.Space();
                _scroll = EditorGUILayout.BeginScrollView(_scroll);
                EditorGUILayout.HelpBox(_report, MessageType.None);
                EditorGUILayout.EndScrollView();
            }
        }

        // ---------- Membangun ----------

        private void Build()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded)
            {
                _report = "Tidak ada scene aktif. Buka scene Prototype dulu.";
                return;
            }

            var report = new List<string>();

            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Bangun urutan ending");
            int undoGroup = Undo.GetCurrentGroup();

            // 1) EndingSequence
            EndingSequence sequence = FindFirstObjectByType<EndingSequence>(FindObjectsInactive.Include);
            if (sequence == null)
            {
                var go = new GameObject("EndingSequence");
                Undo.RegisterCreatedObjectUndo(go, "Buat EndingSequence");
                sequence = Undo.AddComponent<EndingSequence>(go);
                report.Add("EndingSequence: dibuat.");
            }
            else
            {
                report.Add($"EndingSequence: memakai yang sudah ada (\"{sequence.name}\").");
            }

            // 2) Titik Sebastian dan kamera
            Transform doorway = FindOrCreatePoint("SebastianDoorwayPoint", _doorwayPosition, _doorwayEuler, report);
            Transform sit = FindOrCreatePoint("SitCameraPoint", _sitPosition, _sitEuler, report);

            // 3) Cari objek-objek yang sudah ada di scene
            TrustNpc sebastian = FindSebastian();
            Door gate = FindGate();
            SusManager sus = FindFirstObjectByType<SusManager>(FindObjectsInactive.Include);

            // 4) Isi referensi (hanya yang masih kosong)
            var so = new SerializedObject(sequence);
            AssignIfEmpty(so, "sebastian", sebastian != null ? sebastian.transform : null, "Sebastian", report);
            AssignIfEmpty(so, "doorwayPoint", doorway, "Doorway Point", report);
            AssignIfEmpty(so, "sitCameraPoint", sit, "Sit Camera Point", report);
            AssignIfEmpty(so, "gateDoor", gate, "Gate Door", report);
            so.ApplyModifiedProperties();
            PrefabUtility.RecordPrefabInstancePropertyModifications(sequence);

            // 5) Sambungkan event
            if (gate != null)
            {
                FieldInfo field = typeof(Door).GetField("onOpened", BindingFlags.NonPublic | BindingFlags.Instance);
                var onOpened = field != null ? field.GetValue(gate) as UnityEvent : null;
                if (onOpened != null)
                    WireEvent(onOpened, gate, sequence, sequence.PlayGoodEnding, "PlayGoodEnding",
                        "Pintu Keluar > On Opened", report);
                else
                    report.Add("PERINGATAN: event On Opened milik Door tidak bisa diakses. Sambungkan manual ke PlayGoodEnding.");
            }
            else
            {
                report.Add("PERINGATAN: gerbang akhir tidak ditemukan (Door yang butuh Item_KunciGerbang / bernama " +
                           "\"Pintu Keluar\"). Sambungkan manual: Door > On Opened -> EndingSequence > PlayGoodEnding.");
            }

            if (sus != null)
                WireEvent(sus.OnMaxed, sus, sequence, sequence.PlayGameOver, "PlayGameOver",
                    "SusManager > On Maxed", report);
            else
                report.Add("PERINGATAN: SusManager tidak ada di scene. Buat dulu lewat Tools > Sus > Buat UI Sus, " +
                           "lalu sambungkan On Maxed -> EndingSequence > PlayGameOver.");

            report.Add("Credits Scene: isi sendiri di EndingSequence (Good Credits Scene = CreditsGood, " +
                       "Game Over Credits Scene = CreditsBad). Tanpa itu, ending berhenti di layar putih/hitam.");
            report.Add("Walk Targets: kosong, isi sendiri (titik jalan pemain ke luar gerbang untuk ending biasa). " +
                       "Selama kosong, pemain diam di tempat dan layar tetap memutih.");
            report.Add("Fade Audio: aktif (volume master dipelankan, dipulihkan menu saat scene dimuat ulang).");

            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(scene);

            Selection.activeGameObject = sequence.gameObject;
            EditorGUIUtility.PingObject(sequence);

            _report = string.Join("\n", report);
            Debug.Log("[Ending] Urutan ending dibangun:\n" + _report, sequence);
        }

        // ---------- Pencarian ----------

        private static Transform FindOrCreatePoint(string pointName, Vector3 position, Vector3 euler, List<string> report)
        {
            Transform[] all = FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name == pointName)
                {
                    report.Add($"{pointName}: memakai yang sudah ada (posisi tidak diubah).");
                    return all[i];
                }
            }

            var go = new GameObject(pointName);
            Undo.RegisterCreatedObjectUndo(go, "Buat " + pointName);
            go.transform.SetPositionAndRotation(position, Quaternion.Euler(euler));

            int layer = LayerMask.NameToLayer("Interact");
            if (layer >= 0) go.layer = layer;

            report.Add($"{pointName}: dibuat di {position}.");
            return go.transform;
        }

        // NPC yang namanya memuat "Sebastian" atau "Concierge" (mis. "NPC_Concierge (Sebastian)").
        private static TrustNpc FindSebastian()
        {
            TrustNpc[] npcs = FindObjectsByType<TrustNpc>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < npcs.Length; i++)
            {
                string n = npcs[i].name;
                if (n.Contains("Sebastian") || n.Contains("Concierge")) return npcs[i];
            }

            return null;
        }

        // Gerbang akhir: Door yang butuh Item_KunciGerbang, atau bernama "Pintu Keluar".
        private static Door FindGate()
        {
            Door[] doors = FindObjectsByType<Door>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Door byName = null;

            for (int i = 0; i < doors.Length; i++)
            {
                var so = new SerializedObject(doors[i]);

                SerializedProperty items = so.FindProperty("requiredItems");
                if (items != null)
                {
                    for (int j = 0; j < items.arraySize; j++)
                    {
                        Object item = items.GetArrayElementAtIndex(j).objectReferenceValue;
                        if (item != null && item.name == "Item_KunciGerbang") return doors[i];
                    }
                }

                SerializedProperty doorName = so.FindProperty("doorName");
                if (byName == null && doorName != null && doorName.stringValue == "Pintu Keluar") byName = doors[i];
            }

            return byName;
        }

        // ---------- Penyambungan ----------

        private static void AssignIfEmpty(SerializedObject so, string field, Object value, string label, List<string> report)
        {
            SerializedProperty property = so.FindProperty(field);
            if (property == null)
            {
                report.Add($"PERINGATAN: field '{field}' tidak ada di EndingSequence.");
                return;
            }

            if (value == null)
            {
                if (property.objectReferenceValue == null)
                    report.Add($"PERINGATAN: {label} tidak ditemukan, isi manual di EndingSequence.");
                return;
            }

            if (property.objectReferenceValue != null && property.objectReferenceValue != value)
            {
                report.Add($"{label}: sudah terisi ({property.objectReferenceValue.name}), tidak diubah.");
                return;
            }

            property.objectReferenceValue = value;
            report.Add($"{label}: {value.name}.");
        }

        private static void WireEvent(UnityEvent unityEvent, Object owner, EndingSequence sequence,
            UnityAction action, string methodName, string label, List<string> report)
        {
            Undo.RecordObject(owner, "Sambung event ending");

            // Buang pemanggilan "Show" yang lama yang targetnya sudah hilang (sisa EndingScreen yang sudah dihapus).
            int removed = 0;
            for (int i = unityEvent.GetPersistentEventCount() - 1; i >= 0; i--)
            {
                Object target = unityEvent.GetPersistentTarget(i);
                string method = unityEvent.GetPersistentMethodName(i);
                if (method == "Show" && target == null)
                {
                    UnityEventTools.RemovePersistentListener(unityEvent, i);
                    removed++;
                }
            }

            bool alreadyWired = false;
            for (int i = 0; i < unityEvent.GetPersistentEventCount(); i++)
            {
                if (unityEvent.GetPersistentTarget(i) == sequence && unityEvent.GetPersistentMethodName(i) == methodName)
                    alreadyWired = true;
            }

            if (!alreadyWired) UnityEventTools.AddVoidPersistentListener(unityEvent, action);

            EditorUtility.SetDirty(owner);
            PrefabUtility.RecordPrefabInstancePropertyModifications(owner);

            report.Add($"{label} -> EndingSequence.{methodName}" +
                       (alreadyWired ? " (sudah tersambung)" : " (disambungkan)") +
                       (removed > 0 ? $"; {removed} pemanggilan Show lama (target hilang) dibuang." : "."));
        }
    }
}