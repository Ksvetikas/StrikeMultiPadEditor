using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace StrikeMultiPadEditor;

/// <summary>
/// Converts any binary source into small, lossless Base64 text parts.
/// Each part represents a consecutive range of the original file.
/// The manifest records offsets, lengths, and SHA-256 checksums so the
/// original byte stream can be reconstructed and verified exactly.
/// </summary>
public static class BinaryTextExporter
{
    // 256 KiB of source data becomes about 350 KiB of Base64 text,
    // small enough for individual GitHub text-file inspection.
    private const int ChunkSize = 256 * 1024;

    public static void Export(string sourcePath, string outputDirectory)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
            throw new ArgumentException("A source file is required.", nameof(sourcePath));

        if (!File.Exists(sourcePath))
            throw new FileNotFoundException("The selected source file was not found.", sourcePath);

        if (Directory.Exists(outputDirectory) &&
            Directory.GetFiles(outputDirectory, "*", SearchOption.TopDirectoryOnly).Length > 0)
        {
            throw new IOException(
                "The output folder is not empty. Choose a new folder so existing files are not overwritten.");
        }

        Directory.CreateDirectory(outputDirectory);

        var sourceInfo = new FileInfo(sourcePath);
        string sourceHash;
        using (var hashStream = new FileStream(
                   sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            sourceHash = Convert.ToHexString(SHA256.HashData(hashStream));
        }

        var manifest = new StringBuilder();
        manifest.AppendLine("STRIKE MULTIPAD - REVERSIBLE BINARY TEXT EXPORT");
        manifest.AppendLine("================================================");
        manifest.AppendLine($"Original filename: {sourceInfo.Name}");
        manifest.AppendLine($"Original length: {sourceInfo.Length} bytes");
        manifest.AppendLine($"Original SHA-256: {sourceHash}");
        manifest.AppendLine($"Encoding: Base64 (standard RFC 4648 alphabet)");
        manifest.AppendLine($"Source bytes per part: {ChunkSize}");
        manifest.AppendLine("Each part file contains one Base64 line and decodes to the exact byte range stated below.");
        manifest.AppendLine("Part numbering starts at 1. Offsets are zero-based and refer to the original file.");
        manifest.AppendLine();
        manifest.AppendLine("PART | ORIGINAL OFFSET | SOURCE LENGTH | PART SHA-256 | FILE");

        byte[] buffer = new byte[ChunkSize];
        long offset = 0;
        int partNumber = 0;

        using var source = new FileStream(
            sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var wholeFileHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        while (true)
        {
            int count = 0;
            while (count < buffer.Length)
            {
                int read = source.Read(buffer, count, buffer.Length - count);
                if (read == 0)
                    break;
                count += read;
            }

            if (count == 0)
                break;

            partNumber++;
            byte[] partBytes = buffer.AsSpan(0, count).ToArray();
            wholeFileHash.AppendData(partBytes);

            string partHash = Convert.ToHexString(SHA256.HashData(partBytes));
            string partName = $"part_{partNumber:D4}.b64.txt";
            string base64 = Convert.ToBase64String(partBytes);

            File.WriteAllText(
                Path.Combine(outputDirectory, partName),
                base64 + Environment.NewLine,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            manifest.AppendLine(
                $"{partNumber:D4} | {offset} | {count} | {partHash} | {partName}");

            offset += count;
        }

        string exportedHash = Convert.ToHexString(wholeFileHash.GetHashAndReset());
        if (!string.Equals(sourceHash, exportedHash, StringComparison.OrdinalIgnoreCase))
        {
            throw new IOException(
                "The source file changed while it was being exported. The combined export checksum does not match the initial source checksum.");
        }

        if (offset != sourceInfo.Length)
        {
            throw new IOException(
                $"The exported byte count ({offset}) does not match the original file length ({sourceInfo.Length}).");
        }

        manifest.AppendLine();
        manifest.AppendLine($"Total parts: {partNumber}");
        manifest.AppendLine($"Total exported source bytes: {offset}");
        manifest.AppendLine($"Verified combined SHA-256: {exportedHash}");
        manifest.AppendLine("Verification: PASS");
        manifest.AppendLine();
        manifest.AppendLine("RECONSTRUCTION");
        manifest.AppendLine("1. Read the part files in ascending numeric order.");
        manifest.AppendLine("2. Base64-decode each file.");
        manifest.AppendLine("3. Concatenate the decoded bytes without adding separators.");
        manifest.AppendLine("4. Verify the resulting file length and SHA-256 against the values above.");
        manifest.AppendLine();
        manifest.AppendLine("IMPORTANT");
        manifest.AppendLine("The original binary was opened read-only and was not modified.");
        manifest.AppendLine("Do not edit, reformat, or rename the part files. Keep this manifest with all parts.");

        File.WriteAllText(
            Path.Combine(outputDirectory, "MANIFEST.txt"),
            manifest.ToString(),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }
}
