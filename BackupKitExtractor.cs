using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace StrikeMultiPadEditor;

public sealed class KitFile
{
    public string FileName { get; init; } = "";
    public int RecordOffset { get; init; }
    public byte[] Data { get; init; } = [];
    public byte[] TrailingBytes { get; init; } = [];
    public bool IsStandaloneFile { get; init; }
    public string RecordType => KitType;

    public bool IsEmpty =>
        (!IsStandaloneFile && RecordType == "KITH") ||
        string.Equals(FileName, "Empty.kit",
            StringComparison.OrdinalIgnoreCase);

    public string KitType =>
        Data.Length >= 4
            ? Encoding.ASCII.GetString(Data, 0, 4)
            : "Unknown";
}

public static class BackupKitExtractor
{
    private const int FirstEntryOffset = 0x40;
    private const int FileHeaderSize = 0x180;
    // The 24 KITI records plus the 0x260-byte KITH header occupy 0x2660 bytes.
    // Remaining bytes in the directory entry are retained separately.
    private const int KitDataSize = 0x2660;
    private const int NextEntryFieldOffset = 0x10;

    public static List<KitFile> ReadKits(string backupPath)
    {
        byte[] backup = File.ReadAllBytes(backupPath);

        if (backup.Length < FirstEntryOffset + FileHeaderSize)
            throw new InvalidDataException("Backup file is too small.");

        string signature = Encoding.ASCII.GetString(backup, 0, 8);
        if (!signature.StartsWith("PACKBKF", StringComparison.Ordinal))
            throw new InvalidDataException(
                $"Unexpected backup signature: {signature}");

        var kits = new List<KitFile>();
        int offset = FirstEntryOffset;
        int entryCount = 0;

        while (offset < backup.Length)
        {
            if (offset + FileHeaderSize > backup.Length)
                throw new InvalidDataException(
                    $"Incomplete FILEH header at 0x{offset:X8}.");

            if (!Matches(backup, offset, "FILEH"))
                throw new InvalidDataException(
                    $"FILEH marker not found at directory entry 0x{offset:X8}.");

            uint nextOffsetValue = ReadUInt32LittleEndian(
                backup, offset + NextEntryFieldOffset);

            if (nextOffsetValue <= offset)
                throw new InvalidDataException(
                    $"Invalid next-entry pointer 0x{nextOffsetValue:X8} " +
                    $"at FILEH 0x{offset:X8}.");

            // The final directory pointer in Backup005 extends 18 bytes
            // beyond physical EOF. Clamp that final boundary to the file.
            if (nextOffsetValue > (ulong)backup.Length + 64UL)
                throw new InvalidDataException(
                    $"Next-entry pointer 0x{nextOffsetValue:X8} is outside " +
                    $"the expected end of the backup.");

            int entryEnd = (int)Math.Min(
                (ulong)nextOffsetValue,
                (ulong)backup.Length);

            int payloadOffset = offset + FileHeaderSize;
            int payloadLength = entryEnd - payloadOffset;

            if (payloadLength < 4)
                throw new InvalidDataException(
                    $"Entry at 0x{offset:X8} has no complete payload.");

            string type = Encoding.ASCII.GetString(
                backup, payloadOffset, 4);

            if (type == "KITC" || type == "KITH")
            {
                if (payloadLength < KitDataSize)
                    throw new InvalidDataException(
                        $"{type} entry at 0x{offset:X8} is too short. " +
                        $"Expected at least {KitDataSize} payload bytes, " +
                        $"found {payloadLength}.");

                byte[] data = new byte[KitDataSize];
                Array.Copy(backup, payloadOffset, data, 0, KitDataSize);

                int trailingLength = payloadLength - KitDataSize;
                byte[] trailingBytes = new byte[trailingLength];

                if (trailingLength > 0)
                {
                    Array.Copy(
                        backup,
                        payloadOffset + KitDataSize,
                        trailingBytes,
                        0,
                        trailingLength);
                }

                int kitNumber = kits.Count + 1;
                string kitName = type == "KITH"
                    ? $"Empty Slot {kitNumber:D3}"
                    : ReadKitName(data);

                if (string.IsNullOrWhiteSpace(kitName))
                    kitName = $"Kit record {kitNumber:D3}";

                kits.Add(new KitFile
                {
                    FileName = $"{kitName}.kit",
                    RecordOffset = offset,
                    Data = data,
                    TrailingBytes = trailingBytes
                });
            }

            entryCount++;

            if (nextOffsetValue >= backup.Length)
                break;

            offset = (int)nextOffsetValue;
        }

        if (kits.Count == 0)
        {
            throw new InvalidDataException(
                $"No KITC or KITH payloads found. " +
                $"File size: {backup.Length:N0} bytes. " +
                $"Directory entries scanned: {entryCount}. " +
                $"Signature: {signature}");
        }

        return kits;
    }

    private static uint ReadUInt32LittleEndian(byte[] data, int offset)
    {
        if (offset < 0 || offset + 4 > data.Length)
            throw new InvalidDataException(
                $"Cannot read 32-bit value at 0x{offset:X8}.");

        return (uint)(
            data[offset] |
            (data[offset + 1] << 8) |
            (data[offset + 2] << 16) |
            (data[offset + 3] << 24));
    }

    private static bool Matches(byte[] data, int offset, string value)
    {
        byte[] expected = Encoding.ASCII.GetBytes(value);

        if (offset < 0 || offset + expected.Length > data.Length)
            return false;

        for (int i = 0; i < expected.Length; i++)
        {
            if (data[offset + i] != expected[i])
                return false;
        }

        return true;
    }

    private static string ReadKitName(byte[] data)
    {
        const int nameOffset = 0xC0;
        const int nameLength = 32;

        if (data.Length < nameOffset + nameLength)
            return "";

        string name = Encoding.ASCII.GetString(
            data, nameOffset, nameLength);

        int nullIndex = name.IndexOf('\0');
        if (nullIndex >= 0)
            name = name.Substring(0, nullIndex);

        return name.Trim();
    }

    public static void ExtractKit(KitFile kit, string outputFolder)
    {
        Directory.CreateDirectory(outputFolder);
        File.WriteAllBytes(
            Path.Combine(outputFolder, kit.FileName),
            kit.Data);
    }
}
