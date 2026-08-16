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

                    importer.SetPlatformTextureSettings(WebGLSettings());

                    importer.SaveAndReimport();
                    changed++;
                }
            }

            AssetDatabase.Refresh();
            Debug.Log($"[OneBack] Reimported {changed} card textures as sprites.");
        }

        /// <summary>
        /// Explicit WebGL texture override.
        ///
        /// WHY IT IS HERE: without an override, WebGL inherits Unity's default compressed format
        /// (DXT5/BC3). DXT5 needs the WEBGL_compressed_texture_s3tc extension, which many iOS and
        /// Android tablet browsers do not expose. When it is missing, Unity decompresses to
        /// RGBA32 at load - roughly 2.4 MB per card, ~56 MB resident for the whole deck, and all
        /// of it allocated at once because CardCatalog.LoadNow() loads the entire deck in Awake.
        /// On a memory-constrained tablet browser that is an out-of-memory boot failure.
        ///
        /// HONEST UNCERTAINTY ABOUT THE FORMAT: ASTC is well supported on modern iOS (A8 and
        /// newer) and on most current Android tablets, but it is NOT universal, and it has NOT
        /// been verified against this study's actual target devices. Treat it as a considered
        /// default, not a settled decision. It MUST be confirmed on the real target tablets
        /// during Task 16's device checklist. If a device shows black, missing, or garbled cards,
        /// the first fallback to try is TextureImporterFormat.ETC2_RGBA8, which has broader but
        /// lower-quality coverage; RGBA32 (uncompressed) is the last resort and reintroduces the
        /// memory problem described above.
        /// </summary>
        private static TextureImporterPlatformSettings WebGLSettings() =>
            new TextureImporterPlatformSettings
            {
                name = "WebGL",
                overridden = true,
                maxTextureSize = 1024,
                format = TextureImporterFormat.ASTC_6x6,
                compressionQuality = 50,
            };
    }
}
