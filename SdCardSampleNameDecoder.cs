using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace StrikeMultiPadEditor;

/// <summary>
/// Resolves KITI sample references against the numbered WAV/HEAD/*.had
/// metadata files in an extracted SD-card backup. The two-byte KITI
/// reference is a big-endian integer N; N maps to folder N / 100 and
/// file N % 100 (for example 893 -> 008/93.had).
/// </summary>
public static class SdCardSampleNameDecoder
{
    private const int NameOffset = 0x40;

    public static Dictionary<string, WaveSampleNameMatch> BuildLookup(string sdRoot)
    {
        if (!Directory.Exists(sdRoot))
            throw new DirectoryNotFoundException($"SD-card folder not found: {sdRoot}");

        string headFolder = Path.Combine(sdRoot, "WAV", "HEAD");
        if (!Directory.Exists(headFolder))
            throw new DirectoryNotFoundException(
                $"The selected SD-card folder does not contain WAV\\HEAD: {headFolder}");

        var result = new Dictionary<string, WaveSampleNameMatch>(
            StringComparer.OrdinalIgnoreCase);

        foreach (string file in Directory.GetFiles(
                     headFolder, "*.had", SearchOption.AllDirectories))
        {
            string folderText =
                Path.GetFileName(Path.GetDirectoryName(file)) ?? string.Empty;
            string numberText =
                Path.GetFileNameWithoutExtension(file) ?? string.Empty;

            if (!int.TryParse(folderText, out int folderNumber) ||
                !int.TryParse(numberText, out int fileNumber) ||
                folderNumber < 0 || fileNumber < 0 || fileNumber > 99)
                continue;

            int sampleNumber = checked(folderNumber * 100 + fileNumber);
            if (sampleNumber > ushort.MaxValue)
                continue;

            byte[] data = File.ReadAllBytes(file);
            if (data.Length < NameOffset || Encoding.ASCII.GetString(data, 0, 4) != "INTH")
                continue;

            string sampleName = ReadNullTerminatedAscii(data, NameOffset);
            if (string.IsNullOrWhiteSpace(sampleName))
                sampleName = ReadNameFromPath(data);

            if (string.IsNullOrWhiteSpace(sampleName))
                continue;

            string reference =
                $"{(sampleNumber >> 8):X2} {(sampleNumber & 0xFF):X2}";

            result.TryAdd(reference, new WaveSampleNameMatch
            {
                Reference = reference,
                SampleIndex = sampleNumber,
                SampleName = sampleName,
                NameRecordOffset = NameOffset
            });
        }

        if (result.Count == 0)
            throw new InvalidDataException(
                $"No readable INTH sample metadata files were found under {headFolder}");

        return result;
    }

    public static string BuildReport(string sdRoot)
    {
        Dictionary<string, WaveSampleNameMatch> lookup = BuildLookup(sdRoot);
        List<KitFile> kits = SdCardKitLoader.ReadKits(sdRoot);

        var references = kits
            .SelectMany(CandidateLayerDecoder.Decode)
            .Where(layer => layer.IsAssigned)
            .Select(layer => layer.SampleReference)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => ParseReference(x))
            .ToList();

        int matched = references.Count(x => lookup.ContainsKey(x));
        var output = new StringBuilder();

        output.AppendLine("STRIKE MULTIPAD SD-CARD SAMPLE REFERENCE RESULTS");
        output.AppendLine($"SD-card folder: {sdRoot}");
        output.AppendLine($"Kit files loaded: {kits.Count}");
        output.AppendLine($"HAD metadata records indexed: {lookup.Count}");
        output.AppendLine($"Distinct assigned KITI references: {references.Count}");
        output.AppendLine($"Resolved references: {matched}");
        output.AppendLine($"Unresolved references: {references.Count - matched}");
        output.AppendLine();
        output.AppendLine("REFERENCE | DECIMAL ID | SAMPLE NAME | RESULT");
        output.AppendLine("---------------------------------------------------------------");

        foreach (string reference in references)
        {
            if (lookup.TryGetValue(reference, out WaveSampleNameMatch? match))
            {
                output.AppendLine(
                    $"{reference} | {match.SampleIndex} | {match.SampleName} | Matched");
            }
            else
            {
                output.AppendLine(
                    $"{reference} | {ParseReference(reference)} | [not found] | Unresolved");
            }
        }

        output.AppendLine();
        output.AppendLine("Mapping rule tested against the SD-card files:");
        output.AppendLine("The two-byte KITI reference is interpreted as a big-endian integer N.");
        output.AppendLine("N=893 resolves to WAV/HEAD/008/93.had; N=7747 resolves to WAV/HEAD/077/47.had.");
        output.AppendLine("WAV audio files are not required for this name lookup.");
        return output.ToString();
    }

    private static int ParseReference(string reference)
    {
        string[] parts = reference.Split(
            ' ', StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length != 2 ||
            !byte.TryParse(parts[0], System.Globalization.NumberStyles.HexNumber,
                null, out byte high) ||
            !byte.TryParse(parts[1], System.Globalization.NumberStyles.HexNumber,
                null, out byte low))
            return int.MaxValue;

        return (high << 8) | low;
    }

    private static string ReadNullTerminatedAscii(byte[] data, int offset)
    {
        if (offset < 0 || offset >= data.Length)
            return "";

        int end = offset;
        while (end < data.Length && data[end] != 0)
        {
            if (data[end] < 32 || data[end] > 126)
                return "";
            end++;
        }

        return Encoding.ASCII.GetString(data, offset, end - offset).Trim();
    }

    private static string ReadNameFromPath(byte[] data)
    {
        byte[] marker = Encoding.ASCII.GetBytes("PATH");
        int markerOffset = FindBytes(data, marker);
        if (markerOffset < 0)
            return "";

        // The PATH marker is followed by a four-byte field and then the path.
        string path = ReadNullTerminatedAscii(data, markerOffset + 8);
        string fileName = Path.GetFileNameWithoutExtension(path);
        return fileName.Replace('_', ' ').Trim();
    }

    private static int FindBytes(byte[] data, byte[] pattern)
    {
        for (int i = 0; i <= data.Length - pattern.Length; i++)
        {
            bool found = true;
            for (int j = 0; j < pattern.Length; j++)
            {
                if (data[i + j] != pattern[j])
                {
                    found = false;
                    break;
                }
            }

            if (found)
                return i;
        }

        return -1;
    }
}
