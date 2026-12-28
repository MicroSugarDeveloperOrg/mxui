using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.HarmonyOS.Native.Tests;

/// <summary>.NET ends the process when it finds no OpenSSL or misses a function in it, so the static libraries, the
/// function list and what .NET needs have to match.</summary>
[TestClass]
public sealed class HarmonyOSOpenSslTests
{
    private static readonly string List = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ohos_openssl_symbols.h"));

    [TestMethod]
    [DataRow("arm64-v8a")]
    [DataRow("x86_64")]
    public void EveryListedFunctionIsInTheStaticLibraries(string abi)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "openssl", abi);
        var defined = Symbols(Path.Combine(folder, "libssl.a")).Concat(Symbols(Path.Combine(folder, "libcrypto.a"))).ToHashSet();
        var listed = Regex.Matches(List, @"^X\((\w+)\)", RegexOptions.Multiline).Select(x => x.Groups[1].Value).ToArray();
        Assert.IsTrue(listed.Length > 500);
        CollectionAssert.AreEqual(Array.Empty<string>(), listed.Where(x => !defined.Contains(x)).ToArray());
    }

    [TestMethod]
    public void HashesRandomKeysAndTlsAreListed()
    {
        foreach (var name in new[] { "EVP_sha256", "EVP_DigestInit_ex", "RAND_bytes", "EVP_aes_256_gcm", "SSL_new", "SSL_do_handshake", "d2i_X509" })
            StringAssert.Contains(List, $"X({name})");
        // .NET takes an OpenSSL with this function for version 1.0.
        Assert.IsFalse(List.Contains("X(SSL_state)"));
    }

    /// <summary>Apps restore the package by this version, and a published version never changes.</summary>
    [TestMethod]
    [DataRow("arm64-v8a")]
    [DataRow("x86_64")]
    public void ThePackageHasTheVersionOfItsLibraries(string abi)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "openssl");
        var package = Regex.Match(File.ReadAllText(Path.Combine(folder, "Version.props")), @"<MxuiHarmonyOSOpenSslVersion>(\d+\.\d+\.\d+)(\.[1-9]\d*)?<").Groups[1].Value;
        var library = Encoding.Latin1.GetString(File.ReadAllBytes(Path.Combine(folder, abi, "libcrypto.a")));
        Assert.AreEqual(Regex.Match(library, @"OpenSSL (\d+\.\d+\.\d+) \d").Groups[1].Value, package);
    }

    /// <summary>The first member of a GNU archive is its symbol index.</summary>
    private static string[] Symbols(string path)
    {
        var file = File.ReadAllBytes(path);
        Assert.AreEqual("!<arch>\n/ ", Encoding.ASCII.GetString(file, 0, 10));
        var size = int.Parse(Encoding.ASCII.GetString(file, 8 + 48, 10));
        var index = file.AsSpan(8 + 60, size);
        var count = BinaryPrimitives.ReadInt32BigEndian(index);
        return Encoding.ASCII.GetString(index[(4 + 4 * count)..]).Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }
}
