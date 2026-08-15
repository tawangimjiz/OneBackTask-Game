using UnityEditor;
using UnityEngine;

public static class PlaceCircleAtOrigin
{
    private const string CircleSpritePath =
        "Packages/com.unity.2d.sprite/Editor/ObjectMenuCreation/DefaultAssets/Textures/v2/Circle.png";

    [MenuItem("GameObject/Detection/Place Circle At Origin", false, 10)]
    public static void PlaceCircle()
    {
        var go = new GameObject("Circle", typeof(SpriteRenderer));
        go.transform.position = Vector3.zero;

        var sr = go.GetComponent<SpriteRenderer>();
        sr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(CircleSpritePath);

        Undo.RegisterCreatedObjectUndo(go, "Place Circle At Origin");
        Selection.activeGameObject = go;
    }
}
