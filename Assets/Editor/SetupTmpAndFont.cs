using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace OneBack.EditorTools
{
    /// <summary>
    /// Headless equivalents of two TextMeshPro editor windows.
    ///
    /// Task 10 of the implementation plan asks for "Window -> TextMeshPro -> Import TMP Essential
    /// Resources" and "Window -> TextMeshPro -> Font Asset Creator". Neither exists in batch mode,
    /// so both are reproduced here and driven with -executeMethod. Keeping them in the repo means
    /// the font asset is reproducible from source instead of being a hand-made binary blob nobody
    /// can regenerate.
    ///
    /// "Reproducible" needed work to become true, and the earlier claim here that the asset could
    /// be regenerated "byte-for-byte" was simply wrong - a reviewer regenerated it and got a
    /// different file. AssetDatabase.DeleteAsset + CreateAsset preserves the main asset's GUID but
    /// hands the sub-objects brand new local fileIDs:
    ///
    ///     -  m_Material: {fileID: 6495334754619695417}
    ///     +  m_Material: {fileID: 3597176048550789557}
    ///
    /// A TextMeshProUGUI serialises m_sharedMaterial as {fileID: local, guid: asset}, so once
    /// Task 11 wires labels to this font, the next maintainer to re-run the generator for one
    /// extra glyph would dangle every label's material reference. And because the MAIN guid
    /// survives, Resources.Load keeps working and every test stays green - the labels would just
    /// render with the wrong material in a build. See SaveFontAsset for the fix.
    /// </summary>
    public static class SetupTmpAndFont
    {
        // Unity's virtual package path. Stable across package cache hash changes.
        const string EssentialsPackage =
            "Packages/com.unity.ugui/Package Resources/TMP Essential Resources.unitypackage";

        const string SettingsProbe = "Assets/TextMesh Pro/Resources/TMP Settings.asset";
        const string FontsProbe = "Assets/TextMesh Pro/Resources/Fonts & Materials";

        const string SourceFontPath = "Assets/Fonts/Sarabun-Regular.ttf";
        const string FontAssetPath = "Assets/Resources/Fonts/Sarabun SDF.asset";

        // Spec 8.6 / plan Task 10 Step 3: Latin+digits, the complete Thai block, the zero-width
        // space used for manual line breaks, smart quotes and the ellipsis.
        //
        // D7 (MULTIPLICATION SIGN) and 221A (SQUARE ROOT) are appended for spec 8.8: feedback must
        // carry text + icon + colour together, never colour alone. Sarabun's cmap has no U+2713
        // CHECK MARK and no U+2717 BALLOT X at any codepoint, so the plan's original tick/cross
        // would have rendered as a missing-glyph box on every trial - defeating the exact
        // accessibility requirement the icon exists to satisfy. These two are the nearest marks
        // Sarabun actually ships. See Strings.IconFor.
        const string CharacterRanges = "20-7E,E01-E5B,200B,2018-201D,2026,D7,221A";

        const int AtlasPadding = 5;
        const int AtlasWidth = 1024;
        const int AtlasHeight = 1024;

        /// <summary>
        /// Codepoints inside the plan's requested ranges that cannot be baked, verified by running
        /// the generator and reading back the saved character table:
        ///
        ///   U+0E3B..U+0E3E - permanently unassigned holes in the Unicode Thai block. No font
        ///                    has them and no Thai text can contain them.
        ///   U+201B         - SINGLE HIGH-REVERSED-9 QUOTATION MARK. Swept in by the plan's
        ///                    "2018-201D" range; Sarabun simply does not ship the glyph. It is
        ///                    not used by any string in structure.md 8.7.
        ///
        ///   U+200B         - ZERO WIDTH SPACE. It does NOT bake: Sarabun's cmap has no U+200B,
        ///                    so it never reaches the serialized character table. An earlier
        ///                    comment here said "it bakes fine" and left it off this list; the
        ///                    prediction was right for the wrong reason and a maintainer would
        ///                    have trusted it. What actually happens is that TMP SYNTHESIZES it
        ///                    at load, in AddSynthesizedCharactersAndFaceMetrics
        ///                    (Library/PackageCache/com.unity.ugui@67707a67a4ab/Runtime/TMP/
        ///                    TMP_FontAsset.cs:1099), straight into m_CharacterLookupDictionary -
        ///                    and synthesized characters never reach the serialized table (:1154).
        ///                    So it renders correctly at runtime while being permanently absent
        ///                    from the asset, which is exactly the shape of thing this list is
        ///                    for. TryAddCharacters happens not to report it; that is why the
        ///                    abort below reads the character table rather than that out-param.
        ///
        /// Anything missing that is not on this list would render as a blank box for a patient,
        /// so generation aborts instead of saving.
        /// </summary>
        static readonly uint[] ExpectedUnrenderable =
            { 0x0E3B, 0x0E3C, 0x0E3D, 0x0E3E, 0x200B, 0x201B };

        static bool s_Finished;

        // ------------------------------------------------------------------ Step 1

        /// <summary>
        /// Imports TMP Essential Resources. AssetDatabase.ImportPackage is asynchronous, so this
        /// must be run WITHOUT -quit: the process exits from the completion callback instead.
        /// A watchdog exits non-zero if the callback never arrives.
        /// </summary>
        [MenuItem("OneBack/Setup/Import TMP Essential Resources")]
        public static void ImportTmpEssentials()
        {
            if (AlreadyImported())
            {
                Debug.Log("[SetupTmpAndFont] TMP essentials already present. Nothing to do.");
                ExitBatch(0);
                return;
            }

            if (!File.Exists(EssentialsPackage))
            {
                Debug.LogError("[SetupTmpAndFont] Package not found at " + EssentialsPackage);
                ExitBatch(10);
                return;
            }

            AssetDatabase.importPackageCompleted += OnCompleted;
            AssetDatabase.importPackageFailed += OnFailed;
            AssetDatabase.importPackageCancelled += OnCancelled;

            var started = DateTime.UtcNow;
            EditorApplication.update += () =>
            {
                if (s_Finished) return;
                if ((DateTime.UtcNow - started).TotalSeconds < 300) return;
                s_Finished = true;
                Debug.LogError("[SetupTmpAndFont] Timed out after 300s waiting for import.");
                ExitBatch(11);
            };

            Debug.Log("[SetupTmpAndFont] Importing " + EssentialsPackage);
            AssetDatabase.ImportPackage(EssentialsPackage, false);
        }

        static void OnCompleted(string packageName)
        {
            if (s_Finished) return;
            s_Finished = true;
            AssetDatabase.Refresh();
            bool ok = AlreadyImported();
            Debug.Log("[SetupTmpAndFont] importPackageCompleted '" + packageName + "'. Probes present: " + ok);
            ExitBatch(ok ? 0 : 12);
        }

        static void OnFailed(string packageName, string error)
        {
            if (s_Finished) return;
            s_Finished = true;
            Debug.LogError("[SetupTmpAndFont] importPackageFailed '" + packageName + "': " + error);
            ExitBatch(13);
        }

        static void OnCancelled(string packageName)
        {
            if (s_Finished) return;
            s_Finished = true;
            Debug.LogError("[SetupTmpAndFont] importPackageCancelled '" + packageName + "'");
            ExitBatch(14);
        }

        static bool AlreadyImported()
        {
            return File.Exists(SettingsProbe) && Directory.Exists(FontsProbe);
        }

        // ------------------------------------------------------------------ Step 3

        /// <summary>
        /// Headless Font Asset Creator. Bakes every glyph up front and then flips the asset to
        /// AtlasPopulationMode.Static so no glyph is ever rasterised at runtime - see the report
        /// for why that matters to a reaction-time instrument. Safe to run with -quit.
        /// </summary>
        [MenuItem("OneBack/Setup/Generate Sarabun SDF Font Asset")]
        public static void GenerateSarabunFontAsset()
        {
            var font = AssetDatabase.LoadAssetAtPath<Font>(SourceFontPath);
            if (font == null)
            {
                Debug.LogError("[FontGen] Source font not found at " + SourceFontPath);
                ExitBatch(20);
                return;
            }

            uint[] wanted = ParseUnicodeRanges(CharacterRanges);
            Debug.Log("[FontGen] Requested characters: " + wanted.Length);

            TMP_FontAsset best = null;
            int bestPointSize = 0;
            uint[] bestTryAddMissing = null;
            List<uint> bestAbsent = null;

            // The GUI's "Auto Sizing" picks the largest sampling point size whose glyphs still fit
            // one atlas page. TryAddCharacters has no such mode, so search for it: descend until
            // everything fits a SINGLE 1024x1024 page with nothing missing. A second page would
            // need a second material and defeats the one-draw-call assumption in the UI.
            foreach (int pointSize in new[] { 90, 84, 78, 72, 66, 60, 54, 48, 42, 36, 30 })
            {
                var candidate = TMP_FontAsset.CreateFontAsset(
                    font, pointSize, AtlasPadding, GlyphRenderMode.SDFAA,
                    AtlasWidth, AtlasHeight, AtlasPopulationMode.Dynamic,
                    enableMultiAtlasSupport: true);

                if (candidate == null)
                {
                    Debug.LogError("[FontGen] CreateFontAsset returned null at pointSize " + pointSize);
                    continue;
                }

                candidate.name = "Sarabun SDF";
                candidate.TryAddCharacters(wanted, out uint[] tryAddMissing, includeFontFeatures: true);
                int pages = candidate.atlasTextures == null ? 0 : candidate.atlasTextures.Length;
                var tryAddMissingList =
                    tryAddMissing == null ? new List<uint>() : new List<uint>(tryAddMissing);

                // The abort has to be gated on what actually ended up in the asset, not on
                // TryAddCharacters' out-param. The two demonstrably disagree on this font:
                //
                //   tryAddMissing   = [U+0E3B,U+0E3C,U+0E3D,U+0E3E,U+201B]         (5)
                //   absentFromTable = [U+0E3B,U+0E3C,U+0E3D,U+0E3E,U+200B,U+201B]  (6)
                //
                // Today the extra one is U+200B and harmless (TMP synthesizes it - see
                // ExpectedUnrenderable). But the whole point of this guard is "abort rather than
                // ship blank boxes", and a codepoint TMP drops without reporting is precisely the
                // case that used to walk straight past it. absentFromTable was already being
                // computed - after the loop had committed, where it gated nothing.
                var absent = AbsentFromCharacterTable(candidate, wanted);

                var unexpected = new List<uint>();
                foreach (var u in absent)
                    if (Array.IndexOf(ExpectedUnrenderable, u) < 0) unexpected.Add(u);

                Debug.Log($"[FontGen] pointSize={pointSize} pages={pages} " +
                          $"glyphs={candidate.glyphTable.Count} chars={candidate.characterTable.Count} " +
                          $"tryAddMissing={tryAddMissingList.Count} [{FormatCodepoints(tryAddMissingList)}] " +
                          $"absentFromTable={absent.Count} [{FormatCodepoints(absent)}] " +
                          $"unexpected={unexpected.Count} [{FormatCodepoints(unexpected)}]");

                if (pages == 1 && unexpected.Count == 0)
                {
                    best = candidate;
                    bestPointSize = pointSize;
                    bestTryAddMissing = tryAddMissing;
                    bestAbsent = absent;
                    break;
                }

                UnityEngine.Object.DestroyImmediate(candidate);
            }

            if (best == null)
            {
                Debug.LogError("[FontGen] No sampling point size produced a single-page atlas whose " +
                               "only missing characters are the known-unrenderable ones. Aborting " +
                               "rather than shipping a font asset with blank boxes.");
                ExitBatch(21);
                return;
            }

            // ---- report exactly what went in and what did not ----------------------------
            Debug.Log($"[FontGen] RESULT pointSize={bestPointSize} requested={wanted.Length} " +
                      $"added={best.characterTable.Count} " +
                      $"tryAddMissing={(bestTryAddMissing == null ? 0 : bestTryAddMissing.Length)} " +
                      $"absentFromTable={bestAbsent.Count}");
            Debug.Log("[FontGen] MISSING_CODEPOINTS=[" + FormatCodepoints(bestAbsent) + "]");
            if (bestTryAddMissing != null && bestTryAddMissing.Length > 0)
                Debug.Log("[FontGen] TRYADD_OUT_MISSING=[" +
                          FormatCodepoints(new List<uint>(bestTryAddMissing)) + "]");

            // ---- freeze it -----------------------------------------------------------------
            // Static: every glyph is already in the atlas, the TTF is not referenced at runtime
            // and is therefore not shipped in the WebGL build, and no glyph is ever rasterised
            // mid-trial. See the task report.
            best.atlasPopulationMode = AtlasPopulationMode.Static;
            best.isMultiAtlasTexturesEnabled = false;

            // TMP_FontAsset.sourceFontFile has an internal setter, so clear the backing field
            // directly. A static font asset that still references the TTF drags the whole 90 KB
            // font file into the WebGL build for nothing. The editor-only ref and the GUID stay,
            // so the asset can still be regenerated from source.
            var so = new SerializedObject(best);
            var sourceProp = so.FindProperty("m_SourceFontFile");
            if (sourceProp != null)
            {
                sourceProp.objectReferenceValue = null;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            else
            {
                Debug.LogWarning("[FontGen] m_SourceFontFile property not found; the TTF will be " +
                                 "referenced by the font asset and shipped in the build.");
            }

            var atlas = best.atlasTextures[0];
            atlas.name = "Sarabun SDF Atlas";

            // Match the Font Asset Creator: the full Distance Field shader, not the mobile one,
            // so later UI work can use outline/underlay if it needs them.
            var shader = Shader.Find("TextMeshPro/Distance Field");
            if (shader == null)
                Debug.LogWarning("[FontGen] 'TextMeshPro/Distance Field' not found; keeping " +
                                 best.material.shader.name);
            else
                best.material.shader = shader;

            best.material.name = "Sarabun SDF Material";
            best.material.SetTexture(ShaderUtilities.ID_MainTex, atlas);
            best.material.SetFloat(ShaderUtilities.ID_TextureWidth, atlas.width);
            best.material.SetFloat(ShaderUtilities.ID_TextureHeight, atlas.height);
            best.material.SetFloat(ShaderUtilities.ID_GradientScale, AtlasPadding + 1);
            best.material.SetFloat(ShaderUtilities.ID_WeightNormal, best.normalStyle);
            best.material.SetFloat(ShaderUtilities.ID_WeightBold, best.boldStyle);

            // Read anything needed for the report before saving: the in-place path destroys the
            // freshly generated objects once their data has been copied into the shipped ones.
            string shaderName = best.material.shader.name;
            int atlasWidth = atlas.width;
            int atlasHeight = atlas.height;

            var savedAtlas = SaveFontAsset(best, atlas);
            MakeAtlasNonReadable(savedAtlas);

            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(FontAssetPath);
            AssetDatabase.Refresh();

            var info = new FileInfo(Path.Combine(Directory.GetCurrentDirectory(), FontAssetPath));
            Debug.Log($"[FontGen] SAVED {FontAssetPath} shader={shaderName} " +
                      $"atlas={atlasWidth}x{atlasHeight} bytes={(info.Exists ? info.Length : -1)}");
        }

        /// <summary>Codepoints in <paramref name="wanted"/> that did not reach the character table.</summary>
        static List<uint> AbsentFromCharacterTable(TMP_FontAsset asset, uint[] wanted)
        {
            var present = new HashSet<uint>();
            foreach (var c in asset.characterTable) present.Add(c.unicode);

            var absent = new List<uint>();
            foreach (var u in wanted) if (!present.Contains(u)) absent.Add(u);
            return absent;
        }

        /// <summary>
        /// Writes the generated font asset to <see cref="FontAssetPath"/> and returns the atlas
        /// texture that is actually persisted there.
        ///
        /// When an asset is already present this UPDATES IT IN PLACE rather than deleting and
        /// recreating it. That is not tidiness. DeleteAsset + CreateAsset preserves the main asset
        /// GUID but issues brand new local fileIDs to the sub-objects, and a TextMeshProUGUI
        /// serialises m_sharedMaterial as {fileID: local, guid: asset}. Once Task 11 wires labels
        /// to this font, a delete-and-recreate would dangle every label's material reference while
        /// the surviving main GUID keeps Resources.Load - and therefore the whole test suite -
        /// perfectly green. EditorUtility.CopySerialized pours the new data into the objects that
        /// already own those fileIDs, so nothing moves.
        ///
        /// Proof, not assertion: run this twice from a committed state and `git diff` on the
        /// asset is empty.
        /// </summary>
        static Texture2D SaveFontAsset(TMP_FontAsset generated, Texture2D generatedAtlas)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FontAssetPath));

            var existingFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
            Texture2D existingAtlas = null;
            Material existingMaterial = null;

            if (existingFont != null)
            {
                foreach (var sub in AssetDatabase.LoadAllAssetsAtPath(FontAssetPath))
                {
                    if (sub is Texture2D texture) existingAtlas = texture;
                    else if (sub is Material material) existingMaterial = material;
                }
            }

            if (existingFont == null || existingAtlas == null || existingMaterial == null)
            {
                if (existingFont != null)
                    Debug.LogWarning("[FontGen] the asset at " + FontAssetPath + " is missing its " +
                                     "atlas or material sub-object, so it cannot be updated in " +
                                     "place. Recreating it - any existing scene reference to those " +
                                     "sub-objects will need re-wiring by hand.");

                AssetDatabase.DeleteAsset(FontAssetPath);
                AssetDatabase.CreateAsset(generated, FontAssetPath);
                AssetDatabase.AddObjectToAsset(generatedAtlas, generated);
                AssetDatabase.AddObjectToAsset(generated.material, generated);
                EditorUtility.SetDirty(generated);

                Debug.Log("[FontGen] CREATED a new asset file. Sub-object fileIDs are assigned " +
                          "fresh by Unity; every later run updates them in place instead.");
                return generatedAtlas;
            }

            var generatedMaterial = generated.material;

            EditorUtility.CopySerialized(generatedAtlas, existingAtlas);
            EditorUtility.CopySerialized(generatedMaterial, existingMaterial);
            EditorUtility.CopySerialized(generated, existingFont);

            // CopySerialized copied the object references too, and they point at the throwaway
            // in-memory objects destroyed a few lines below. Re-point them at the sub-assets that
            // own the fileIDs this whole function exists to preserve.
            var so = new SerializedObject(existingFont);

            var textures = so.FindProperty("m_AtlasTextures");
            if (textures == null)
            {
                Debug.LogError("[FontGen] m_AtlasTextures not found on the font asset; the shipped " +
                               "asset would point at a texture that does not exist. Aborting.");
                ExitBatch(22);
                return existingAtlas;
            }
            textures.arraySize = 1;
            textures.GetArrayElementAtIndex(0).objectReferenceValue = existingAtlas;

            var materialProp = so.FindProperty("m_Material");
            if (materialProp == null)
            {
                Debug.LogError("[FontGen] m_Material not found on the font asset. Aborting.");
                ExitBatch(23);
                return existingAtlas;
            }
            materialProp.objectReferenceValue = existingMaterial;
            so.ApplyModifiedPropertiesWithoutUndo();

            existingMaterial.SetTexture(ShaderUtilities.ID_MainTex, existingAtlas);

            EditorUtility.SetDirty(existingFont);
            EditorUtility.SetDirty(existingAtlas);
            EditorUtility.SetDirty(existingMaterial);

            UnityEngine.Object.DestroyImmediate(generatedAtlas);
            UnityEngine.Object.DestroyImmediate(generatedMaterial);
            UnityEngine.Object.DestroyImmediate(generated);

            Debug.Log("[FontGen] UPDATED the existing asset in place. Sub-object fileIDs preserved.");
            return existingAtlas;
        }

        /// <summary>
        /// Clears the atlas texture's CPU-readable flag.
        ///
        /// The atlas has to be created Dynamic so TryAddCharacters can rasterise into it, and the
        /// asset is frozen to AtlasPopulationMode.Static above - Static never writes to the atlas
        /// again. But m_IsReadable stayed 1, which on a 1024x1024 Alpha8 page means ~1 MB of WebGL
        /// heap is held for the entire session to keep a copy nothing will ever read.
        ///
        /// Texture2D.isReadable has no setter, so this goes through the serialized field. It is
        /// done last, after SaveFontAsset: CopySerialized would otherwise overwrite it with the
        /// freshly generated atlas's value.
        /// </summary>
        static void MakeAtlasNonReadable(Texture2D atlas)
        {
            var so = new SerializedObject(atlas);
            var readable = so.FindProperty("m_IsReadable");
            if (readable == null)
            {
                Debug.LogWarning("[FontGen] m_IsReadable not found on the atlas texture; it will " +
                                 "ship CPU-readable and hold ~1 MB of WebGL heap for nothing.");
                return;
            }

            readable.boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(atlas);
        }

        /// <summary>
        /// EditorApplication.Exit kills the process immediately: no save prompt, no chance to keep
        /// unsaved scene work. That is exactly right under -executeMethod and exactly wrong for a
        /// maintainer who clicked one of the [MenuItem] entries above, so it only ever fires in
        /// batch mode. Interactively the outcome is logged and the Editor is left alone.
        /// </summary>
        static void ExitBatch(int code)
        {
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(code);
                return;
            }

            if (code == 0)
                Debug.Log("[SetupTmpAndFont] Finished (exit code 0). Not in batch mode, so the " +
                          "Editor is left running.");
            else
                Debug.LogError($"[SetupTmpAndFont] Failed with exit code {code}. Not in batch " +
                               "mode, so the Editor is left running.");
        }

        static string FormatCodepoints(List<uint> codepoints)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < codepoints.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append("U+").Append(codepoints[i].ToString("X4"));
            }
            return sb.ToString();
        }

        /// <summary>Parses the Font Asset Creator's "Unicode Range (Hex)" syntax.</summary>
        static uint[] ParseUnicodeRanges(string ranges)
        {
            var set = new List<uint>();
            var seen = new HashSet<uint>();

            foreach (var chunk in ranges.Split(','))
            {
                var part = chunk.Trim();
                if (part.Length == 0) continue;

                int dash = part.IndexOf('-');
                uint from, to;
                if (dash > 0)
                {
                    from = Convert.ToUInt32(part.Substring(0, dash), 16);
                    to = Convert.ToUInt32(part.Substring(dash + 1), 16);
                }
                else
                {
                    from = to = Convert.ToUInt32(part, 16);
                }

                for (uint u = from; u <= to; u++)
                    if (seen.Add(u)) set.Add(u);
            }

            return set.ToArray();
        }
    }
}
