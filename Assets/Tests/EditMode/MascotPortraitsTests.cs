using NUnit.Framework;
using UnityEngine;
using OneBack.Presentation;

public class MascotPortraitsTests
{
    [Test]
    public void Get_ReturnsSpriteRegisteredUnderKey()
    {
        var sprite = Sprite.Create(new Texture2D(1, 1), new Rect(0, 0, 1, 1), Vector2.zero);
        var portraits = ScriptableObject.CreateInstance<MascotPortraits>();
        portraits.SetEntriesForTests(new[] { new MascotPortraits.Entry { Key = "Happy_cat", Sprite = sprite } });

        Assert.AreSame(sprite, portraits.Get("Happy_cat"));
    }

    [Test]
    public void Get_UnknownKey_Throws()
    {
        var portraits = ScriptableObject.CreateInstance<MascotPortraits>();
        portraits.SetEntriesForTests(System.Array.Empty<MascotPortraits.Entry>());

        Assert.Throws<System.ArgumentOutOfRangeException>(() => portraits.Get("Nope_cat"));
    }
}
