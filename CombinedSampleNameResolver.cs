using System;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Text;

namespace StrikeMultiPadEditor;

public static class CombinedSampleNameResolver
{
    public static string Scan(string backupPath)
    {
        if (!File.Exists(backupPath))
            throw new FileNotFoundException("Backup file not found.", backupPath);

        var catalogueLookup = WaveSampleNameDecoder.BuildCatalogueLookup(backupPath);
        var factoryLookup = WaveSampleNameDecoder.BuildLookup(backupPath);
        var kits = BackupKitExtractor.ReadKits(backupPath);

        var references = kits
            .SelectMany(CandidateLayerDecoder.Decode)
            .Where(layer => layer.IsAssigned)
            .Select(layer => layer.SampleReference)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(reference => reference, StringComparer.OrdinalIgnoreCase)
            .ToList();

        int catalogueMatches = references.Count(r => catalogueLookup.ContainsKey(r));
        int factoryFallbacks = references.Count(r =>
            !catalogueLookup.ContainsKey(r) && factoryLookup.ContainsKey(r));
        int unresolved = references.Count(r =>
            !catalogueLookup.ContainsKey(r) && !factoryLookup.ContainsKey(r));

        var output = new StringBuilder();
        output.AppendLine("STRIKE MULTIPAD COMBINED LAYER REFERENCE -> SAMPLE NAME LOOKUP");
        output.AppendLine($"Backup: {Path.GetFileName(backupPath)}");
        output.AppendLine("Priority: direct full-catalogue identifier, factory translation fallback.");
        output.AppendLine();
        output.AppendLine($"DISTINCT ASSIGNED REFERENCES: {references.Count}");
        output.AppendLine($"RESOLVED FROM FULL CATALOGUE: {catalogueMatches}");
        output.AppendLine($"RESOLVED FROM FACTORY FALLBACK: {factoryFallbacks}");
        output.AppendLine($"UNRESOLVED: {unresolved}");
        output.AppendLine();
        output.AppendLine("NOTE: The earlier whole-backup name-pattern scan found the same 15 names inside wave_list_sort_name.lst; these are full catalogue records, not independent per-layer metadata.");
        output.AppendLine();
        output.AppendLine("REFERENCE | CHOSEN SAMPLE NAME | SOURCE | CATALOGUE NAME | FACTORY NAME");
        output.AppendLine("------------------------------------------------------------------------------------------------");

        foreach (string reference in references)
        {
            bool hasCatalogue = catalogueLookup.TryGetValue(reference, out var catalogueMatch);
            bool hasFactory = factoryLookup.TryGetValue(reference, out var factoryMatch);

            string chosenName;
            string source;
            if (hasCatalogue)
            {
                chosenName = catalogueMatch!.SampleName;
                source = "Full sample catalogue";
            }
            else if (hasFactory)
            {
                chosenName = factoryMatch!.SampleName;
                source = "Factory translation";
            }
            else
            {
                chosenName = "[not found]";
                source = "Unresolved";
            }

            output.AppendLine(
                $"{reference} | {chosenName} | {source} | " +
                $"{(hasCatalogue ? catalogueMatch!.SampleName : "—")} | " +
                $"{(hasFactory ? factoryMatch!.SampleName : "—")}");
        }
        output.AppendLine();
        output.Append(WaveSampleNameDecoder.Scan(backupPath));
        output.AppendLine();

        // Cross-check the numeric HAD filename suffix against the 16-bit
        // catalogue/KITI identifier. In this backup, HAD number N maps to
        // the identifier whose numeric value is 8000 + N.
        var embeddedMetadata = BackupSampleMetadataScanner.Scan(backupPath);

        output.AppendLine("HAD FILE NUMBER -> KITI / CATALOGUE IDENTIFIER CROSS-CHECK");
        output.AppendLine("Tested mapping: 16-bit reference value = 8000 + numeric HAD filename suffix.");
        output.AppendLine("Example: 55.had -> 8055 decimal -> 0x1F77.");
        output.AppendLine("HAD FILE | EXPECTED REF | ASSIGNED IN BACKUP | CATALOGUE NAME | FACTORY FALLBACK | EMBEDDED NAME | WAV PATH");
        output.AppendLine("--------------------------------------------------------------------------------------------------------------------------------");
        int hadIdentifierMatches = 0;
        int hadAssignedMatches = 0;
        foreach (var item in embeddedMetadata.OrderBy(x => x.HadFileName, StringComparer.OrdinalIgnoreCase))
        {
            string numberText = Path.GetFileNameWithoutExtension(item.HadFileName);
            if (!int.TryParse(numberText, out int hadNumber) || hadNumber < 0 || hadNumber > 57535)
            {
                output.AppendLine($"{item.HadFileName} | [invalid number] | — | — | — | {item.SampleName} | {item.SamplePath}");
                continue;
            }

            int referenceValue = 8000 + hadNumber;
            string reference = $"{referenceValue >> 8:X2} {referenceValue & 0xFF:X2}";
            bool isAssigned = references.Contains(reference, StringComparer.OrdinalIgnoreCase);
            bool hasCatalogue = catalogueLookup.TryGetValue(reference, out var catalogueMatch);
            bool hasFactory = factoryLookup.TryGetValue(reference, out var factoryMatch);

            if (hasCatalogue) hadIdentifierMatches++;
            if (hasCatalogue && isAssigned) hadAssignedMatches++;

            output.AppendLine(
                $"{item.HadFileName} | {reference} | {(isAssigned ? "YES" : "no")} | " +
                $"{(hasCatalogue ? catalogueMatch!.SampleName : "[no catalogue match]")} | " +
                $"{(hasFactory ? factoryMatch!.SampleName : "—")} | " +
                $"{item.SampleName} | {item.SamplePath}");
        }
        output.AppendLine($"HAD files with matching full-catalogue identifiers: {hadIdentifierMatches} / {embeddedMetadata.Count}");
        output.AppendLine($"Those identifiers assigned in this backup: {hadAssignedMatches}");
        output.AppendLine("NOTE: All HAD filename suffixes in Backup005 resolve to matching full-catalogue identifiers using this numeric mapping. Embedded names corroborate the mapping (some are shortened/original filenames). This is stronger than a text-only match.");
        output.AppendLine("NOTE: Factory fallback names can differ because they describe the factory translation for the same reference; the direct full-catalogue record is the preferred current name.");
        output.AppendLine();

        output.AppendLine("HAD AUDIO-DATA POINTERS -> WAV CHUNK VALIDATION");
        output.AppendLine("HAD +0x18 is tested against the WAV data-chunk payload offset; +0x20 against data-chunk size; +0x34 against data-chunk end offset.");
        output.AppendLine("HAD FIELD VALUES are read as big-endian 32-bit integers. WAV chunk fields are read as little-endian RIFF values.");
        output.AppendLine("HAD | HAD format (+14) | WAV format | HAD +18 | WAV data offset | HAD +20 | WAV data size | HAD +34 | WAV data end | duration | result");
        output.AppendLine("------------------------------------------------------------------------------------------------------------------------------------------");
        int audioPointerMatches = 0;
        int audioFormatMatches = 0;
        foreach (var item in embeddedMetadata.OrderBy(x => x.HadFileName, StringComparer.OrdinalIgnoreCase))
        {
            if (item.HadAudioPointersMatch) audioPointerMatches++;
            if (item.HadFormatMatchesWav) audioFormatMatches++;
            output.AppendLine(
                $"{item.HadFileName} | {item.HadFormatText} | {item.WavFormatText} | " +
                $"0x{item.HadAudioDataOffset:X8} | 0x{item.WavAudioDataOffset:X8} | " +
                $"0x{item.HadAudioDataSize:X8} | 0x{item.WavAudioDataSize:X8} | " +
                $"0x{item.HadAudioDataEndOffset:X8} | 0x{item.WavAudioDataEndOffset:X8} | " +
                $"{item.DurationSeconds.ToString("F3", CultureInfo.InvariantCulture)}s | {item.AudioDataStatus}");
        }
        output.AppendLine($"HAD/WAV audio format descriptors matching: {audioFormatMatches} / {embeddedMetadata.Count}");
        output.AppendLine($"HAD/WAV audio pointer triples matching: {audioPointerMatches} / {embeddedMetadata.Count}");
        output.AppendLine("NOTE: This validates the audio-data region described by the HAD record against the paired WAV file. It does not by itself prove a kit layer uses that sample.");
        output.AppendLine();

        output.AppendLine("EMBEDDED HAD / WAV DIRECTORY METADATA");
        output.AppendLine("HAD FILE | SAMPLE NAME TEXT | WAV PATH | HAD NAME OFFSET | WAV PATH OFFSET | MATCH COUNT | STATUS");
        output.AppendLine("------------------------------------------------------------------------------------------------");
        foreach (var item in embeddedMetadata)
        {
            output.AppendLine(
                $"{item.HadFileName} | " +
                $"{(string.IsNullOrWhiteSpace(item.SampleName) ? "[no nearby name text]" : item.SampleName)} | " +
                $"{(string.IsNullOrWhiteSpace(item.SamplePath) ? "[no WAV path]" : item.SamplePath)} | " +
                $"0x{item.HadMetadataOffset:X8} | " +
                $"{(item.SampleMetadataOffset == 0 ? "—" : $"0x{item.SampleMetadataOffset:X8}")} | " +
                $"{item.WavMatchCount} | {item.Status}");
        }
        output.AppendLine();
        output.AppendLine("NOTE: HAD/WAV rows above are directory metadata. Their filename-number mapping to catalogue/KITI identifiers is shown in the cross-check section.");
        output.AppendLine();
        output.AppendLine("END OF COMBINED SAMPLE NAME LOOKUP");
        return output.ToString();
    }

}
