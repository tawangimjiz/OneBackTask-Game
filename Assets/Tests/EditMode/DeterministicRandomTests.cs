using System;
using NUnit.Framework;

namespace OneBack.Core.Tests
{
    public class DeterministicRandomTests
    {
        private static int[] Draw(int seed, int count, int exclusiveMax)
        {
            var rng = new DeterministicRandom(seed);
            var result = new int[count];
            for (int i = 0; i < count; i++)
                result[i] = rng.Next(exclusiveMax);
            return result;
        }

        [Test]
        public void SameSeedProducesSameSequence()
        {
            var a = Draw(12345, 200, 22);
            var b = Draw(12345, 200, 22);
            CollectionAssert.AreEqual(a, b);
        }

        [Test]
        public void SignFlippedSeedsProduceDifferentSequences()
        {
            var a = Draw(5, 200, 22);
            var b = Draw(-5, 200, 22);
            CollectionAssert.AreNotEqual(a, b);
        }

        [Test]
        public void ExtremeSeedsDoNotThrow()
        {
            Assert.DoesNotThrow(() => Draw(int.MinValue, 200, 22));
            Assert.DoesNotThrow(() => Draw(int.MaxValue, 200, 22));
        }

        [Test]
        public void NextAlwaysLandsWithinExclusiveMax()
        {
            var rng = new DeterministicRandom(999);
            for (int i = 0; i < 100000; i++)
            {
                int v = rng.Next(22);
                Assert.GreaterOrEqual(v, 0, $"draw {i}");
                Assert.Less(v, 22, $"draw {i}");
            }
        }

        [Test]
        public void NextOfOneAlwaysReturnsZero()
        {
            var rng = new DeterministicRandom(42);
            for (int i = 0; i < 1000; i++)
                Assert.AreEqual(0, rng.Next(1), $"draw {i}");
        }

        [Test]
        public void NextOfZeroThrows()
        {
            var rng = new DeterministicRandom(1);
            Assert.Throws<ArgumentOutOfRangeException>(() => rng.Next(0));
        }

        [Test]
        public void NextOfNegativeThrows()
        {
            var rng = new DeterministicRandom(1);
            Assert.Throws<ArgumentOutOfRangeException>(() => rng.Next(-5));
        }
    }
}
