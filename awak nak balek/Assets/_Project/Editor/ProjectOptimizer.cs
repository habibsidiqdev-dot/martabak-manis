// Taruh di: Assets/_Project/Editor/ProjectOptimizer.cs
// Menu: Tools > Optimize > ...
// SARAN: commit git / backup dulu sebelum menjalankan. Semua perubahan bisa dibalikin lewat git.
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

public static class ProjectOptimizer
{
    // ===================== Bagian yang boleh kamu ubah =====================
    // SSAO = bayangan gelap halus di sudut/kolong. Matikan = lebih ringan, tampilan sedikit lebih datar.
    const bool DisableSSAO = true;

    // Nama GameObject light yang shadow-nya mau TETAP nyala (maksimal 1-2 lampu utama).
    // Contoh: { "Lampu Bar", "Lampu Gantung 1" }
    static readonly string[] KeepShadowOn = { };

    static readonly string[] SearchFolders = { "Assets/_Project", "Assets/Procedural Skybox 2.0 Lite" };

    // Batas ukuran texture per jenis (piksel sisi terpanjang). Hanya MENURUNKAN, tidak pernah menaikkan.
    static int MaxSizeFor(string path)
    {
        if (path.Contains("/Image/Item/")) return 512;                  // ikon item inventory
        if (path.Contains("/UI/Main Menu/") || path.Contains("Ttutorial")
            || path.Contains("Sprite I Wanna Go Home")) return 2048;    // gambar layar penuh
        return 1024;                                                    // karakter, wheel, UI lain
    }
    // =======================================================================

    [MenuItem("Tools/Optimize/Jalankan Semua")]
    static void RunAll()
    {
        Textures();
        Audio();
        Urp();
        Lights();   // terakhir, karena membuka scene satu per satu
    }

    // ---------------------------------------------------------------- Texture
    [MenuItem("Tools/Optimize/1. Texture (kompres + kecilkan)")]
    static void Textures()
    {
        int changed = 0;
        AssetDatabase.StartAssetEditing();
        try
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", SearchFolders))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                TextureImporter imp = AssetImporter.GetAtPath(path) as TextureImporter;
                if (imp == null) continue;

                bool dirty = false;

                int target = MaxSizeFor(path);
                if (imp.maxTextureSize > target) { imp.maxTextureSize = target; dirty = true; }

                // Vignette itu gradasi halus -> pakai HQ supaya tidak "banding".
                TextureImporterCompression comp = path.Contains("Vignette")
                    ? TextureImporterCompression.CompressedHQ
                    : TextureImporterCompression.Compressed;
                if (imp.textureCompression != comp) { imp.textureCompression = comp; dirty = true; }

                // Crunch bikin import/build jauh lebih lama.
                if (imp.crunchedCompression) { imp.crunchedCompression = false; dirty = true; }

                if (dirty) { imp.SaveAndReimport(); changed++; }
            }
        }
        finally { AssetDatabase.StopAssetEditing(); }

        AssetDatabase.SaveAssets();
        Debug.Log("[Optimize] Texture diubah: " + changed);
    }

    // ------------------------------------------------------------------ Audio
    [MenuItem("Tools/Optimize/2. Audio (streaming untuk klip panjang)")]
    static void Audio()
    {
        int changed = 0;
        AssetDatabase.StartAssetEditing();
        try
        {
            foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", SearchFolders))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                AudioImporter imp = AssetImporter.GetAtPath(path) as AudioImporter;
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (imp == null || clip == null) continue;

                AudioClipLoadType type =
                    clip.length > 20f ? AudioClipLoadType.Streaming :            // BGM, ambience
                    clip.length > 4f  ? AudioClipLoadType.CompressedInMemory :   // voice over
                                        AudioClipLoadType.DecompressOnLoad;      // SFX pendek

                AudioImporterSampleSettings s = imp.defaultSampleSettings;
                if (s.loadType == type
                    && s.compressionFormat == AudioCompressionFormat.Vorbis
                    && Mathf.Approximately(s.quality, 0.5f)) continue;

                s.loadType = type;
                s.compressionFormat = AudioCompressionFormat.Vorbis;
                s.quality = 0.5f;
                imp.defaultSampleSettings = s;
                imp.SaveAndReimport();
                changed++;
            }
        }
        finally { AssetDatabase.StopAssetEditing(); }

        AssetDatabase.SaveAssets();
        Debug.Log("[Optimize] Audio diubah: " + changed);
    }

    // -------------------------------------------------------------------- URP
    [MenuItem("Tools/Optimize/3. URP (pipeline asset + renderer)")]
    static void Urp()
    {
        // PC: pangkas fitur yang tidak dipakai game ini.
        ApplyToPipeline("Assets/Settings/PC_RPAsset.asset", pc: true);
        // Mobile sudah ramping, cukup HDR + jarak shadow.
        ApplyToPipeline("Assets/Settings/Mobile_RPAsset.asset", pc: false);

        if (DisableSSAO)
        {
            ScriptableRendererData data =
                AssetDatabase.LoadAssetAtPath<ScriptableRendererData>("Assets/Settings/PC_Renderer.asset");
            if (data != null)
            {
                foreach (ScriptableRendererFeature f in data.rendererFeatures)
                {
                    if (f != null && f.GetType().Name == "ScreenSpaceAmbientOcclusion")
                    {
                        f.SetActive(false);
                        EditorUtility.SetDirty(f);
                    }
                }
                EditorUtility.SetDirty(data);
            }
        }

        AssetDatabase.SaveAssets();
        Debug.Log("[Optimize] URP selesai.");
    }

    static void ApplyToPipeline(string path, bool pc)
    {
        Object asset = AssetDatabase.LoadAssetAtPath<Object>(path);
        if (asset == null) { Debug.LogWarning("[Optimize] Tidak ketemu: " + path); return; }

        SerializedObject so = new SerializedObject(asset);
        SetBool(so, "m_SupportsHDR", false);        // post-processing kamera mati, HDR cuma buang bandwidth
        SetFloat(so, "m_ShadowDistance", 25f);      // bar itu ruangan, 50 m kejauhan

        if (pc)
        {
            SetBool(so, "m_RequireOpaqueTexture", false);          // tidak ada shader yang membaca ini
            SetInt(so, "m_ShadowCascadeCount", 2);
            SetInt(so, "m_MainLightShadowmapResolution", 1024);
            SetInt(so, "m_AdditionalLightsShadowmapResolution", 1024);
            SetInt(so, "m_SoftShadowQuality", 2);                  // 1 Low, 2 Medium, 3 High

            // Tiap fitur yang menyala = varian shader dikali ~2. Game ini tidak memakai semuanya
            // (tidak ada terrain, reflection probe, lightmap, LOD group; semua lampu realtime).
            SetBool(so, "m_SupportsLightCookies", false);
            SetBool(so, "m_SupportsLightLayers", false);
            SetBool(so, "m_MixedLightingSupported", false);
            SetBool(so, "m_EnableLODCrossFade", false);
            SetBool(so, "m_ReflectionProbeBlending", false);
            SetBool(so, "m_ReflectionProbeBoxProjection", false);
            SetBool(so, "m_SupportsTerrainHoles", false);
            SetBool(so, "m_SupportDataDrivenLensFlare", false);
            SetBool(so, "m_SupportScreenSpaceLensFlare", false);

            // Soft shadow = varian shader berlipat. Lampu directional game ini redup, bedanya nyaris tak terlihat.
            SetBool(so, "m_SoftShadowsSupported", false);
            // Shadow point/spot light hanya dimatikan di pipeline kalau tidak ada lampu yang dipertahankan.
            if (KeepShadowOn.Length == 0) SetBool(so, "m_AdditionalLightShadowsSupported", false);
        }

        if (!pc)
        {
            // URP ikut menghitung asset Mobile saat build Windows, jadi fitur yang tidak dipakai
            // harus dimatikan di sini juga, kalau tidak jumlah varian shader tetap membengkak.
            SetBool(so, "m_SupportsLightCookies", false);
            SetBool(so, "m_SupportsLightLayers", false);
            SetBool(so, "m_MixedLightingSupported", false);
            SetBool(so, "m_EnableLODCrossFade", false);
            SetBool(so, "m_ReflectionProbeBlending", false);
            SetBool(so, "m_ReflectionProbeBoxProjection", false);
            SetBool(so, "m_SupportsTerrainHoles", false);
            SetBool(so, "m_SupportDataDrivenLensFlare", false);
            SetBool(so, "m_SupportScreenSpaceLensFlare", false);
        }

        so.ApplyModifiedProperties();
        EditorUtility.SetDirty(asset);
    }

    static void SetBool(SerializedObject so, string name, bool v)
    {
        SerializedProperty p = so.FindProperty(name);
        if (p != null) p.boolValue = v; else Debug.LogWarning("[Optimize] Field tidak ada: " + name);
    }

    static void SetInt(SerializedObject so, string name, int v)
    {
        SerializedProperty p = so.FindProperty(name);
        if (p != null) p.intValue = v; else Debug.LogWarning("[Optimize] Field tidak ada: " + name);
    }

    static void SetFloat(SerializedObject so, string name, float v)
    {
        SerializedProperty p = so.FindProperty(name);
        if (p != null) p.floatValue = v; else Debug.LogWarning("[Optimize] Field tidak ada: " + name);
    }

    // ----------------------------------------------------------------- Lights
    [MenuItem("Tools/Optimize/4. Lights (matikan shadow point/spot light)")]
    static void Lights()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        string startScene = EditorSceneManager.GetActiveScene().path;
        int changed = 0;

        // 1) Prefab dulu (Environment punya light sendiri), supaya instance di scene tidak jadi override.
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project/Prefabs" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            int n = FixLights(root.GetComponentsInChildren<Light>(true));
            if (n > 0) PrefabUtility.SaveAsPrefabAsset(root, path);
            PrefabUtility.UnloadPrefabContents(root);
            changed += n;
        }

        // 2) Semua scene yang masuk Build Settings.
        foreach (EditorBuildSettingsScene s in EditorBuildSettings.scenes)
        {
            if (!s.enabled) continue;
            UnityEngine.SceneManagement.Scene scene = EditorSceneManager.OpenScene(s.path, OpenSceneMode.Single);
            int n = FixLights(Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None));
            if (n > 0) EditorSceneManager.SaveScene(scene);
            changed += n;
        }

        if (!string.IsNullOrEmpty(startScene)) EditorSceneManager.OpenScene(startScene, OpenSceneMode.Single);
        Debug.Log("[Optimize] Light diubah: " + changed);
    }

    static int FixLights(Light[] lights)
    {
        int n = 0;
        foreach (Light l in lights)
        {
            // Directional (matahari/bulan) dibiarkan: cuma 1 shadow map, murah.
            if (l.type != LightType.Point && l.type != LightType.Spot) continue;
            if (l.shadows == LightShadows.None) continue;

            if (System.Array.IndexOf(KeepShadowOn, l.gameObject.name) >= 0)
            {
                // Lampu yang dipertahankan: soft -> hard saja (jauh lebih murah).
                if (l.shadows == LightShadows.Soft) { l.shadows = LightShadows.Hard; EditorUtility.SetDirty(l); n++; }
                continue;
            }

            l.shadows = LightShadows.None;
            EditorUtility.SetDirty(l);
            n++;
        }
        return n;
    }
}
