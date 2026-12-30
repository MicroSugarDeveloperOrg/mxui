# The two repositories can be packed independently. Keep their checks identical.
function Assert-PackagePaths([string]$Path) {
    if (-not ('Mxui.Release.PackagePaths' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
namespace Mxui.Release {
    public static class PackagePaths {
        // Require both separators. A virtual filesystem root alone is not a build path.
        static readonly Regex Home = new Regex(
            @"(?i:/Users/|/home/|[a-z]:[\\/]+Users[\\/]+)(?<user>[^""/\\\x00-\x1f]{1,255})[/\\]",
            RegexOptions.CultureInvariant);

        static bool PrivatePath(string value) {
            foreach (Match m in Home.Matches(value)) {
                string name = m.Groups["user"].Value;
                if (name != "runner" && name != "runneradmin" && name != "vsts") return true;
            }
            return false;
        }

        public static bool ContainsHome(Stream input, byte[] buffer, int carry = 0) {
            int read;
            while ((read = input.Read(buffer, carry, buffer.Length - carry)) > 0) {
                int length = carry + read;
                if (PrivatePath(Encoding.UTF8.GetString(buffer, 0, length))) return true;
                // CodeView and native string tables can start at either byte offset.
                for (int offset = 0; offset < 2; offset++) {
                    if (PrivatePath(Encoding.Unicode.GetString(buffer, offset, length - offset)) ||
                        PrivatePath(Encoding.BigEndianUnicode.GetString(buffer, offset, length - offset))) return true;
                }
                carry = Math.Min(1100, length);
                Buffer.BlockCopy(buffer, length - carry, buffer, 0, carry);
            }
            return false;
        }

        static void Scan(Stream input, string name, byte[] buffer, int depth) {
            if (depth > 16) throw new InvalidDataException("Archive nesting limit exceeded");
            int count = 0;
            while (count < 4) {
                int read = input.Read(buffer, count, 4 - count);
                if (read == 0) return;
                count += read;
            }
            bool zip = buffer[0] == 80 && buffer[1] == 75 && buffer[2] == 3 && buffer[3] == 4;
            bool gzip = buffer[0] == 31 && buffer[1] == 139 && buffer[2] == 8;
            bool brotli = name.EndsWith(".br", StringComparison.OrdinalIgnoreCase);
            if (zip || gzip || brotli) {
                using var stored = new MemoryStream();
                stored.Write(buffer, 0, count);
                input.CopyTo(stored);
                stored.Position = 0;
                if (zip) {
                    Check(stored, buffer, depth + 1);
                } else {
                    using Stream content = gzip ? new GZipStream(stored, CompressionMode.Decompress)
                        : new BrotliStream(stored, CompressionMode.Decompress);
                    Scan(content, Path.GetFileNameWithoutExtension(name), buffer, depth + 1);
                }
            } else if (ContainsHome(input, buffer, count)) {
                throw new InvalidDataException("User directory");
            }
        }

        static void Check(Stream stream, byte[] buffer, int depth) {
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
            foreach (var entry in zip.Entries) {
                try {
                    if (PrivatePath(entry.FullName)) throw new InvalidDataException("User directory");
                    using var input = entry.Open();
                    Scan(input, entry.Name, buffer, depth);
                } catch (Exception error) {
                    // Never expose archive directory names or bytes from the matched path.
                    string file = Path.GetFileName(entry.FullName.Replace('\\', '/'));
                    throw new InvalidDataException(file + (error is InvalidDataException ? ": " + error.Message : ": unreadable entry"));
                }
            }
        }
        public static void Check(string path) {
            using var input = File.OpenRead(path);
            Check(input, new byte[131072], 0);
        }
    }
}
'@
    }
    try { [Mxui.Release.PackagePaths]::Check($Path) }
    catch { throw "Package path check failed for $([IO.Path]::GetFileName($Path)): $($_.Exception.GetBaseException().Message)" }
}
