using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace StrikeMultiPadEditor;

public sealed class BackupSampleMetadata
{
    public string HadFileName { get; init; } = "";
    public string SampleName { get; init; } = "";
    public string SamplePath { get; init; } = "";
    public long HadMetadataOffset { get; init; }
    public long SampleMetadataOffset { get; init; }
    public int WavMatchCount { get; init; }

    public string Status =>
        WavMatchCount > 1
            ? "Ambiguous WAV metadata matches"
            : WavMatchCount == 1 &&
              !string.IsNullOrWhiteSpace(SamplePath)
                ? "WAV metadata found"
                : "No WAV metadata match";
}

public static class BackupSampleMetadataScanner
{
    private const int FirstEntryOffset = 0x40;
    private const int HeaderSize = 0x180;
    private const int NextEntryFieldOffset = 0x10;
    private const int FileNameOffset = 0xF0;
    private const int FileNameLength = 32;

    private static readonly byte[] PathMarker =
        Encoding.ASCII.GetBytes("PATH");

    private sealed class DirectoryEntry
    {
        public int HeaderOffset { get; init; }
        public int EntryEnd { get; init; }
        public int PayloadOffset { get; init; }
        public int PayloadLength { get; init; }
        public string Type { get; init; } = "";
        public string FileName { get; init; } = "";
    }

    private sealed class WavRecord
    {
        public string SampleName { get; init; } = "";
        public string SamplePath { get; init; } = "";
        public long Offset { get; init; }
    }

    public static List<BackupSampleMetadata> Scan(string backupPath)
    {
        if (!File.Exists(backupPath))
            throw new FileNotFoundException(
                "Backup file not found.", backupPath);

        byte[] data = File.ReadAllBytes(backupPath);
        List<DirectoryEntry> entries = ReadDirectory(data);

        var hadEntries = entries
            .Where(x => x.FileName.EndsWith(
                ".had", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var wavRecords = new List<WavRecord>();

        foreach (DirectoryEntry entry in entries.Where(x =>
                     x.Type == "RIFF" ||
                     x.FileName.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)))
        {
            wavRecords.AddRange(FindWavRecords(data, entry));
        }

        var wavByNumber = wavRecords
            .GroupBy(x => GetFileNumber(x.SamplePath), StringComparer.OrdinalIgnoreCase)
            .Where(x => !string.IsNullOrWhiteSpace(x.Key))
            .ToDictionary(
                x => x.Key,
                x => x.OrderBy(item => item.Offset).ToList(),
                StringComparer.OrdinalIgnoreCase);

        var results = new List<BackupSampleMetadata>();

        foreach (DirectoryEntry had in hadEntries.OrderBy(x => x.HeaderOffset))
        {
            string number = GetFileNumber(had.FileName);
            wavByNumber.TryGetValue(number, out List<WavRecord>? matches);
            WavRecord? wav = matches?.FirstOrDefault();

            results.Add(new BackupSampleMetadata
            {
                HadFileName = had.FileName,
                HadMetadataOffset = had.HeaderOffset + FileNameOffset,
                SampleName = wav?.SampleName ?? "",
                SamplePath = wav?.SamplePath ?? "",
                SampleMetadataOffset = wav?.Offset ?? 0,
                WavMatchCount = matches?.Count ?? 0
            });
        }

        return results;
    }

    private static List<DirectoryEntry> ReadDirectory(byte[] data)
    {
        var entries = new List<DirectoryEntry>();
        int offset = FirstEntryOffset;

        while (offset < data.Length)
        {
            if (offset + HeaderSize > data.Length ||
                !Matches(data, offset, Encoding.ASCII.GetBytes("FILEH")))
            {
                throw new InvalidDataException(
                    $"Invalid FILEH directory entry at 0x{offset:X8}.");
            }

            uint next = ReadUInt32(data, offset + NextEntryFieldOffset);
            if (next <= offset)
                throw new InvalidDataException(
                    $"Invalid next-entry pointer at 0x{offset:X8}.");

            if (next > (ulong)data.Length + 64UL)
                throw new InvalidDataException(
                    $"Next-entry pointer 0x{next:X8} exceeds backup bounds.");

            int end = (int)Math.Min((ulong)next, (ulong)data.Length);
            int payloadOffset = offset + HeaderSize;

            if (end < payloadOffset + 4)
                throw new InvalidDataException(
                    $"Entry at 0x{offset:X8} has an incomplete payload.");

            string type = Encoding.ASCII.GetString(
                data, payloadOffset, 4);

            entries.Add(new DirectoryEntry
            {
                HeaderOffset = offset,
                EntryEnd = end,
                PayloadOffset = payloadOffset,
                PayloadLength = end - payloadOffset,
                Type = type,
                FileName = ReadFixedAscii(
                    data, offset + FileNameOffset, FileNameLength)
            });

            if (next >= data.Length)
                break;

            offset = checked((int)next);
        }

        return entries;
    }

    private static List<WavRecord> FindWavRecords(
        byte[] data,
        DirectoryEntry entry)
    {
        var results = new List<WavRecord>();
        int start = entry.HeaderOffset;
        int end = entry.EntryEnd;

        for (int i = start; i <= end - PathMarker.Length; i++)
        {
            if (!Matches(data, i, PathMarker))
                continue;

            string path = ReadPathAfterMarker(data, i, end);
            if (!path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                continue;

            results.Add(new WavRecord
            {
                SampleName = ReadPreviousPrintableRun(data, i, start),
                SamplePath = path,
                Offset = i
            });
        }

        return results
            .GroupBy(x => x.SamplePath, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.OrderBy(item => item.Offset).First())
            .ToList();
    }

    private static string ReadPathAfterMarker(
        byte[] data,
        int markerOffset,
        int entryEnd)
    {
        int start = -1;
        int searchEnd = Math.Min(entryEnd, markerOffset + 32);

        for (int i = markerOffset + PathMarker.Length; i < searchEnd; i++)
        {
            if (data[i] == (byte)'\\' || data[i] == (byte)'/')
            {
                start = i;
                break;
            }
        }

        if (start < 0)
            return "";

        int end = start;
        while (end < entryEnd &&
               data[end] >= 32 &&
               data[end] <= 126)
        {
            end++;
        }

        return Encoding.ASCII.GetString(data, start, end - start);
    }

    private static string ReadPreviousPrintableRun(
        byte[] data,
        int position,
        int lowerBound)
    {
        int end = position - 1;
        while (end >= lowerBound &&
               (data[end] < 32 || data[end] > 126))
        {
            end--;
        }

        if (end < lowerBound)
            return "";

        int start = end;
        while (start >= lowerBound &&
               data[start] >= 32 &&
               data[start] <= 126)
        {
            start--;
        }

        return Encoding.ASCII.GetString(
            data, start + 1, end - start).Trim();
    }

    private static string ReadFixedAscii(
        byte[] data,
        int offset,
        int length)
    {
        if (offset < 0 || offset + length > data.Length)
            return "";

        string value = Encoding.ASCII.GetString(data, offset, length);
        int nul = value.IndexOf('\0');
        if (nul >= 0)
            value = value[..nul];

        return value.Trim();
    }

    private static uint ReadUInt32(byte[] data, int offset)
    {
        if (offset < 0 || offset + 4 > data.Length)
            throw new InvalidDataException(
                $"Cannot read directory pointer at 0x{offset:X8}.");

        return (uint)(
            data[offset] |
            (data[offset + 1] << 8) |
            (data[offset + 2] << 16) |
            (data[offset + 3] << 24));
    }

    private static string GetFileNumber(string path)
    {
        string normalized = path.Replace('\\', Path.DirectorySeparatorChar)
            .Replace('/', Path.DirectorySeparatorChar);

        return Path.GetFileNameWithoutExtension(normalized).Trim();
    }

    private static bool Matches(
        byte[] data,
        int offset,
        byte[] pattern)
    {
        if (offset < 0 || offset + pattern.Length > data.Length)
            return false;

        for (int i = 0; i < pattern.Length; i++)
        {
            if (data[offset + i] != pattern[i])
                return false;
        }

        return true;
    }
}
