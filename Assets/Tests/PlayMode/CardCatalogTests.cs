using NUnit.Framework;
using UnityEngine;
using OneBack.Presentation;

namespace OneBack.Tests
{
    public class CardCatalogTests
    {
        private GameObject _go;
        private CardCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _go = new GameObject("CardCatalog");
            _catalog = _go.AddComponent<CardCatalog>();
            _catalog.LoadNow();
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_go);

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
            Assert.AreEqual("0. The Fool", _catalog.GetName(0));
            Assert.AreEqual("1. The Magician", _catalog.GetName(1));
            Assert.AreEqual("9. The Hermit", _catalog.GetName(9));
            Assert.AreEqual("10. Wheel of Fortune", _catalog.GetName(10));
            Assert.AreEqual("21. The World", _catalog.GetName(21));
        }

        [Test]
        public void EveryIndexReturnsANonNullSprite()
        {
            for (int i = 0; i < _catalog.Count; i++)
                Assert.IsNotNull(_catalog.GetCard(i), $"index {i}");
        }

        [Test]
        public void OutOfRangeIndexThrows()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() => _catalog.GetCard(-1));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => _catalog.GetCard(22));
        }
    }
}
