using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace StrikeMultiPadEditor;

/// <summary>
/// Loads standalone .kit files from an extracted Strike MultiPad SD-card backup.
/// A standalone kit starts with a KITH header followed by its KITI records.
/// </summary>
public static class SdCardKitLoader
{
    private const int MinimumKitLength = 0x2660;
    private const int KitNameOffset = 0xC0;
    private const int KitNameLength = 32;
    private const int ExpectedKitiCount = 24;

    public static List<KitFile> ReadKits(string sdRoot)
    {
        if (!Directory.Exists(sdRoot))
            throw new DirectoryNotFoundException($"SD-card folder not found: {sdRoot}");

        string kitFolder = Path.Combine(sdRoot, "KIT");
        if (!Directory.Exists(kitFolder))
            throw new DirectoryNotFoundException(
                $"The selected folder does not contain a KIT subfolder: {kitFolder}");

        string[] files = Directory.GetFiles(
            kitFolder, "*.kit", SearchOption.TopDirectoryOnly);

        if (files.Length == 0)
            throw new InvalidDataException($"No .kit files were found in {kitFolder}");

        var kits = new List<KitFile>();

        foreach (string file in files.OrderBy(
                     x => Path.GetFileName(x), StringComparer.OrdinalIgnoreCase))
        {
            byte[] data = File.ReadAllBytes(file);

            if (data.Length < MinimumKitLength ||
                Encoding.ASCII.GetString(data, 0, 4) != "KITH")
            {
                throw new InvalidDataException(
                    $"'{Path.GetFileName(file)}' is not a recognised standalone Strike MultiPad kit file.");
            }

            int kitiCount = KitDecoder.FindKitiStructures(data).Count;
            if (kitiCount != ExpectedKitiCount)
            {
                throw new InvalidDataException(
                    $"'{Path.GetFileName(file)}' contains {kitiCount} KITI records; expected {ExpectedKitiCount}.");
            }

            string kitName = ReadKitName(data);
            if (string.IsNullOrWhiteSpace(kitName))
                kitName = Path.GetFileNameWithoutExtension(file);

            kits.Add(new KitFile
            {
                FileName = kitName + ".kit",
                RecordOffset = 0,
                Data = data,
                TrailingBytes = [],
                IsStandaloneFile = true
            });
        }

        return kits;
    }

    private static string ReadKitName(byte[] data)
    {
        if (data.Length < KitNameOffset + KitNameLength)
            return "";

        string value = Encoding.ASCII.GetString(
            data, KitNameOffset, KitNameLength);

        int nullIndex = value.IndexOf('\0');
        if (nullIndex >= 0)
            value = value[..nullIndex];

        return value.Trim();
    }
}
