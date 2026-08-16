using UnityEditor;
using UnityEngine;

namespace OneBack.EditorTools
{
    /// <summary>
    /// Forces every card texture to import as a UI sprite. Run once after copying the art,
    /// and again if the source files are ever replaced.
    /// </summary>
    public static class ImportCardSprites
    {
        [MenuItem("OneBack/Reimport Card Sprites")]
        public static void Reimport()
        {
            int changed = 0;
            foreach (var folder in new[] { "Assets/Resources/Cards", "Assets/Resources/UI" })
            {
                foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
                {
                    var path = AssetDatabase.GUIDToAssetPath(guid);
                    var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                    if (importer == null) continue;

                    importer.textureType = TextureImporterType.Sprite;
                    importer.spriteImportMode = SpriteImportMode.Single;
                    importer.alphaIsTransparency = true;
                    importer.mipmapEnabled = false;
                    importer.filterMode = FilterMode.Bilinear;
                    importer.maxTextureSize = 1024;
                    importer.textureCompression = TextureImporterCompression.Compressed;

                    importer.SaveAndReimport();
                    changed++;
                }
            }

            AssetDatabase.Refresh();
            Debug.Log($"[OneBack] Reimported {changed} card textures as sprites.");
        }
    }
}
