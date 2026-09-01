using System.Linq;
using System.Reflection;
using NUnit.Framework;
using OneBack.Presentation;

public class MascotDialogueStringsTests
{
    private static readonly string[] ImportedPortraitKeys =
    {
        "Greeting_cat", "Talk1_cat", "Talk2_cat", "Question_cat",
        "Think_cat", "Happy_cat", "Ball_cat", "Sad_cat", "Spell_cat"
    };

    [Test]
    public void EveryLine_UsesAnImportedPortraitKey()
    {
        var lineProperties = typeof(MascotDialogueStrings)
            .GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(p => p.PropertyType == typeof(DialogueLine));

        foreach (var property in lineProperties)
        {
            var line = (DialogueLine)property.GetValue(null);
            Assert.Contains(line.PortraitKey, ImportedPortraitKeys,
                $"{property.Name} references an unimported portrait key '{line.PortraitKey}'.");
        }
    }

    [Test]
    public void EveryLine_HasNonEmptySpeakerAndText()
    {
        var lineProperties = typeof(MascotDialogueStrings)
            .GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(p => p.PropertyType == typeof(DialogueLine));

        foreach (var property in lineProperties)
        {
            var line = (DialogueLine)property.GetValue(null);
            Assert.IsNotEmpty(line.Speaker, $"{property.Name} has an empty Speaker.");
            Assert.IsNotEmpty(line.Text, $"{property.Name} has empty Text.");
        }
    }
}
