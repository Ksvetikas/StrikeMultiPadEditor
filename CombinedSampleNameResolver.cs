using System;
using System.IO;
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

        // Separate directory-level HAD/WAV metadata evidence from the
        // KITI-to-factory-name translation above. This does not claim that
        // a kit's two-byte sample reference is a WAV filename or HAD ID.
        var embeddedMetadata = BackupSampleMetadataScanner.Scan(backupPath);

        output.AppendLine("POSSIBLE CATALOGUE-NAME TO HAD/WAV MATCHES (TEXT MATCH ONLY)");
        output.AppendLine("KITI REF | CATALOGUE NAME | HAD FILE | EMBEDDED NAME | WAV PATH");
        output.AppendLine("--------------------------------------------------------------------------------");
        int nameCorrelationCount = 0;
        foreach (string reference in references)
        {
            if (!catalogueLookup.TryGetValue(reference, out var catalogueMatch))
                continue;

            string normalizedCatalogueName = NormalizeSampleName(catalogueMatch.SampleName);
            foreach (var item in embeddedMetadata.Where(x =>
                         string.Equals(
                             NormalizeSampleName(x.SampleName),
                             normalizedCatalogueName,
                             StringComparison.OrdinalIgnoreCase)))
            {
                output.AppendLine(
                    $"{reference} | {catalogueMatch.SampleName} | " +
                    $"{item.HadFileName} | {item.SampleName} | {item.SamplePath}");
                nameCorrelationCount++;
            }
        }
        if (nameCorrelationCount == 0)
            output.AppendLine("[no matching names]");
        output.AppendLine("NOTE: These are text-name correlations only, not proof of a binary KITI-reference-to-HAD link.");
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
        output.AppendLine("NOTE: HAD/WAV rows are directory metadata observations. They are not yet linked to individual KITI sample references.");
        output.AppendLine();
        output.AppendLine("END OF COMBINED SAMPLE NAME LOOKUP");
        return output.ToString();
    }

    private static string NormalizeSampleName(string name)
    {
        string normalized = name.Trim();
        if (normalized.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
            normalized = normalized[..^4];
        return normalized;
    }
}
