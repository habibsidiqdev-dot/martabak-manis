using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Field "pilih scene" untuk Inspector: seret file scene dari Project window, tidak perlu mengetik nama.
/// Di Inspector tampil sebagai kotak objek Scene. Di build yang dipakai path-nya (string).
///
/// Pakai:  [SerializeField] private SceneReference creditsScene;   ...   creditsScene.Load();
/// Scene harus terdaftar di File > Build Settings untuk build. Di Editor, scene yang belum terdaftar
/// tetap bisa dimuat saat Play Mode (sama seperti Restart di EndingScreen).
/// </summary>
[Serializable]
public class SceneReference
{
#if UNITY_EDITOR
    [SerializeField] private UnityEditor.SceneAsset sceneAsset;
#endif
    [SerializeField] private string scenePath;

    public bool IsAssigned => !string.IsNullOrEmpty(scenePath);
    public string ScenePath => scenePath;
    public string SceneName => IsAssigned ? Path.GetFileNameWithoutExtension(scenePath) : string.Empty;

    public void Load()
    {
        if (!IsAssigned)
        {
            Debug.LogError("SceneReference: scene belum dipilih di Inspector.");
            return;
        }

#if UNITY_EDITOR
        if (SceneUtility.GetBuildIndexByScenePath(scenePath) < 0)
        {
            Debug.LogWarning($"SceneReference: \"{SceneName}\" belum ada di File > Build Settings. " +
                             "Di Editor tetap dimuat, tapi di build akan gagal.");
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(
                scenePath, new LoadSceneParameters(LoadSceneMode.Single));
            return;
        }
#endif
        SceneManager.LoadScene(scenePath);
    }

#if UNITY_EDITOR
    /// <summary>Samakan path dengan asset yang dipilih (mis. setelah scene dipindah/di-rename).</summary>
    public void SyncPath()
    {
        scenePath = sceneAsset != null ? UnityEditor.AssetDatabase.GetAssetPath(sceneAsset) : string.Empty;
    }
#endif
}
