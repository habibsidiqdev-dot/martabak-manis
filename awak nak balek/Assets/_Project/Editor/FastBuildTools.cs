// Taruh di: Assets/_Project/Editor/FastBuildTools.cs
// Menu: Tools > Fast Build > ...
//
// Isi file ini:
//  1) Shader stripper  -> membuang varian shader yang TIDAK dipakai game ini (inti percepatan build).
//  2) Laporan material -> mencari material mana (terutama dari FBX di folder models) yang bikin varian membengkak.
//
// Aman dibalikin: matikan lewat Tools > Fast Build > Strip Shader Variants (centang hilang), atau hapus file ini.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

public class FastBuildShaderStripper : IPreprocessShaders, IPreprocessBuildWithReport, IPostprocessBuildWithReport
{
    // ===================== Bagian yang boleh kamu ubah =====================
    // Semua ini sudah dicek terhadap project kamu: tidak ada lightmap, tidak ada fog,
    // tidak ada XR/DOTS, SSAO mati, shadow point/spot mati di pipeline asset, soft shadow mati.
    // Kalau suatu hari kamu NYALAKAN lagi fiturnya, ubah flag-nya jadi false.
    const bool StripLightmaps       = true;   // LIGHTMAP_ON, DIRLIGHTMAP_COMBINED, SHADOWMASK, dll
    const bool StripFog             = true;   // FOG_LINEAR / FOG_EXP / FOG_EXP2 (semua scene m_Fog = 0)
    const bool StripSoftShadows     = true;   // _SHADOWS_SOFT*  (m_SoftShadowsSupported = 0)
    const bool StripAddLightShadows = true;   // _ADDITIONAL_LIGHT_SHADOWS (m_AdditionalLightShadowsSupported = 0)
    const bool StripSSAO            = true;   // _SCREEN_SPACE_OCCLUSION (renderer feature SSAO nonaktif)
    const bool StripMisc            = true;   // XR, DOTS, debug display, LOD crossfade, cookies, light layers, decal, GBuffer
    // =======================================================================

    const string PrefKey = "FastBuild.StripShaders";
    public static bool Enabled
    {
        get { return EditorPrefs.GetBool(PrefKey, true); }
        set { EditorPrefs.SetBool(PrefKey, value); }
    }

    static readonly string[] LightmapKeywords =
    {
        "LIGHTMAP_ON", "DIRLIGHTMAP_COMBINED", "DYNAMICLIGHTMAP_ON", "LIGHTMAP_SHADOW_MIXING",
        "SHADOWS_SHADOWMASK", "USE_LEGACY_LIGHTMAPS", "LIGHTMAP_BICUBIC_SAMPLING"
    };
    static readonly string[] FogKeywords = { "FOG_LINEAR", "FOG_EXP", "FOG_EXP2" };
    static readonly string[] SoftShadowKeywords =
        { "_SHADOWS_SOFT", "_SHADOWS_SOFT_LOW", "_SHADOWS_SOFT_MEDIUM", "_SHADOWS_SOFT_HIGH" };
    static readonly string[] AddLightShadowKeywords = { "_ADDITIONAL_LIGHT_SHADOWS" };
    static readonly string[] SsaoKeywords = { "_SCREEN_SPACE_OCCLUSION" };
    static readonly string[] MiscKeywords =
    {
        "STEREO_INSTANCING_ON", "STEREO_MULTIVIEW_ON", "STEREO_CUBEMAP_RENDER_ON", "UNITY_SINGLE_PASS_STEREO",
        "DOTS_INSTANCING_ON", "DEBUG_DISPLAY", "LOD_FADE_CROSSFADE",
        "_LIGHT_COOKIES", "_LIGHT_LAYERS",
        "_DBUFFER_MRT1", "_DBUFFER_MRT2", "_DBUFFER_MRT3",
        "_GBUFFER_NORMALS_OCT", "_MAIN_LIGHT_SHADOWS_SCREEN",
        "_ADDITIONAL_LIGHTS_VERTEX"   // game ini pakai Forward+ per-pixel, bukan vertex lighting
    };

    // Catatan: _FORWARD_PLUS / _CLUSTER_LIGHT_LOOP / _ADDITIONAL_LIGHTS / _MAIN_LIGHT_SHADOWS* SENGAJA tidak dibuang.

    static readonly string[] StripNames = BuildStripNames();

    // URP/Lit declares many material-feature keywords as shader_feature_local.
    // Unity 6 is retaining combinations for features no project material uses.
    // Strip those unused features while allowing used features to combine at
    // runtime. Pipeline keywords such as _FORWARD_PLUS and _MAIN_LIGHT_SHADOWS
    // are deliberately excluded from this filter.
    static readonly string[] LitMaterialKeywordNames =
    {
        "_RECEIVE_SHADOWS_OFF", "_PARALLAXMAP", "_NORMALMAP", "_SPECULAR_SETUP",
        "_ENVIRONMENTREFLECTIONS_OFF", "_SPECULARHIGHLIGHTS_OFF", "_OCCLUSIONMAP",
        "_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A", "_METALLICSPECGLOSSMAP", "_EMISSION",
        "_ALPHATEST_ON", "_SURFACE_TYPE_TRANSPARENT", "_DETAIL_MULX2", "_DETAIL_SCALED",
        "_ALPHAPREMULTIPLY_ON", "_ALPHAMODULATE_ON"
    };
    static readonly HashSet<string> UsedLitMaterialKeywords = new HashSet<string>();
    static string[] BuildStripNames()
    {
        var l = new List<string>();
        if (StripLightmaps)       l.AddRange(LightmapKeywords);
        if (StripFog)             l.AddRange(FogKeywords);
        if (StripSoftShadows)     l.AddRange(SoftShadowKeywords);
        if (StripAddLightShadows) l.AddRange(AddLightShadowKeywords);
        if (StripSSAO)            l.AddRange(SsaoKeywords);
        if (StripMisc)            l.AddRange(MiscKeywords);
        return l.ToArray();
    }

    // Cache keyword per shader supaya tidak dibuat ulang untuk tiap varian.
    static readonly Dictionary<Shader, ShaderKeyword[]> Cache = new Dictionary<Shader, ShaderKeyword[]>();

    static ShaderKeyword[] KeywordsFor(Shader shader)
    {
        ShaderKeyword[] result;
        if (Cache.TryGetValue(shader, out result)) return result;

        var list = new List<ShaderKeyword>();
        foreach (string name in StripNames)
        {
            ShaderKeyword k = new ShaderKeyword(shader, name);
            if (!k.IsValid())
            {
#pragma warning disable CS0618
                k = new ShaderKeyword(name);   // keyword global
#pragma warning restore CS0618
            }
            if (k.IsValid()) list.Add(k);
        }
        result = list.ToArray();
        Cache[shader] = result;
        return result;
    }

    // ---- statistik build ----
    static long _before, _after;
    static readonly Dictionary<string, long[]> PerShader = new Dictionary<string, long[]>();

    public int callbackOrder { get { return 0; } }

    public void OnPreprocessBuild(BuildReport report)
    {
        _before = 0; _after = 0; PerShader.Clear(); Cache.Clear(); Dumped.Clear();
        UsedLitMaterialKeywords.Clear();
        if (Enabled)
        {
            string[] guids = AssetDatabase.FindAssets("t:Material", new[] { "Assets" });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    Material material = asset as Material;
                    if (material == null || material.shader == null || material.shader.name != "Universal Render Pipeline/Lit") continue;
                    foreach (string keyword in material.shaderKeywords)
                        if (LitMaterialKeywordNames.Contains(keyword)) UsedLitMaterialKeywords.Add(keyword);
                }
            }
        }
        Debug.Log("[FastBuild] Stripper " + (Enabled ? "AKTIF" : "MATI") + ", keyword yang dibuang: " + StripNames.Length
                  + ", fitur material URP/Lit yang dipakai: " + UsedLitMaterialKeywords.Count);
    }

    // ---- diagnostik: keyword apa saja yang masih mengalikan varian ----
    static readonly HashSet<string> Dumped = new HashSet<string>();

    static void DumpHistogram(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
    {
        string key = shader.name + "|" + snippet.passName + "|" + snippet.shaderType;
        if (!Dumped.Add(key)) return;

        var counts = new Dictionary<string, int>();
        var tiers = new Dictionary<string, int>();
        var sets = new HashSet<string>();

        for (int i = 0; i < data.Count; i++)
        {
            ShaderKeyword[] enabled = data[i].shaderKeywordSet.GetShaderKeywords();
            var names = new List<string>(enabled.Length);
            for (int j = 0; j < enabled.Length; j++)
            {
                string n = enabled[j].name;
                names.Add(n);
                int c; counts.TryGetValue(n, out c); counts[n] = c + 1;
            }
            names.Sort();
            sets.Add(string.Join(" ", names.ToArray()));

            string t = data[i].graphicsTier + " / " + data[i].shaderCompilerPlatform;
            int tc; tiers.TryGetValue(t, out tc); tiers[t] = tc + 1;
        }

        var sb = new StringBuilder();
        sb.AppendLine("[FastBuild][DIAGNOSTIK] " + shader.name + " / " + snippet.passName + " (" + snippet.shaderType + "): "
                      + data.Count + " varian, " + sets.Count + " kombinasi keyword unik");
        sb.AppendLine("  Tier/platform: " + string.Join(", ", tiers.Select(x => x.Key + " x" + x.Value).ToArray()));
        sb.AppendLine("  Keyword aktif (jumlah varian yang memakainya):");
        foreach (var kv in counts.OrderByDescending(x => x.Value).Take(60))
            sb.AppendLine("    " + kv.Key + ": " + kv.Value);
        Debug.Log(sb.ToString());
    }

    public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
    {
        if (!Enabled || data == null || data.Count == 0) return;

        long before = data.Count;
        ShaderKeyword[] kws = KeywordsFor(shader);

        if (kws.Length > 0)
        {
            for (int i = data.Count - 1; i >= 0; i--)
            {
                ShaderKeywordSet set = data[i].shaderKeywordSet;
                for (int j = 0; j < kws.Length; j++)
                {
                    if (set.IsEnabled(kws[j])) { data.RemoveAt(i); break; }
                }
            }
        }

        if (shader.name == "Universal Render Pipeline/Lit" && UsedLitMaterialKeywords.Count > 0)
        {
            for (int i = data.Count - 1; i >= 0; i--)
            {
                ShaderKeyword[] enabled = data[i].shaderKeywordSet.GetShaderKeywords();
                for (int j = 0; j < enabled.Length; j++)
                {
                    string keyword = enabled[j].name;
                    if (LitMaterialKeywordNames.Contains(keyword) && !UsedLitMaterialKeywords.Contains(keyword))
                    {
                        data.RemoveAt(i);
                        break;
                    }
                }
            }
        }

        long after = data.Count;

        if (after >= 5000) DumpHistogram(shader, snippet, data);

        // Dicetak langsung (tidak menunggu build selesai), jadi angkanya tetap muncul walau build kamu Cancel.
        if (before >= 1000)
            Debug.Log("[FastBuild] " + shader.name + " / " + snippet.passName + " (" + snippet.shaderType + "): "
                      + before + " -> " + after);

        _before += before; _after += after;
        long[] s;
        if (!PerShader.TryGetValue(shader.name, out s)) { s = new long[2]; PerShader[shader.name] = s; }
        s[0] += before; s[1] += after;
    }

    public void OnPostprocessBuild(BuildReport report)
    {
        if (!Enabled) return;
        var sb = new StringBuilder();
        sb.AppendLine("[FastBuild] Shader variant: " + _before + " -> " + _after + " (dibuang " + (_before - _after) + ")");
        foreach (var kv in PerShader.OrderByDescending(x => x.Value[0]).Take(10))
            sb.AppendLine("   " + kv.Key + ": " + kv.Value[0] + " -> " + kv.Value[1]);
        Debug.Log(sb.ToString());
    }

    // ---------------------------------------------------------------- Menu
    [MenuItem("Tools/Fast Build/Strip Shader Variants", false, 1)]
    static void Toggle() { Enabled = !Enabled; }

    [MenuItem("Tools/Fast Build/Strip Shader Variants", true)]
    static bool ToggleValidate() { Menu.SetChecked("Tools/Fast Build/Strip Shader Variants", Enabled); return true; }

    // ------------------------------------------------------ Laporan material
    [MenuItem("Tools/Fast Build/Laporan Material (cari biang varian)", false, 20)]
    static void MaterialReport()
    {
        var sb = new StringBuilder();
        var byShader = new Dictionary<string, List<Material>>();
        var pathOf = new Dictionary<Material, string>();

        string[] guids = AssetDatabase.FindAssets("t:Material", new[] { "Assets" });
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            EditorUtility.DisplayProgressBar("Laporan material", path, (float)i / guids.Length);

            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                Material m = o as Material;
                if (m == null || m.shader == null) continue;
                List<Material> list;
                if (!byShader.TryGetValue(m.shader.name, out list)) { list = new List<Material>(); byShader[m.shader.name] = list; }
                list.Add(m);
                pathOf[m] = path;
            }
        }
        EditorUtility.ClearProgressBar();

        sb.AppendLine("LAPORAN MATERIAL  (" + pathOf.Count + " material, " + byShader.Count + " shader)");
        sb.AppendLine("Makin banyak 'kombinasi keyword unik' pada satu shader, makin banyak varian yang harus dikompilasi.");
        sb.AppendLine();

        foreach (var kv in byShader.OrderByDescending(x => x.Value.Count))
        {
            var combos = kv.Value
                .GroupBy(m => string.Join(" ", m.shaderKeywords.OrderBy(k => k).ToArray()))
                .OrderByDescending(g => g.Count()).ToList();

            sb.AppendLine("== " + kv.Key + "  |  material: " + kv.Value.Count + "  |  kombinasi keyword unik: " + combos.Count);
            foreach (var g in combos.Take(8))
                sb.AppendLine("     x" + g.Count() + "  [" + (g.Key.Length == 0 ? "(tanpa keyword)" : g.Key) + "]");
            if (combos.Count > 8) sb.AppendLine("     ... +" + (combos.Count - 8) + " kombinasi lain");
        }

        sb.AppendLine();
        sb.AppendLine("== Material dengan shader BUKAN URP (biasanya pink / bikin kompilasi ekstra) ==");
        foreach (var kv in byShader.Where(x => !x.Key.StartsWith("Universal Render Pipeline")
                                            && !x.Key.StartsWith("Shader Graphs")
                                            && !x.Key.StartsWith("TextMeshPro")
                                            && !x.Key.StartsWith("UI/")
                                            && !x.Key.StartsWith("Hidden/")))
            foreach (Material m in kv.Value.Take(5))
                sb.AppendLine("   " + kv.Key + "  <-  " + pathOf[m]);

        sb.AppendLine();
        sb.AppendLine("== Folder dengan material terbanyak ==");
        foreach (var g in pathOf.Values.GroupBy(p => Path.GetDirectoryName(p).Replace('\\', '/')).OrderByDescending(g => g.Count()).Take(10))
            sb.AppendLine("   " + g.Count() + "  " + g.Key);

        string outPath = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "FastBuild_MaterialReport.txt");
        File.WriteAllText(outPath, sb.ToString());
        Debug.Log("[FastBuild] Laporan disimpan: " + outPath + "\n" + sb);
        EditorUtility.RevealInFinder(outPath);
    }
}
