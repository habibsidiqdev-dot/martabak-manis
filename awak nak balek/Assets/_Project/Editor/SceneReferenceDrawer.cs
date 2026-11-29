using UnityEditor;
using UnityEngine;

/// <summary>Tampilan SceneReference di Inspector: satu kotak untuk menyeret file scene.</summary>
[CustomPropertyDrawer(typeof(SceneReference))]
public class SceneReferenceDrawer : PropertyDrawer
{
    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        SerializedProperty asset = property.FindPropertyRelative("sceneAsset");
        SerializedProperty path = property.FindPropertyRelative("scenePath");

        EditorGUI.BeginProperty(position, label, property);

        EditorGUI.BeginChangeCheck();
        Object picked = EditorGUI.ObjectField(position, label, asset.objectReferenceValue, typeof(SceneAsset), false);
        if (EditorGUI.EndChangeCheck())
        {
            asset.objectReferenceValue = picked;
            path.stringValue = picked != null ? AssetDatabase.GetAssetPath(picked) : string.Empty;
        }
        else if (asset.objectReferenceValue != null)
        {
            // Scene dipindah/di-rename: path ikut diperbarui.
            string current = AssetDatabase.GetAssetPath(asset.objectReferenceValue);
            if (path.stringValue != current) path.stringValue = current;
        }

        EditorGUI.EndProperty();
    }
}
