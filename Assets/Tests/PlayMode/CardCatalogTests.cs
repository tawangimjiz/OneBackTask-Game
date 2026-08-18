using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using OneBack.Presentation;

namespace OneBack.Tests
{
    public class CardCatalogTests
    {
        private GameObject _go;
        private CardCatalog _catalog;
        private readonly List<Object> _synthetic = new List<Object>();

        [SetUp]
        public void SetUp()
        {
            _go = new GameObject("CardCatalog");
            _catalog = _go.AddComponent<CardCatalog>();
            _catalog.LoadNow();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_go);
            foreach (var o in _synthetic)
                if (o != null) Object.DestroyImmediate(o);
            _synthetic.Clear();
        }

        // ---- synthetic deck helpers -------------------------------------------------
        // Sprites are built in memory so no broken asset ever enters the repo. The catalogue
        // only ever reads Sprite.name, so a 1x1 white sprite is a faithful stand-in.

        private Sprite MakeSprite(string name)
        {
            var sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), Vector2.zero);
            sprite.name = name;
            _synthetic.Add(sprite);
            return sprite;
        }

        /// <summary>A well-formed deck: numbers 0..count-1, in order, no gaps.</summary>
        private Sprite[] MakeDeck(int count)
        {
            var deck = new Sprite[count];
            for (int i = 0; i < count; i++)
                deck[i] = MakeSprite($"{i}. Card {i}");
            return deck;
        }

        private Sprite MakeCardBack() => MakeSprite("card_back");

        // ---- the real assets --------------------------------------------------------

        [Test]
        public void LoadsTwentyTwoCards()
        {
            Assert.AreEqual(22, _catalog.Count);
        }

        [Test]
        public void LoadsTheCardBack()
        {
            Assert.IsNotNull(_catalog.CardBack);
        }

        [Test]
        public void ValidationPassesWithTheRealAssets()
        {
            Assert.IsTrue(_catalog.TryValidate(out var error), error);
        }

        [Test]
        public void CardsAreOrderedByTheirNumericPrefix()
        {
            // The catalogue refuses to hand out card identities until spec 9.3's boot gate has
            // passed. SessionController runs it at boot; a test that reads cards has to run it too.
            Assert.IsTrue(_catalog.TryValidate(out var error), error);

            Assert.AreEqual("0. The Fool", _catalog.GetName(0));
            Assert.AreEqual("1. The Magician", _catalog.GetName(1));
            Assert.AreEqual("9. The Hermit", _catalog.GetName(9));
            Assert.AreEqual("10. Wheel of Fortune", _catalog.GetName(10));
            Assert.AreEqual("21. The World", _catalog.GetName(21));
        }

        [Test]
        public void EveryIndexReturnsANonNullSprite()
        {
            // Guard the loop bound first. With an empty deck - exactly what happens when the
            // Resources folder is missing from the build - a bare for-loop would run zero times
            // and report a pass, which is the one case this test exists to catch.
            Assert.AreEqual(CardCatalog.ExpectedDeckSize, _catalog.Count,
                "deck did not load; the loop below would be vacuous");

            Assert.IsTrue(_catalog.TryValidate(out var gateError), gateError);

            for (int i = 0; i < _catalog.Count; i++)
                Assert.IsNotNull(_catalog.GetCard(i), $"index {i}");
        }

        [Test]
        public void OutOfRangeIndexThrows()
        {
            // Through the boot gate first: otherwise the latch's InvalidOperationException fires
            // before the range check and this test would pass for the wrong reason.
            Assert.IsTrue(_catalog.TryValidate(out var gateError), gateError);

            Assert.Throws<System.ArgumentOutOfRangeException>(() => _catalog.GetCard(-1));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => _catalog.GetCard(22));
        }

        // ---- boot-gate failure branches ---------------------------------------------
        // Each of these drives TryValidate with a synthetic deck that breaks exactly one rule.
        // Without them, deleting any single check in TryValidate leaves the suite green.

        [Test]
        public void ValidationPassesWithASyntheticButValidDeck()
        {
            // Positive control. A TryValidate that simply always returned false would satisfy
            // every negative test below; this is what stops that.
            _catalog.LoadFrom(MakeDeck(CardCatalog.ExpectedDeckSize), MakeCardBack());

            Assert.IsTrue(_catalog.TryValidate(out var error), error);
            Assert.IsNull(error);
        }

        [Test]
        public void ValidationFailsWhenTheDeckCountIsWrong()
        {
            _catalog.LoadFrom(MakeDeck(21), MakeCardBack());

            Assert.IsFalse(_catalog.TryValidate(out var error));
            // No single card is at fault here, so the message must name the counts instead.
            StringAssert.Contains("expected 22 cards", error);
            StringAssert.Contains("found 21", error);
        }

        [Test]
        public void ValidationFailsOnANullSpriteEntry()
        {
            var deck = MakeDeck(CardCatalog.ExpectedDeckSize);
            deck[7] = null;
            _catalog.LoadFrom(deck, MakeCardBack());

            Assert.IsFalse(_catalog.TryValidate(out var error));
            // A null has no name, so the index is the only identifying detail available.
            StringAssert.Contains("null sprite at index 7", error);
        }

        [Test]
        public void ValidationFailsOnAnUnparseableName()
        {
            var deck = MakeDeck(CardCatalog.ExpectedDeckSize);
            deck[13] = MakeSprite("The Fool");   // no numeric prefix
            _catalog.LoadFrom(deck, MakeCardBack());

            Assert.IsFalse(_catalog.TryValidate(out var error));
            StringAssert.Contains("'The Fool'", error);
            StringAssert.Contains("no numeric prefix", error);
        }

        [Test]
        public void ValidationFailsOnADuplicateCardNumber()
        {
            // {0..20, 20}: right count, every prefix parses, but two cards claim number 20.
            var deck = MakeDeck(CardCatalog.ExpectedDeckSize);
            deck[21] = MakeSprite("20. Duplicate Twenty");
            _catalog.LoadFrom(deck, MakeCardBack());

            Assert.IsFalse(_catalog.TryValidate(out var error));
            StringAssert.Contains("duplicate card number", error);
            StringAssert.Contains("20. Duplicate Twenty", error);
            StringAssert.Contains("20. Card 20", error);
        }

        [Test]
        public void ValidationFailsOnAGapInTheCardNumbers()
        {
            // The one that matters most. {0..20, 22} has the right count, every prefix parses,
            // and no two prefixes collide - it clears the count, null, prefix and duplicate
            // checks. Only the contiguity check catches it, and without that check GetName(21)
            // would return the wrong card while telemetry recorded it as index 21.
            var deck = MakeDeck(CardCatalog.ExpectedDeckSize);
            deck[21] = MakeSprite("22. Gapped Card");
            _catalog.LoadFrom(deck, MakeCardBack());

            Assert.IsFalse(_catalog.TryValidate(out var error),
                "a gapped deck must not validate: every card from the gap onward is mislabelled");
            StringAssert.Contains("22. Gapped Card", error);
            StringAssert.Contains("sorts to index 21", error);
        }

        [Test]
        public void ValidationFailsWhenTheCardBackIsMissing()
        {
            _catalog.LoadFrom(MakeDeck(CardCatalog.ExpectedDeckSize), null);

            Assert.IsFalse(_catalog.TryValidate(out var error));
            StringAssert.Contains("card back missing", error);
        }
    }
}
