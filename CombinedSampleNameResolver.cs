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

        var layerLookup = LayerSampleNameResolver.BuildLookup(backupPath);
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

        int layerMatches = references.Count(r => layerLookup.ContainsKey(r));
        int catalogueMatches = references.Count(r => !layerLookup.ContainsKey(r) && catalogueLookup.ContainsKey(r));
        int factoryFallbacks = references.Count(r => !layerLookup.ContainsKey(r) &&
            !catalogueLookup.ContainsKey(r) && factoryLookup.ContainsKey(r));
        int unresolved = references.Count(r => !layerLookup.ContainsKey(r) &&
            !catalogueLookup.ContainsKey(r) && !factoryLookup.ContainsKey(r));

        var output = new StringBuilder();
        output.AppendLine("STRIKE MULTIPAD COMBINED LAYER REFERENCE -> SAMPLE NAME LOOKUP");
        output.AppendLine($"Backup: {Path.GetFileName(backupPath)}");
        output.AppendLine("Priority: layer metadata, direct full-catalogue identifier, factory translation fallback.");
        output.AppendLine();
        output.AppendLine($"DISTINCT ASSIGNED REFERENCES: {references.Count}");
        output.AppendLine($"RESOLVED FROM LAYER METADATA: {layerMatches}");
        output.AppendLine($"RESOLVED FROM FULL CATALOGUE: {catalogueMatches}");
        output.AppendLine($"RESOLVED FROM FACTORY FALLBACK: {factoryFallbacks}");
        output.AppendLine($"UNRESOLVED: {unresolved}");
        output.AppendLine();
        output.AppendLine("REFERENCE | CHOSEN SAMPLE NAME | SOURCE | LAYER NAME | CATALOGUE NAME | FACTORY NAME");
        output.AppendLine("------------------------------------------------------------------------------------------------");

        foreach (string reference in references)
        {
            bool hasLayer = layerLookup.TryGetValue(reference, out var layerMatch);
            bool hasCatalogue = catalogueLookup.TryGetValue(reference, out var catalogueMatch);
            bool hasFactory = factoryLookup.TryGetValue(reference, out var factoryMatch);

            string chosenName;
            string source;
            if (hasLayer) { chosenName = layerMatch!.SampleName; source = "Layer metadata"; }
            else if (hasCatalogue) { chosenName = catalogueMatch!.SampleName; source = "Full catalogue"; }
            else if (hasFactory) { chosenName = factoryMatch!.SampleName; source = "Factory translation"; }
            else { chosenName = "[not found]"; source = "Unresolved"; }

            output.AppendLine($"{reference} | {chosenName} | {source} | " +
                $"{(hasLayer ? layerMatch!.SampleName : "—")} | " +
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
}
