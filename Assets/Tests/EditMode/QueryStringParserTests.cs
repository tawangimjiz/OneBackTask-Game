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

        // Percent-encoded UTF-8 is multi-byte. Decoding byte-by-byte into chars produced
        // mojibake for every non-ASCII name, which would reach the patient record silently.
        // The length assertions are deliberate: a mojibake regression inflates the character
        // count (5 Thai characters became 15), so length alone catches it unmistakably.

        [Test]
        public void DecodesMultiByteUtf8IntoTheCorrectCharacters()
        {
            var q = QueryStringParser.Parse(
                "?patient_id=%E0%B8%AA%E0%B8%A1%E0%B8%8A%E0%B8%B2%E0%B8%A2");

            Assert.AreEqual("สมชาย", q["patient_id"]);
            Assert.AreEqual(5, q["patient_id"].Length,
                "5 Thai characters, not 15 mojibake bytes-as-chars");
        }

        [Test]
        public void DecodesMixedThaiAndAsciiValues()
        {
            // "สมชาย-01" : Thai name, hyphen, digits.
            var q = QueryStringParser.Parse(
                "?patient_id=%E0%B8%AA%E0%B8%A1%E0%B8%8A%E0%B8%B2%E0%B8%A2-01");

            Assert.AreEqual("สมชาย-01", q["patient_id"]);
            Assert.AreEqual(8, q["patient_id"].Length);
        }

        [Test]
        public void DecodesMultiByteUtf8InKeysToo()
        {
            var q = QueryStringParser.Parse("?%E0%B8%8A%E0%B8%B7%E0%B9%88%E0%B8%AD=x");

            Assert.IsTrue(q.ContainsKey("ชื่อ"));
            Assert.AreEqual("x", q["ชื่อ"]);
        }

        [Test]
        public void UnencodedNonAsciiSurvivesDecodingUntouched()
        {
            var q = QueryStringParser.Parse("?patient_id=สมชาย");

            Assert.AreEqual("สมชาย", q["patient_id"]);
            Assert.AreEqual(5, q["patient_id"].Length);
        }

        [Test]
        public void MalformedEscapesAreEmittedLiterallyAndNeverThrow()
        {
            // A mangled URL must never stop a patient from reaching the game, so an
            // unfinished or non-hex escape is passed through as written.
            Assert.AreEqual("%", QueryStringParser.Parse("?v=%")["v"]);
            Assert.AreEqual("ab%", QueryStringParser.Parse("?v=ab%")["v"]);
            Assert.AreEqual("ab%4", QueryStringParser.Parse("?v=ab%4")["v"]);
            Assert.AreEqual("x%zz", QueryStringParser.Parse("?v=x%zz")["v"]);
            Assert.AreEqual("A", QueryStringParser.Parse("?v=%41")["v"]);
        }
    }
}
