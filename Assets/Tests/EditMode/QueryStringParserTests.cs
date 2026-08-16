using NUnit.Framework;

namespace OneBack.Core.Tests
{
    public class QueryStringParserTests
    {
        [Test]
        public void ParsesASimpleQuery()
        {
            var q = QueryStringParser.Parse("?patient_id=abc123&tier=2");
            Assert.AreEqual("abc123", q["patient_id"]);
            Assert.AreEqual("2", q["tier"]);
        }

        [Test]
        public void LeadingQuestionMarkIsOptional()
        {
            var q = QueryStringParser.Parse("patient_id=abc123");
            Assert.AreEqual("abc123", q["patient_id"]);
        }

        [Test]
        public void DecodesPercentEncodingAndPlusSigns()
        {
            var q = QueryStringParser.Parse("?name=John%20Doe&other=a+b");
            Assert.AreEqual("John Doe", q["name"]);
            Assert.AreEqual("a b", q["other"]);
        }

        [Test]
        public void KeysAreCaseInsensitive()
        {
            var q = QueryStringParser.Parse("?Patient_ID=abc");
            Assert.AreEqual("abc", q["patient_id"]);
        }

        [Test]
        public void HandlesEmptyAndNullInput()
        {
            Assert.AreEqual(0, QueryStringParser.Parse(null).Count);
            Assert.AreEqual(0, QueryStringParser.Parse("").Count);
            Assert.AreEqual(0, QueryStringParser.Parse("?").Count);
        }

        [Test]
        public void IgnoresMalformedFragmentsWithoutThrowing()
        {
            var q = QueryStringParser.Parse("?good=1&&=2&novalue&=&also=3");
            Assert.AreEqual("1", q["good"]);
            Assert.AreEqual("3", q["also"]);
            Assert.IsFalse(q.ContainsKey(""));
        }

        [Test]
        public void ValueContainingAnEqualsSignIsPreserved()
        {
            var q = QueryStringParser.Parse("?token=abc=def=ghi");
            Assert.AreEqual("abc=def=ghi", q["token"]);
        }

        [Test]
        public void GetOrNullReturnsNullForMissingOrBlankValues()
        {
            var q = QueryStringParser.Parse("?a=1&b=");
            Assert.AreEqual("1", QueryStringParser.GetOrNull(q, "a"));
            Assert.IsNull(QueryStringParser.GetOrNull(q, "b"));
            Assert.IsNull(QueryStringParser.GetOrNull(q, "missing"));
        }
    }
}
