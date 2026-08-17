using System;
using System.Runtime.InteropServices;
using System.Text;
using NUnit.Framework;

namespace OneBack.Core.Tests
{
    /// <summary>
    /// WebBridge.GetQueryString() unmarshals a UTF-8 buffer the .jslib allocated, and that line of
    /// code lives inside #if UNITY_WEBGL - which is never defined in this project, so it is not
    /// compiled and cannot be tested directly. What CAN be tested is the API it depends on, in this
    /// project's own API profile:
    ///
    ///   1. that Marshal.PtrToStringUTF8 exists here at all (it is .NET Standard 2.1 surface, absent
    ///      from .NET Framework 4.8, and this project's profile is a setting somebody could change);
    ///   2. that it really is the one that round-trips Thai, and PtrToStringAuto really is not.
    ///
    /// Item 2 is the whole reason the plan's Marshal.PtrToStringAuto had to change: an ASCII
    /// patient_id survives either call, so the defect would have stayed invisible until the first
    /// percent-decoded Thai value arrived from a real clinic URL.
    /// </summary>
    public class BridgeStringMarshallingTests
    {
        private const string Thai = "สมชาย";

        /// <summary>
        /// Allocates the same shape the .jslib does - UTF-8 bytes plus a NUL - with extra NUL
        /// padding so that a UTF-16 reader cannot run off the end of the block looking for a wide
        /// terminator.
        /// </summary>
        private static IntPtr AllocUtf8(string value, out int byteCount)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            byteCount = bytes.Length;

            const int padding = 16;
            IntPtr block = Marshal.AllocHGlobal(bytes.Length + padding);
            Marshal.Copy(bytes, 0, block, bytes.Length);
            for (int i = 0; i < padding; i++) Marshal.WriteByte(block, bytes.Length + i, 0);
            return block;
        }

        [Test]
        public void PtrToStringUtf8ExistsInThisProjectsApiProfileAndRoundTripsThai()
        {
            IntPtr block = AllocUtf8(Thai, out int byteCount);
            try
            {
                Assert.AreEqual(15, byteCount, "Thai is three UTF-8 bytes per character here");
                Assert.AreEqual(Thai, Marshal.PtrToStringUTF8(block));
            }
            finally
            {
                Marshal.FreeHGlobal(block);
            }
        }

        [Test]
        public void PtrToStringUtf8RoundTripsAnAsciiQueryStringToo()
        {
            const string query = "?patient_id=b2d4f6a8&tier=2&lang=th";
            IntPtr block = AllocUtf8(query, out _);
            try
            {
                Assert.AreEqual(query, Marshal.PtrToStringUTF8(block));
            }
            finally
            {
                Marshal.FreeHGlobal(block);
            }
        }

        [Test]
        public void AnEmptyQueryStringComesBackAsEmptyNotNull()
        {
            IntPtr block = AllocUtf8(string.Empty, out _);
            try
            {
                Assert.AreEqual(string.Empty, Marshal.PtrToStringUTF8(block));
            }
            finally
            {
                Marshal.FreeHGlobal(block);
            }
        }

        /// <summary>
        /// The defect the plan shipped, made visible. If this ever starts passing-as-equal it means
        /// PtrToStringAuto became UTF-8 on the running platform, and the guard in
        /// WebBridgeContractTests can be relaxed - but until then, Auto is the wrong reader and this
        /// is the evidence.
        /// </summary>
        [Test]
        public void PtrToStringAutoManglesTheSameBufferWhichIsWhyItIsNotUsed()
        {
            IntPtr block = AllocUtf8(Thai, out _);
            try
            {
                string auto = Marshal.PtrToStringAuto(block);
                Assert.AreNotEqual(Thai, auto,
                    "Marshal.PtrToStringAuto returned the correct Thai string, which means the " +
                    "platform's 'Auto' encoding is UTF-8 here. That is not true on Windows/Mono, " +
                    "so re-check before treating Auto as safe.");
            }
            finally
            {
                Marshal.FreeHGlobal(block);
            }
        }

        /// <summary>
        /// The received wisdom is that "a pure-ASCII query string would survive either way", which is
        /// why Auto is supposed to be a subtle bug rather than an obvious one. On this runtime that is
        /// not what happens: Auto is UTF-16, and UTF-16-decoding ASCII UTF-8 bytes pairs them up into
        /// CJK-range characters. The observed reading is written to the test output so the claim can
        /// be checked against evidence rather than repeated.
        /// </summary>
        [Test]
        public void PtrToStringAutoIsWrongForPlainAsciiToo()
        {
            const string query = "?patient_id=b2d4f6a8&tier=2";
            IntPtr block = AllocUtf8(query, out _);
            try
            {
                string auto = Marshal.PtrToStringAuto(block);
                TestContext.WriteLine("PtrToStringUTF8 -> " + Marshal.PtrToStringUTF8(block));
                TestContext.WriteLine("PtrToStringAuto -> " + auto);
                TestContext.WriteLine("Marshal.SystemDefaultCharSize -> " + Marshal.SystemDefaultCharSize);

                Assert.AreEqual(query, Marshal.PtrToStringUTF8(block));
                Assert.AreNotEqual(query, auto,
                    "PtrToStringAuto read the ASCII query string correctly on this runtime, so the " +
                    "encoding mismatch really is invisible for ASCII here. Keep the explicit UTF-8 " +
                    "reader regardless - Thai patient identifiers are in scope.");
            }
            finally
            {
                Marshal.FreeHGlobal(block);
            }
        }
    }
}
