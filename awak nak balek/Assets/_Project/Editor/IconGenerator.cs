using UnityEngine;
using UnityEditor;
using System.IO;
using System.Collections.Generic;
using UnityEngine.Rendering;

public class IconGenerator : EditorWindow
{
    // ─── Camera & Output ─────────────────────────────────────────────────────
    [SerializeField] private GameObject targetPrefab;
    [SerializeField] private Vector2Int resolution      = new Vector2Int(512, 512);
    [SerializeField] private Vector3    cameraRotation  = new Vector3(30f, 45f, 0f);
    [SerializeField] private float      padding         = 1.2f;
    [SerializeField] private bool       useOrthographic = true;
    [SerializeField] private string     savePath        = "Assets/Icons";

    // ─── Lighting ────────────────────────────────────────────────────────────
    // Rotasi lampu TIDAK disimpan di sini — dihitung otomatis dari
    // cameraRotation saat render, biar sisi yang kelihatan selalu kesinari.
    [SerializeField] private Color ambientColor      = new Color(0.15f, 0.15f, 0.15f, 1f);

    [SerializeField] private bool  mainLightEnabled   = true;
    [SerializeField] private Color mainLightColor     = Color.white;
    [SerializeField] private float mainLightIntensity = 1.2f;

    [SerializeField] private bool  fillLightEnabled   = true;
    [SerializeField] private Color fillLightColor     = new Color(0.5f, 0.6f, 1f, 1f);
    [SerializeField] private float fillLightIntensity = 0.4f;

    [SerializeField] private bool  rimLightEnabled   = false;
    [SerializeField] private Color rimLightColor     = new Color(1f, 0.95f, 0.8f, 1f);
    [SerializeField] private float rimLightIntensity = 0.5f;

    // ─── Preview & Debounce ──────────────────────────────────────────────────
    private Texture2D previewTexture;
    private double    lastChangeTime;
    private bool      needsUpdate;
    private const double UPDATE_DELAY = 0.2;
    private Vector2   scrollPos;

    // ══════════════════════════════════════════════════════════════════════════
    //  LIFECYCLE
    // ══════════════════════════════════════════════════════════════════════════

    [MenuItem("Tools/Icon Generator")]
    public static void ShowWindow() => GetWindow<IconGenerator>("Icon Generator");

    private void OnEnable()
    {
        EditorApplication.update += OnEditorUpdate;
        Undo.undoRedoPerformed   += OnUndoRedoPerformed;
    }

    private void OnDisable()
    {
        EditorApplication.update -= OnEditorUpdate;
        Undo.undoRedoPerformed   -= OnUndoRedoPerformed;
        if (previewTexture != null) DestroyImmediate(previewTexture);
    }

    private void OnUndoRedoPerformed() { TriggerUpdate(); Repaint(); }

    private void OnEditorUpdate()
    {
        if (needsUpdate && EditorApplication.timeSinceStartup - lastChangeTime > UPDATE_DELAY)
        {
            needsUpdate = false;
            UpdatePreview();
            Repaint();
        }
    }

    private void TriggerUpdate()
    {
        lastChangeTime = EditorApplication.timeSinceStartup;
        needsUpdate    = true;
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  GUI
    // ══════════════════════════════════════════════════════════════════════════

    private void OnGUI()
    {
        scrollPos = EditorGUILayout.BeginScrollView(scrollPos);
        GUILayout.Label("Prefab to Icon Generator", EditorStyles.boldLabel);
        GUILayout.Space(8);

        // ── Target Prefab ────────────────────────────────────────────────────
        EditorGUI.BeginChangeCheck();
        var newPrefab = (GameObject)EditorGUILayout.ObjectField("Target Prefab", targetPrefab, typeof(GameObject), false);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(this, "Change Target Prefab");
            targetPrefab = newPrefab;
            TriggerUpdate();
        }

        // ── Camera ───────────────────────────────────────────────────────────
        GUILayout.Space(8); UtilDrawLine(); GUILayout.Space(4);
        GUILayout.Label("Camera", EditorStyles.boldLabel);

        EditorGUI.BeginChangeCheck();
        var newRes    = EditorGUILayout.Vector2IntField("Resolution", resolution);
        var newCamRot = EditorGUILayout.Vector3Field("Camera Angle (Euler)", cameraRotation);
        var newPad    = EditorGUILayout.Slider("Padding", padding, 1f, 3f);
        var newOrtho  = EditorGUILayout.Toggle("Use Orthographic", useOrthographic);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(this, "Change Camera Settings");
            resolution = newRes; cameraRotation = newCamRot;
            padding = newPad; useOrthographic = newOrtho;
            TriggerUpdate();
        }

        // ── Lighting ─────────────────────────────────────────────────────────
        GUILayout.Space(8); UtilDrawLine(); GUILayout.Space(4);
        GUILayout.Label("Lighting", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Arah cahaya mengikuti sudut kamera secara otomatis — " +
            "sisi yang terlihat di preview dijamin selalu tersinari.",
            MessageType.Info
        );
        GUILayout.Space(4);

        EditorGUI.BeginChangeCheck();
        var newAmbient = EditorGUILayout.ColorField("Ambient", ambientColor);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(this, "Change Ambient");
            ambientColor = newAmbient;
            TriggerUpdate();
        }

        DrawLightSection("Main Light (Key)", ref mainLightEnabled, ref mainLightColor, ref mainLightIntensity);
        DrawLightSection("Fill Light",       ref fillLightEnabled, ref fillLightColor, ref fillLightIntensity);
        DrawLightSection("Rim Light",        ref rimLightEnabled,  ref rimLightColor,  ref rimLightIntensity);

        // ── Save Path ────────────────────────────────────────────────────────
        GUILayout.Space(8); UtilDrawLine(); GUILayout.Space(4);
        GUILayout.Label($"Save Path: {savePath}", EditorStyles.helpBox);
        if (GUILayout.Button("Select Save Folder"))
        {
            string path = EditorUtility.OpenFolderPanel("Select Icon Folder", "Assets", "");
            if (!string.IsNullOrEmpty(path) && path.StartsWith(Application.dataPath))
            {
                Undo.RecordObject(this, "Change Save Path");
                savePath = "Assets" + path.Substring(Application.dataPath.Length);
            }
        }

        // ── Preview ──────────────────────────────────────────────────────────
        GUILayout.Space(8); UtilDrawLine(); GUILayout.Space(4);
        GUILayout.Label("Preview", EditorStyles.boldLabel);
        if (GUILayout.Button("Force Refresh Preview")) UpdatePreview();

        if (previewTexture != null)
        {
            GUILayout.Space(8);
            Rect r = GUILayoutUtility.GetRect(256, 256);
            r.width = r.height = 256;
            r.x = (position.width - 256) / 2f;
            EditorGUI.DrawRect(r, new Color(0.2f, 0.2f, 0.2f));
            GUI.DrawTexture(r, previewTexture, ScaleMode.ScaleToFit);
            GUILayout.Space(8);
        }
        else
        {
            GUILayout.Label("Belum ada preview. Masukkan prefab.", EditorStyles.centeredGreyMiniLabel);
            GUILayout.Space(8);
        }

        // ── Generate ─────────────────────────────────────────────────────────
        UtilDrawLine(); GUILayout.Space(8);
        GUI.backgroundColor = Color.green;
        if (GUILayout.Button("Generate Icon & Save", GUILayout.Height(40)))
        {
            if (targetPrefab != null) GenerateAndSaveIcon();
            else Debug.LogWarning("Masukkan prefab dulu, bro!");
        }
        GUI.backgroundColor = Color.white;

        EditorGUILayout.EndScrollView();
    }

    private void DrawLightSection(string label, ref bool enabled, ref Color color, ref float intensity)
    {
        GUILayout.Space(5);
        GUILayout.Label(label, EditorStyles.boldLabel);

        EditorGUI.BeginChangeCheck();
        var newEnabled   = EditorGUILayout.Toggle("Enabled", enabled);
        EditorGUI.BeginDisabledGroup(!newEnabled);
        var newColor     = EditorGUILayout.ColorField("Color", color);
        var newIntensity = EditorGUILayout.Slider("Intensity", intensity, 0f, 5f);
        EditorGUI.EndDisabledGroup();

        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(this, $"Change {label}");
            enabled = newEnabled; color = newColor; intensity = newIntensity;
            TriggerUpdate();
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  RENDER
    // ══════════════════════════════════════════════════════════════════════════

    private void UpdatePreview()
    {
        if (targetPrefab == null) return;
        if (previewTexture != null) DestroyImmediate(previewTexture);
        previewTexture = RenderPrefabToTexture(256, 256);
    }

    private void GenerateAndSaveIcon()
    {
        Texture2D tex = RenderPrefabToTexture(resolution.x, resolution.y);
        if (tex == null) return;

        if (!AssetDatabase.IsValidFolder(savePath)) Directory.CreateDirectory(savePath);
        string fullPath = Path.Combine(savePath, $"{targetPrefab.name}_Icon.png");
        File.WriteAllBytes(fullPath, tex.EncodeToPNG());
        DestroyImmediate(tex);
        AssetDatabase.Refresh();

        TextureImporter imp = AssetImporter.GetAtPath(fullPath) as TextureImporter;
        if (imp != null)
        {
            imp.textureType          = TextureImporterType.Sprite;
            imp.alphaIsTransparency  = true;
            imp.SaveAndReimport();
        }
        Debug.Log($"Icon sukses di-generate di: {fullPath}");
    }

    private Texture2D RenderPrefabToTexture(int width, int height)
    {
        GameObject instance = null, camObj = null;
        RenderTexture rt = null;
        Texture2D tex    = null;

        Light[]          sceneLights      = FindObjectsOfType<Light>();
        bool[]           sceneLightStates = new bool[sceneLights.Length];
        List<GameObject> tempLights       = new List<GameObject>();
        AmbientMode      origAmbientMode  = RenderSettings.ambientMode;
        Color            origAmbientColor = RenderSettings.ambientLight;

        try
        {
            // ── Instantiate prefab ────────────────────────────────────────────
            instance = Instantiate(targetPrefab, new Vector3(0, -10000, 0), Quaternion.identity);
            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) { Debug.LogError("Prefab tidak punya Renderer!"); return null; }

            Bounds bounds = renderers[0].bounds;
            foreach (Renderer r in renderers) bounds.Encapsulate(r.bounds);

            // ── Camera ────────────────────────────────────────────────────────
            camObj = new GameObject("_RenderCamera");
            Camera cam          = camObj.AddComponent<Camera>();
            cam.clearFlags      = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0, 0, 0, 0);
            cam.orthographic    = useOrthographic;
            camObj.transform.rotation = Quaternion.Euler(cameraRotation);
            float ext = bounds.extents.magnitude;
            if (useOrthographic)
            {
                cam.orthographicSize      = ext * padding;
                camObj.transform.position = bounds.center - camObj.transform.forward * ext * 2f;
            }
            else
            {
                float dist = (ext * padding) / Mathf.Sin(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
                camObj.transform.position = bounds.center - camObj.transform.forward * dist;
            }

            // ── Auto-derive rotasi lampu dari sudut kamera ────────────────────
            //
            //  camFwd = arah dari kamera menuju objek.
            //  Semua lampu di-offset dari arah ini agar sisi yang
            //  menghadap kamera (= terlihat di preview) selalu tersinari.
            //
            //  Main  → kanan-atas kamera  (highlight utama / key)
            //  Fill  → kiri kamera        (isi bayangan, lebih lembut)
            //  Rim   → dari belakang      (silhouette / separation)

            Quaternion camRot   = Quaternion.Euler(cameraRotation);
            Vector3    camFwd   = camRot * Vector3.forward;
            Vector3    camRight = camRot * Vector3.right;
            Vector3    camUp    = camRot * Vector3.up;

            Quaternion mainRot = Quaternion.LookRotation((camFwd + camRight * 0.5f + camUp * 0.3f).normalized);
            Quaternion fillRot = Quaternion.LookRotation((camFwd - camRight * 0.6f - camUp * 0.1f).normalized);
            Quaternion rimRot  = Quaternion.LookRotation((-camFwd + camUp * 0.5f).normalized);

            // ── Isolasi lighting ──────────────────────────────────────────────
            // Matiin semua lampu scene biar nggak ngacauin hasil render
            for (int i = 0; i < sceneLights.Length; i++)
            {
                sceneLightStates[i]    = sceneLights[i].enabled;
                sceneLights[i].enabled = false;
            }
            RenderSettings.ambientMode  = AmbientMode.Flat;
            RenderSettings.ambientLight = ambientColor;

            if (mainLightEnabled) tempLights.Add(CreateDirLight("Main", mainLightColor, mainLightIntensity, mainRot));
            if (fillLightEnabled) tempLights.Add(CreateDirLight("Fill", fillLightColor, fillLightIntensity, fillRot));
            if (rimLightEnabled)  tempLights.Add(CreateDirLight("Rim",  rimLightColor,  rimLightIntensity,  rimRot));

            // ── Render ────────────────────────────────────────────────────────
            rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.Render();

            RenderTexture.active = rt;
            tex = new Texture2D(width, height, TextureFormat.ARGB32, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
        }
        finally
        {
            // Cleanup & restore — selalu jalan walau ada exception
            if (instance != null) DestroyImmediate(instance);
            if (camObj   != null) DestroyImmediate(camObj);
            if (rt       != null) RenderTexture.ReleaseTemporary(rt);
            foreach (var l in tempLights) if (l != null) DestroyImmediate(l);
            for (int i = 0; i < sceneLights.Length; i++)
                if (sceneLights[i] != null) sceneLights[i].enabled = sceneLightStates[i];
            RenderSettings.ambientMode  = origAmbientMode;
            RenderSettings.ambientLight = origAmbientColor;
        }

        return tex;
    }

    private GameObject CreateDirLight(string id, Color color, float intensity, Quaternion rotation)
    {
        var go = new GameObject($"_RenderLight_{id}");
        var l  = go.AddComponent<Light>();
        l.type      = LightType.Directional;
        l.color     = color;
        l.intensity = intensity;
        l.shadows   = LightShadows.None;
        go.transform.rotation = rotation;
        return go;
    }

    private void UtilDrawLine()
    {
        Rect rect = EditorGUILayout.GetControlRect(false, 1);
        EditorGUI.DrawRect(rect, new Color(0.5f, 0.5f, 0.5f, 1));
    }
}