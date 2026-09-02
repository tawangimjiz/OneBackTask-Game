using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using OneBack.Presentation;
using TMPro;
using UnityEngine;

public class MascotDialogueStringsTests
{
    private static readonly string[] ImportedPortraitKeys =
    {
        "Greeting_cat", "Talk1_cat", "Talk2_cat", "Question_cat",
        "Think_cat", "Happy_cat", "Ball_cat", "Sad_cat", "Spell_cat"
    };

    private static IEnumerable<PropertyInfo> LineProperties() =>
        typeof(MascotDialogueStrings)
            .GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(p => p.PropertyType == typeof(DialogueLine));

    [Test]
    public void EveryLine_UsesAnImportedPortraitKey()
    {
        foreach (var property in LineProperties())
        {
            var line = (DialogueLine)property.GetValue(null);
            Assert.Contains(line.PortraitKey, ImportedPortraitKeys,
                $"{property.Name} references an unimported portrait key '{line.PortraitKey}'.");
        }
    }

    [Test]
    public void EveryLine_HasNonEmptySpeakerAndText()
    {
        foreach (var property in LineProperties())
        {
            var line = (DialogueLine)property.GetValue(null);
            Assert.IsNotEmpty(line.Speaker, $"{property.Name} has an empty Speaker.");
            Assert.IsNotEmpty(line.Text, $"{property.Name} has empty Text.");
        }
    }

    // ------------------------------------------------------------------ Thai copy conformance
    //
    // Mirrors StringsTests' font-coverage and line-width checks on Strings.cs, scoped to
    // MascotDialogueStrings' own label (DialogueBox's BodyText in MainGame.unity), which is a
    // different RectTransform with its own width and font size - reusing Strings' 21.63em budget
    // would either be wrong (too loose, if BodyText were narrower) or just uninformative (too
    // tight, which happens to be the case here, but that was measured, not assumed).

    private static TMP_FontAsset LoadShippedFontAsset()
    {
        var font = Resources.Load<TMP_FontAsset>("Fonts/Sarabun SDF");
        Assert.IsNotNull(font,
            "Resources.Load<TMP_FontAsset>(\"Fonts/Sarabun SDF\") returned null. Without this " +
            "assert every check below would pass vacuously.");
        Assert.IsNotNull(font.characterLookupTable,
            "font asset has no character lookup table; every check below would be meaningless.");
        return font;
    }

    /// <summary>
    /// Every character MascotDialogueStrings can emit must have a glyph in the shipped Sarabun
    /// font asset - see StringsTests.EveryCharacterStringsCanEmitHasAGlyphInTheShippedFontAsset
    /// for why this has to be a machine check rather than a read-through: a missing glyph draws
    /// as TMP's missing-glyph box, and nothing else in this file's assertions would notice.
    /// </summary>
    [Test]
    public void EveryCharacterEmittedHasAGlyphInTheShippedFontAsset()
    {
        var font = LoadShippedFontAsset();
        var failures = new List<string>();

        foreach (var property in LineProperties())
        {
            var line = (DialogueLine)property.GetValue(null);
            foreach (var (label, text) in new[] { ("Speaker", line.Speaker), ("Text", line.Text) })
            {
                if (font.HasCharacters(text, out uint[] missing, false, false)) continue;

                var sb = new StringBuilder();
                for (int i = 0; i < (missing?.Length ?? 0); i++)
                {
                    if (i > 0) sb.Append(", ");
                    sb.Append("U+").Append(missing[i].ToString("X4"));
                }
                failures.Add($"{property.Name}.{label} = \"{text.Replace("\n", "\\n")}\" is " +
                             $"missing {sb}");
            }
        }

        Assert.IsEmpty(failures,
            "the shipped font asset cannot render every character MascotDialogueStrings emits; " +
            "these would draw as missing-glyph boxes for a patient:\n  " +
            string.Join("\n  ", failures));
    }

    /// <summary>
    /// How wide a line of MascotDialogueStrings copy may be, in em, so it does not auto-wrap
    /// mid-word (Thai has no inter-word spaces and TMP ships no Thai segmentation - spec 8.6).
    ///
    /// Derived from DialogueBox's real BodyText RectTransform in MainGame.unity, not copied from
    /// Strings.cs: BodyText is anchored (0.03, 0.08)-(0.62, 0.82) inside DialogueBox, which is
    /// itself a full-width band of the canvas (TrialScreen -> DialogueBox both stretch 0..1 on
    /// X), so BodyText's width is 0.59 of the canvas width. At fontSize 26 and the same
    /// narrowest-device canvas width Strings.cs's budget uses (1095 units, 16:10 landscape):
    ///
    ///     BodyText width = 0.59 * 1095 = 646.05 units
    ///     budget          = 646.05 / 26 = 24.8480... em
    ///
    /// Truncated to 24.84 to stay on the conservative side of the float division, the same way
    /// Strings.cs's 21.63 is a truncation rather than a round-up.
    /// </summary>
    private const float LabelBudgetEm = 24.84f;

    [Test]
    public void NoLineIsWiderThanDialogueBoxsBodyText()
    {
        var font = LoadShippedFontAsset();
        var failures = new List<string>();

        foreach (var property in LineProperties())
        {
            var line = (DialogueLine)property.GetValue(null);
            foreach (var textLine in line.Text.Split('\n'))
            {
                float em = LineWidthEm(font, textLine);
                if (em <= LabelBudgetEm) continue;

                failures.Add($"{property.Name}: line \"{textLine}\" is {em:0.00} em wide, over " +
                             $"the {LabelBudgetEm:0.00} em budget. Break it with an explicit \\n.");
            }
        }

        Assert.IsEmpty(failures,
            "these lines do not fit DialogueBox's BodyText:\n  " + string.Join("\n  ", failures));
    }

    /// <summary>
    /// No line may combine a tone mark with SARA AM (ำ, U+0E33).
    ///
    /// TMP_TextParsingUtilities.IsBaseGlyph() - Unity's own TextMeshPro source - hardcodes which
    /// Thai characters count as combining marks for its GPOS mark-stacking logic, and excludes
    /// SARA AM from that list; it is treated as an ordinary base letter. A tone mark immediately
    /// before it (the ่ in "คว่ำ") never gets positioned relative to it and renders overlapping.
    /// No font-data fix reaches this - it is baked into TMP's own C# source, not the font asset -
    /// see the comment on MascotDialogueStrings.TutorialFirstCard for the concrete case this
    /// caught. The only fix is a reword; this guards against the sequence coming back silently.
    /// </summary>
    [Test]
    public void NoLineCombinesAToneMarkWithSaraAm()
    {
        char[] toneMarks = { '\u0E48', '\u0E49', '\u0E4A', '\u0E4B' };
        const char saraAm = '\u0E33';
        var failures = new List<string>();

        foreach (var property in LineProperties())
        {
            var line = (DialogueLine)property.GetValue(null);
            for (int i = 0; i < line.Text.Length - 1; i++)
            {
                if (toneMarks.Contains(line.Text[i]) && line.Text[i + 1] == saraAm)
                {
                    failures.Add($"{property.Name}: \"{line.Text.Replace("\n", "\\n")}\" combines " +
                                 "a tone mark with SARA AM (ำ) - TMP renders this overlapping.");
                }
            }
        }

        Assert.IsEmpty(failures, string.Join("\n  ", failures));
    }

    /// <summary>Width of one line in em, summed from the font asset's own advances.</summary>
    private static float LineWidthEm(TMP_FontAsset font, string line)
    {
        float pointSize = font.faceInfo.pointSize;
        Assert.Greater(pointSize, 0f,
            "font asset reports a sampling point size of 0, which would make every width below " +
            "infinite or NaN.");

        float total = 0f;
        foreach (char c in line)
        {
            if (!font.characterLookupTable.TryGetValue(c, out TMP_Character character)) continue;
            if (character.glyph == null) continue;
            total += character.glyph.metrics.horizontalAdvance / pointSize;
        }
        return total;
    }
}
