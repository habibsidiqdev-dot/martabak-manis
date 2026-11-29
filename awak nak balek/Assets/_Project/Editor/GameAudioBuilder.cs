using System.Collections.Generic;
using System.IO;
using System.Reflection;
using SusSystem;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace AudioSystem.EditorTools
{
    /// <summary>
    /// Menu: Tools > Audio > Pasang Audio Game...
    /// Memasang semua suara game di scene yang sedang terbuka (Prototype), lalu bisa dijalankan ulang kapan saja
    /// tanpa menduplikasi apa pun:
    ///   - AudioMixer "GameMixer" dengan group Music, Ambience, SFX, Voice, Sus (dibuat kalau belum ada).
    ///   - Objek "GameAudio": ambience (Coffee shop, Crowd) dan musik (Jazz piano), semuanya loop 2D.
    ///   - PlayerAudio di Player: langkah kaki + suara ambil item.
    ///   - DoorAudio di semua Door: suara buka/tutup 3D.
    ///   - UiClickSound: klik semua tombol UI.
    ///   - SusAudio: stinger, detak jantung, bisikan, dan peredaman ambience saat sus naik.
    ///   - TrustResultSound: suara akhir encounter trust (default hanya Trust Win agar tidak bentrok dengan SusAudio).
    ///   - Mengarahkan AudioSource voice over/napas milik IntroCutscene ke group Voice.
    /// BGM 2 sengaja TIDAK dipasang. Klip dicari lewat NAMA FILE (tanpa ekstensi), di folder mana pun.
    /// Letakkan file ini di folder bernama "Editor" (mis. _Project/Editor/).
    /// </summary>
    public class GameAudioBuilder : EditorWindow
    {
        // Nama file klip tanpa ekstensi. Ganti di sini kalau file di-rename.
        private const string ClipOpenDoor = "Open door";
        private const string ClipCloseDoor = "Close door";
        private const string ClipCoffee = "Coffe shop Ambience";   // ejaan "Coffe" mengikuti nama file aslinya
        private const string ClipCrowd = "Crowd Ambience";
        private const string ClipJazz = "Jazz piano sound";
        private const string ClipSteps1 = "Foot steps 1";
        private const string ClipSteps2 = "Foot steps 2";
        private const string ClipSteps3 = "Foot steps 3";
        private const string ClipHeart1 = "Heartbeat 1";
        private const string ClipHeart2 = "Heartbeat 2";
        private const string ClipWhisper = "Whispering 1";
        private const string ClipTake1 = "Take item 1";
        private const string ClipTake2 = "Take item 2";
        private const string ClipClick1 = "UI click 1";
        private const string ClipClick2 = "UI click 2";
        private const string ClipTrustWin = "Trust Win";
        private const string ClipTrustLose = "Trust Lose";

        private const string MixerName = "GameMixer";
        private const string GroupMusic = "Music";
        private const string GroupAmbience = "Ambience";
        private const string GroupSfx = "SFX";
        private const string GroupVoice = "Voice";
        private const string GroupSus = "Sus";

        private const BindingFlags AllFlags =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

        private bool _useMixer = true;
        private bool _ambience = true;
        private bool _player = true;
        private bool _doors = true;
        private bool _uiClick = true;
        private bool _sus = true;
        private bool _trust = true;
        private bool _includeTrustLose = false;
        private bool _routeIntro = true;
        private float _coffeeVolume = .35f;
        private float _crowdVolume = .25f;
        private float _jazzVolume = .30f;

        private Vector2 _scroll;
        private string _report = "";

        [MenuItem("Tools/Audio/Pasang Audio Game...")]
        private static void Open()
        {
            var window = GetWindow<GameAudioBuilder>(true, "Audio Builder", true);
            window.minSize = new Vector2(420f, 560f);
        }

        private void OnGUI()
        {
            EditorGUILayout.HelpBox(
                "Memasang semua suara di scene yang sedang terbuka. Aman dijalankan berkali-kali: " +
                "yang sudah ada diperbarui, bukan digandakan. BGM 2 tidak ikut dipasang.", MessageType.Info);

            EditorGUILayout.Space();
            _useMixer = EditorGUILayout.Toggle("AudioMixer (GameMixer)", _useMixer);
            _ambience = EditorGUILayout.Toggle("Ambience + musik jazz", _ambience);
            _player = EditorGUILayout.Toggle("Langkah kaki + ambil item", _player);
            _doors = EditorGUILayout.Toggle("Suara semua pintu", _doors);
            _uiClick = EditorGUILayout.Toggle("Klik tombol UI", _uiClick);
            _sus = EditorGUILayout.Toggle("Audio Sus (SusAudio)", _sus);
            _trust = EditorGUILayout.Toggle("Audio hasil Trust (TrustResultSound)", _trust);

            if (_trust)
            {
                EditorGUI.indentLevel++;
                _includeTrustLose = EditorGUILayout.Toggle("Sertakan Trust Lose (opsional)", _includeTrustLose);
                EditorGUI.indentLevel--;
            }

            _routeIntro = EditorGUILayout.Toggle("Voice over intro ke group Voice", _routeIntro);

            if (_ambience)
            {
                EditorGUI.indentLevel++;
                _coffeeVolume = EditorGUILayout.Slider("Volume Coffee shop", _coffeeVolume, 0f, 1f);
                _crowdVolume = EditorGUILayout.Slider("Volume Crowd", _crowdVolume, 0f, 1f);
                _jazzVolume = EditorGUILayout.Slider("Volume Jazz piano", _jazzVolume, 0f, 1f);
                EditorGUI.indentLevel--;
            }

            EditorGUILayout.Space();
            if (GUILayout.Button("Pasang di scene aktif", GUILayout.Height(32f)))
                Build();

            if (!string.IsNullOrEmpty(_report))
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Hasil", EditorStyles.boldLabel);
                _scroll = EditorGUILayout.BeginScrollView(_scroll, GUILayout.ExpandHeight(true));
                EditorGUILayout.TextArea(_report, EditorStyles.wordWrappedLabel);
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
            Undo.SetCurrentGroupName("Pasang audio game");
            int undoGroup = Undo.GetCurrentGroup();

            // 1) Klip
            AudioClip openDoor = Clip(ClipOpenDoor, report);
            AudioClip closeDoor = Clip(ClipCloseDoor, report);
            AudioClip coffee = Clip(ClipCoffee, report);
            AudioClip crowd = Clip(ClipCrowd, report);
            AudioClip jazz = Clip(ClipJazz, report);
            AudioClip steps1 = Clip(ClipSteps1, report);
            AudioClip steps2 = Clip(ClipSteps2, report);
            AudioClip steps3 = Clip(ClipSteps3, report);
            AudioClip heart1 = Clip(ClipHeart1, report);
            AudioClip heart2 = Clip(ClipHeart2, report);
            AudioClip whisper = Clip(ClipWhisper, report);
            AudioClip take1 = Clip(ClipTake1, report);
            AudioClip take2 = Clip(ClipTake2, report);
            AudioClip click1 = Clip(ClipClick1, report);
            AudioClip click2 = Clip(ClipClick2, report);
            AudioClip trustWin = _trust ? Clip(ClipTrustWin, report) : null;
            AudioClip trustLose = (_trust && _includeTrustLose) ? Clip(ClipTrustLose, report) : null;

            // 2) Mixer + group
            AudioMixer mixer = _useMixer ? FindOrCreateMixer(openDoor, report) : null;
            AudioMixerGroup gMusic = FindGroup(mixer, GroupMusic, report);
            AudioMixerGroup gAmbience = FindGroup(mixer, GroupAmbience, report);
            AudioMixerGroup gSfx = FindGroup(mixer, GroupSfx, report);
            AudioMixerGroup gVoice = FindGroup(mixer, GroupVoice, report);
            AudioMixerGroup gSus = FindGroup(mixer, GroupSus, report);

            GameObject root = GetOrCreate(null, "GameAudio", scene);

            // 3) Ambience + musik
            AudioSource coffeeSource = null, crowdSource = null, jazzSource = null;
            if (_ambience)
            {
                GameObject ambience = GetOrCreate(root.transform, "Ambience", scene);
                GameObject music = GetOrCreate(root.transform, "Music", scene);

                coffeeSource = SetupSource(GetOrCreate(ambience.transform, "Coffee Shop", scene),
                    coffee, loop: true, playOnAwake: true, _coffeeVolume, gAmbience);
                crowdSource = SetupSource(GetOrCreate(ambience.transform, "Crowd", scene),
                    crowd, loop: true, playOnAwake: true, _crowdVolume, gAmbience);
                jazzSource = SetupSource(GetOrCreate(music.transform, "Jazz Piano", scene),
                    jazz, loop: true, playOnAwake: true, _jazzVolume, gMusic);

                report.Add("Ambience + musik: Coffee shop, Crowd, Jazz piano dipasang (loop, 2D).");
            }

            // 4) Player
            if (_player) SetupPlayer(steps1, steps2, steps3, take1, take2, gSfx, report);

            // 5) Pintu
            if (_doors) SetupDoors(openDoor, closeDoor, gSfx, report);

            // 6) Klik UI
            if (_uiClick) SetupUiClick(root, click1, click2, gSfx, scene, report);

            // 7) Sus
            if (_sus)
                SetupSus(root, scene, heart1, heart2, whisper, gSus, coffeeSource, crowdSource, jazzSource, report);

            // 8) Trust Result
            if (_trust)
                SetupTrustResult(root, trustWin, trustLose, _includeTrustLose, gSfx, scene, report);

            // 9) Voice over intro
            if (_routeIntro) RouteIntro(gVoice, report);

            EditorSceneManager.MarkSceneDirty(scene);
            Undo.CollapseUndoOperations(undoGroup);

            report.Add("");
            report.Add("Selesai. Simpan scene (Ctrl+S) lalu tes di Play Mode.");
            _report = string.Join("\n", report);
            Debug.Log("[Audio Builder]\n" + _report);
            Repaint();
        }

        // ---------- Bagian-bagian ----------

        private static void SetupPlayer(AudioClip steps1, AudioClip steps2, AudioClip steps3,
            AudioClip take1, AudioClip take2, AudioMixerGroup sfx, List<string> report)
        {
            PlayerMovement movement = FindFirstObjectByType<PlayerMovement>(FindObjectsInactive.Include);
            if (movement == null)
            {
                report.Add("PERINGATAN: PlayerMovement tidak ditemukan, PlayerAudio dilewati.");
                return;
            }

            PlayerAudio audio = movement.GetComponent<PlayerAudio>();
            if (audio == null) audio = Undo.AddComponent<PlayerAudio>(movement.gameObject);

            var so = new SerializedObject(audio);
            SetObjects(so.FindProperty("footstepLoops"), steps1, steps2, steps3);
            SetObjects(so.FindProperty("itemClips"), take1, take2);
            SetReference(so.FindProperty("footstepOutput"), sfx);
            SetReference(so.FindProperty("itemOutput"), sfx);
            so.ApplyModifiedProperties();
            PrefabUtility.RecordPrefabInstancePropertyModifications(audio);

            report.Add($"Player (\"{movement.name}\"): langkah kaki (3 klip) + suara ambil item dipasang.");
        }

        private static void SetupDoors(AudioClip open, AudioClip close, AudioMixerGroup sfx, List<string> report)
        {
            Door[] doors = FindObjectsByType<Door>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (doors.Length == 0)
            {
                report.Add("PERINGATAN: tidak ada Door di scene, suara pintu dilewati.");
                return;
            }

            for (int i = 0; i < doors.Length; i++)
            {
                DoorAudio audio = doors[i].GetComponent<DoorAudio>();
                if (audio == null) audio = Undo.AddComponent<DoorAudio>(doors[i].gameObject);

                var so = new SerializedObject(audio);
                SetReference(so.FindProperty("openClip"), open);
                SetReference(so.FindProperty("closeClip"), close);
                SetReference(so.FindProperty("output"), sfx);
                so.ApplyModifiedProperties();
                PrefabUtility.RecordPrefabInstancePropertyModifications(audio);
            }

            report.Add($"Pintu: DoorAudio dipasang di {doors.Length} Door (buka/tutup, 3D, jangkauan 2 sampai 14 meter).");
        }

        private static void SetupUiClick(GameObject root, AudioClip click1, AudioClip click2,
            AudioMixerGroup sfx, Scene scene, List<string> report)
        {
            UiClickSound ui = FindFirstObjectByType<UiClickSound>(FindObjectsInactive.Include);
            if (ui == null)
            {
                GameObject go = GetOrCreate(root.transform, "UI Click", scene);
                ui = Undo.AddComponent<UiClickSound>(go);
            }

            var so = new SerializedObject(ui);
            SetReference(so.FindProperty("clickClip"), click1);
            SetReference(so.FindProperty("confirmClip"), click2);
            SetReference(so.FindProperty("output"), sfx);

            // Tombol Start Game di menu memakai klip konfirmasi (UI click 2).
            MainMenuController menu = FindFirstObjectByType<MainMenuController>(FindObjectsInactive.Include);
            SerializedProperty confirm = so.FindProperty("confirmButtons");
            if (menu != null && confirm != null)
            {
                SerializedProperty startProp = new SerializedObject(menu).FindProperty("startButton");
                Button start = startProp != null ? startProp.objectReferenceValue as Button : null;
                if (start != null) SetObjects(confirm, start);
            }

            so.ApplyModifiedProperties();
            report.Add("Klik UI: UI click 1 untuk semua tombol, UI click 2 untuk tombol Start Game.");
        }

        private static void SetupSus(GameObject root, Scene scene, AudioClip heart1, AudioClip heart2,
            AudioClip whisper, AudioMixerGroup gSus, AudioSource coffee, AudioSource crowd, AudioSource jazz,
            List<string> report)
        {
            SusManager manager = FindFirstObjectByType<SusManager>(FindObjectsInactive.Include);
            if (manager == null)
            {
                report.Add("PERINGATAN: SusManager tidak ada di scene, SusAudio dilewati " +
                           "(buat dulu lewat Tools > Sus > Buat UI Sus).");
                return;
            }

            SerializedProperty maxProp = new SerializedObject(manager).FindProperty("maxBars");
            int max = maxProp != null ? Mathf.Max(1, maxProp.intValue) : 4;

            SusAudio sus = FindFirstObjectByType<SusAudio>(FindObjectsInactive.Include);
            GameObject susObject = sus != null ? sus.gameObject : GetOrCreate(root.transform, "SusAudio", scene);
            if (sus == null) sus = Undo.AddComponent<SusAudio>(susObject);

            AudioSource stinger = SetupSource(GetOrCreate(susObject.transform, "Stinger", scene),
                null, loop: false, playOnAwake: false, 1f, gSus);
            AudioSource heartSlow = SetupSource(GetOrCreate(susObject.transform, "Heartbeat 1", scene),
                heart1, loop: true, playOnAwake: false, 0f, gSus);
            AudioSource heartFast = SetupSource(GetOrCreate(susObject.transform, "Heartbeat 2", scene),
                heart2, loop: true, playOnAwake: false, 0f, gSus);
            AudioSource whisperSource = SetupSource(GetOrCreate(susObject.transform, "Whisper", scene),
                whisper, loop: true, playOnAwake: false, 0f, gSus);

            // Low-pass di ambience + musik, supaya bisa diredam saat sus naik.
            var muffled = new List<AudioSource>();
            if (coffee != null) muffled.Add(coffee);
            if (crowd != null) muffled.Add(crowd);
            if (jazz != null) muffled.Add(jazz);

            var filters = new List<AudioLowPassFilter>();
            for (int i = 0; i < muffled.Count; i++)
            {
                AudioLowPassFilter filter = muffled[i].GetComponent<AudioLowPassFilter>();
                if (filter == null) filter = Undo.AddComponent<AudioLowPassFilter>(muffled[i].gameObject);
                filter.cutoffFrequency = 22000f;
                filters.Add(filter);
            }

            var so = new SerializedObject(sus);
            SetReference(so.FindProperty("sfxSource"), stinger);

            // r = sisa bar menuju penuh (r = 1 artinya tahap warning).
            SerializedProperty layers = so.FindProperty("layers");
            layers.arraySize = 3;
            FillLayer(layers.GetArrayElementAtIndex(0), "Heartbeat pelan", heartSlow,
                Levels(max, (i, r) => i >= 2 && r >= 2 ? .35f : 0f));
            FillLayer(layers.GetArrayElementAtIndex(1), "Heartbeat cepat", heartFast,
                Levels(max, (i, r) => i >= 1 && r == 1 ? .8f : 0f));
            FillLayer(layers.GetArrayElementAtIndex(2), "Bisikan", whisperSource,
                Levels(max, (i, r) => i >= 1 && r >= 1
                    ? Mathf.Lerp(.10f, .45f, Mathf.Clamp01((i - 1f) / Mathf.Max(1f, max - 2f)))
                    : 0f));

            SerializedProperty targets = so.FindProperty("muffleTargets");
            targets.arraySize = muffled.Count;
            for (int i = 0; i < muffled.Count; i++)
            {
                SerializedProperty element = targets.GetArrayElementAtIndex(i);
                SetReference(element.FindPropertyRelative("source"), muffled[i]);
                SetReference(element.FindPropertyRelative("filter"), filters[i]);
            }

            SetFloats(so.FindProperty("cutoffByLevel"),
                Levels(max, (i, r) => r <= 0 ? 1200f : r == 1 ? 3500f : r == 2 ? 12000f : 22000f));
            SetFloats(so.FindProperty("volumeScaleByLevel"),
                Levels(max, (i, r) => r <= 0 ? .35f : r == 1 ? .75f : r == 2 ? .92f : 1f));

            so.ApplyModifiedProperties();

            report.Add($"Sus ({max} bar): heartbeat pelan mulai di 2 bar, heartbeat cepat + peredaman kuat di tahap " +
                       "warning, bisikan naik per bar, semua dipotong saat penuh.");
            report.Add("   Stinger (suara pendek saat sus naik) masih KOSONG karena belum ada klipnya di folder Audio. " +
                       "Isi Rise Stingers dan Maxed Stinger di komponen SusAudio kalau sudah punya.");
        }

        private static void SetupTrustResult(GameObject root, AudioClip winClip, AudioClip loseClip,
            bool includeLose, AudioMixerGroup sfx, Scene scene, List<string> report)
        {
            TrustResultSound trustSound = FindFirstObjectByType<TrustResultSound>(FindObjectsInactive.Include);
            if (trustSound == null)
            {
                GameObject go = GetOrCreate(root.transform, "TrustResult", scene);
                trustSound = Undo.AddComponent<TrustResultSound>(go);
            }

            var so = new SerializedObject(trustSound);
            SetObjects(so.FindProperty("winClips"), winClip);
            if (includeLose && loseClip != null)
                SetObjects(so.FindProperty("loseClips"), loseClip);
            else
                SetObjects(so.FindProperty("loseClips"));
            SetReference(so.FindProperty("output"), sfx);
            so.ApplyModifiedProperties();

            if (includeLose && loseClip != null)
                report.Add("Trust Result: Trust Win + Trust Lose dipasang (route ke group SFX).");
            else
                report.Add("Trust Result: hanya Trust Win dipasang (Trust Lose dikosongkan agar tidak bentrok dengan SusAudio).");
        }

        private static void RouteIntro(AudioMixerGroup gVoice, List<string> report)
        {
            IntroCutscene intro = FindFirstObjectByType<IntroCutscene>(FindObjectsInactive.Include);
            if (intro == null)
            {
                report.Add("IntroCutscene tidak ada di scene ini, voice over dilewati.");
                return;
            }

            var so = new SerializedObject(intro);
            AudioSource voice = ReferenceOf(so.FindProperty("voiceSource")) as AudioSource;
            AudioSource breath = ReferenceOf(so.FindProperty("breathSource")) as AudioSource;

            if (gVoice != null)
            {
                if (voice != null) { Undo.RecordObject(voice, "Route voice"); voice.outputAudioMixerGroup = gVoice; }
                if (breath != null) { Undo.RecordObject(breath, "Route napas"); breath.outputAudioMixerGroup = gVoice; }
                report.Add("Intro: AudioSource voice over dan napas diarahkan ke group Voice " +
                           "(7 voice over sudah terpasang di baris dialog, tidak diubah).");
            }

            if (breath != null && breath.clip == null)
                report.Add("   CATATAN: AudioSource napas di intro belum punya klip, jadi napas terengah belum berbunyi. " +
                           "Tidak ada klip napas di folder Audio.");
        }

        // ---------- Mixer ----------

        private AudioMixer FindOrCreateMixer(AudioClip locationHint, List<string> report)
        {
            foreach (string guid in AssetDatabase.FindAssets(MixerName + " t:AudioMixer"))
            {
                string existing = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(existing) != MixerName) continue;

                report.Add($"Mixer: memakai {existing}.");
                return AssetDatabase.LoadAssetAtPath<AudioMixer>(existing);
            }

            // Taruh di folder Audio (satu tingkat di atas folder klip), atau Assets kalau tidak ketahuan.
            string folder = "Assets";
            if (locationHint != null)
            {
                string clipFolder = Path.GetDirectoryName(AssetDatabase.GetAssetPath(locationHint));
                string parent = clipFolder != null ? Path.GetDirectoryName(clipFolder) : null;
                string chosen = !string.IsNullOrEmpty(parent) ? parent : clipFolder;
                if (!string.IsNullOrEmpty(chosen)) folder = chosen.Replace('\\', '/');
            }

            string path = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + MixerName + ".mixer");
            AudioMixer created = TryCreateMixer(path,
                new[] { GroupMusic, GroupAmbience, GroupSfx, GroupVoice, GroupSus }, report);

            if (created != null)
            {
                report.Add($"Mixer: {path} dibuat dengan group Music, Ambience, SFX, Voice, Sus.");
                EditorGUIUtility.PingObject(created);
                return created;
            }

            report.Add("PERINGATAN: AudioMixer tidak bisa dibuat otomatis (Unity tidak membuka fitur ini untuk script). " +
                       "Semua suara tetap dipasang, hanya belum lewat mixer. Buat manual: klik kanan folder Audio > " +
                       $"Create > Audio > Audio Mixer, namai \"{MixerName}\", lalu di tab Groups klik kanan Master > " +
                       "Add child group untuk Music, Ambience, SFX, Voice, Sus. Setelah itu jalankan builder ini lagi.");
            return null;
        }

        // Unity tidak menyediakan API publik untuk membuat AudioMixer lewat script, jadi dipakai refleksi
        // ke kelas internal editor. Semua dibungkus try/catch: kalau gagal, builder lanjut tanpa mixer.
        private static AudioMixer TryCreateMixer(string path, string[] groupNames, List<string> report)
        {
            try
            {
                System.Type controllerType = null;
                foreach (Assembly assembly in System.AppDomain.CurrentDomain.GetAssemblies())
                {
                    controllerType = assembly.GetType("UnityEditor.Audio.AudioMixerController");
                    if (controllerType != null) break;
                }

                if (controllerType == null) return null;

                MethodInfo create = FindMethod(controllerType, "CreateMixerControllerAtPath", 1);
                MethodInfo newGroup = FindMethod(controllerType, "CreateNewGroup", 2);
                MethodInfo addChild = FindMethod(controllerType, "AddChildToParent", 2);
                PropertyInfo masterProp = controllerType.GetProperty("masterGroup", AllFlags);
                if (create == null || newGroup == null || addChild == null || masterProp == null) return null;

                object controller = create.Invoke(null, new object[] { path });
                if (controller == null) return null;

                object master = masterProp.GetValue(controller, null);
                for (int i = 0; i < groupNames.Length; i++)
                {
                    object group = newGroup.Invoke(controller, new object[] { groupNames[i], false });
                    addChild.Invoke(controller, new object[] { group, master });
                }

                EditorUtility.SetDirty(controller as Object);
                AssetDatabase.SaveAssets();
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                return AssetDatabase.LoadAssetAtPath<AudioMixer>(path);
            }
            catch (System.Exception exception)
            {
                report.Add("   (detail teknis: " + exception.GetBaseException().Message + ")");
                return null;
            }
        }

        private static MethodInfo FindMethod(System.Type type, string methodName, int parameterCount)
        {
            foreach (MethodInfo method in type.GetMethods(AllFlags))
                if (method.Name == methodName && method.GetParameters().Length == parameterCount)
                    return method;

            return null;
        }

        private static AudioMixerGroup FindGroup(AudioMixer mixer, string groupName, List<string> report)
        {
            if (mixer == null) return null;

            AudioMixerGroup[] found = mixer.FindMatchingGroups("Master/" + groupName);
            if (found != null && found.Length > 0) return found[0];

            report.Add($"PERINGATAN: group \"{groupName}\" tidak ada di mixer {mixer.name}, suara itu tidak diarahkan ke group.");
            return null;
        }

        // ---------- Helper umum ----------

        private static AudioClip Clip(string fileName, List<string> report)
        {
            foreach (string guid in AssetDatabase.FindAssets(fileName + " t:AudioClip"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) == fileName)
                    return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            }

            report.Add($"PERINGATAN: klip \"{fileName}\" tidak ditemukan di project.");
            return null;
        }

        private static GameObject GetOrCreate(Transform parent, string objectName, Scene scene)
        {
            if (parent != null)
            {
                Transform existing = parent.Find(objectName);
                if (existing != null) return existing.gameObject;
            }
            else
            {
                foreach (GameObject rootObject in scene.GetRootGameObjects())
                    if (rootObject.name == objectName) return rootObject;
            }

            GameObject created = new GameObject(objectName);
            Undo.RegisterCreatedObjectUndo(created, "Buat " + objectName);
            if (parent != null) created.transform.SetParent(parent, false);
            else SceneManager.MoveGameObjectToScene(created, scene);
            return created;
        }

        private static AudioSource SetupSource(GameObject go, AudioClip clip, bool loop, bool playOnAwake,
            float volume, AudioMixerGroup group)
        {
            AudioSource source = go.GetComponent<AudioSource>();
            if (source == null) source = Undo.AddComponent<AudioSource>(go);

            Undo.RecordObject(source, "Atur AudioSource");
            source.clip = clip;
            source.loop = loop;
            source.playOnAwake = playOnAwake;
            source.volume = volume;
            source.spatialBlend = 0f;
            source.outputAudioMixerGroup = group;
            EditorUtility.SetDirty(source);
            return source;
        }

        private static void FillLayer(SerializedProperty layer, string layerName, AudioSource source, float[] volumes)
        {
            layer.FindPropertyRelative("name").stringValue = layerName;
            SetReference(layer.FindPropertyRelative("source"), source);
            SetFloats(layer.FindPropertyRelative("volumeByLevel"), volumes);
            layer.FindPropertyRelative("pitchByLevel").arraySize = 0;
        }

        // Nilai untuk jumlah bar terisi 0..max. Parameter: (bar terisi, sisa bar menuju penuh).
        private static float[] Levels(int max, System.Func<int, int, float> value)
        {
            var result = new float[max + 1];
            for (int i = 0; i <= max; i++) result[i] = value(i, max - i);
            return result;
        }

        private static void SetFloats(SerializedProperty property, float[] values)
        {
            if (property == null) return;

            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
                property.GetArrayElementAtIndex(i).floatValue = values[i];
        }

        private static void SetObjects(SerializedProperty property, params Object[] objects)
        {
            if (property == null) return;

            var valid = new List<Object>();
            for (int i = 0; i < objects.Length; i++)
                if (objects[i] != null) valid.Add(objects[i]);

            property.arraySize = valid.Count;
            for (int i = 0; i < valid.Count; i++)
                property.GetArrayElementAtIndex(i).objectReferenceValue = valid[i];
        }

        private static void SetReference(SerializedProperty property, Object value)
        {
            if (property != null) property.objectReferenceValue = value;
        }

        private static Object ReferenceOf(SerializedProperty property) =>
            property != null ? property.objectReferenceValue : null;
    }
}