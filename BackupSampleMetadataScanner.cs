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
    public byte HadBitsPerSample { get; init; }
    public byte HadChannels { get; init; }
    public ushort HadSampleRate { get; init; }
    public string HadFormatText => $"{HadChannels} channel(s), {HadSampleRate} Hz, {HadBitsPerSample}-bit";
    public bool HadFormatMatchesWav => WavHeaderFound &&
        HadBitsPerSample == WavBitsPerSample &&
        HadChannels == WavChannels &&
        HadSampleRate == WavSampleRate;
    public uint HadAudioDataOffset { get; init; }
    public uint HadAudioDataSize { get; init; }
    public uint HadAudioDataEndOffset { get; init; }
    public bool WavHeaderFound { get; init; }
    public uint WavAudioDataOffset { get; init; }
    public uint WavAudioDataSize { get; init; }
    public uint WavAudioDataEndOffset { get; init; }
    public uint WavSampleRate { get; init; }
    public uint WavByteRate { get; init; }
    public ushort WavChannels { get; init; }
    public ushort WavBitsPerSample { get; init; }
    public ushort WavFormatCode { get; init; }
    public string WavFormatText => WavHeaderFound
        ? $"{(WavFormatCode == 1 ? "PCM" : $"format {WavFormatCode}")}, " +
          $"{WavChannels} channel(s), {WavSampleRate} Hz, {WavBitsPerSample}-bit"
        : "WAV format not decoded";
    public double DurationSeconds => WavByteRate == 0
        ? 0
        : (double)WavAudioDataSize / WavByteRate;
    public bool HadAudioPointersMatch => WavHeaderFound &&
        HadAudioDataOffset == WavAudioDataOffset &&
        HadAudioDataSize == WavAudioDataSize &&
        HadAudioDataEndOffset == WavAudioDataEndOffset;
    public string AudioDataStatus => !WavHeaderFound
        ? "WAV audio header not found"
        : HadAudioPointersMatch
            ? "HAD audio-data pointers match WAV"
            : "HAD/WAV audio-data mismatch";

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

    private sealed class WavMetadata
    {
        public uint DataOffset { get; init; }
        public uint DataSize { get; init; }
        public uint DataEndOffset { get; init; }
        public uint SampleRate { get; init; }
        public uint ByteRate { get; init; }
        public ushort Channels { get; init; }
        public ushort BitsPerSample { get; init; }
        public ushort FormatCode { get; init; }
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

        var results = new List<BackupSampleMetadata>();

        // The sample name and its WAV PATH are stored inside the HAD
        // directory entry itself (INTH payload), not in the WAV/RIFF entry.
        foreach (DirectoryEntry had in hadEntries.OrderBy(x => x.HeaderOffset))
        {
            string number = GetFileNumber(had.FileName);
            List<WavRecord> matches = FindWavRecords(data, had)
                .Where(x => string.Equals(
                    GetFileNumber(x.SamplePath),
                    number,
                    StringComparison.OrdinalIgnoreCase))
                .OrderBy(x => x.Offset)
                .ToList();

            WavRecord? wav = matches.FirstOrDefault();
            string wavFileName = GetLeafFileName(wav?.SamplePath ?? "");
            DirectoryEntry? wavEntry = entries.FirstOrDefault(x =>
                x.Type == "RIFF" && string.Equals(
                    x.FileName, wavFileName, StringComparison.OrdinalIgnoreCase));
            WavMetadata? wavMetadata = wavEntry == null
                ? null
                : ReadWavMetadata(data, wavEntry);

            uint hadDataOffset = ReadUInt32BigEndian(data, had.PayloadOffset + 0x18);
            uint hadDataSize = ReadUInt32BigEndian(data, had.PayloadOffset + 0x20);
            uint hadDataEnd = ReadUInt32BigEndian(data, had.PayloadOffset + 0x34);

            results.Add(new BackupSampleMetadata
            {
                HadFileName = had.FileName,
                HadMetadataOffset = had.HeaderOffset + FileNameOffset,
                SampleName = wav?.SampleName ?? "",
                SamplePath = wav?.SamplePath ?? "",
                SampleMetadataOffset = wav?.Offset ?? 0,
                WavMatchCount = matches.Count,
                HadBitsPerSample = data[had.PayloadOffset + 0x14],
                HadChannels = data[had.PayloadOffset + 0x15],
                HadSampleRate = ReadUInt16BigEndian(data, had.PayloadOffset + 0x16),
                HadAudioDataOffset = hadDataOffset,
                HadAudioDataSize = hadDataSize,
                HadAudioDataEndOffset = hadDataEnd,
                WavHeaderFound = wavMetadata != null,
                WavAudioDataOffset = wavMetadata?.DataOffset ?? 0,
                WavAudioDataSize = wavMetadata?.DataSize ?? 0,
                WavAudioDataEndOffset = wavMetadata?.DataEndOffset ?? 0,
                WavSampleRate = wavMetadata?.SampleRate ?? 0,
                WavByteRate = wavMetadata?.ByteRate ?? 0,
                WavChannels = wavMetadata?.Channels ?? 0,
                WavBitsPerSample = wavMetadata?.BitsPerSample ?? 0,
                WavFormatCode = wavMetadata?.FormatCode ?? 0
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


    private static WavMetadata? ReadWavMetadata(
        byte[] data,
        DirectoryEntry entry)
    {
        int start = entry.PayloadOffset;
        int end = start + entry.PayloadLength;
        if (start < 0 || end > data.Length || end - start < 12 ||
            !Matches(data, start, Encoding.ASCII.GetBytes("RIFF")) ||
            !Matches(data, start + 8, Encoding.ASCII.GetBytes("WAVE")))
            return null;

        uint dataOffset = 0;
        uint dataSize = 0;
        uint sampleRate = 0;
        uint byteRate = 0;
        ushort channels = 0;
        ushort bitsPerSample = 0;
        ushort formatCode = 0;
        bool foundData = false;

        int cursor = start + 12;
        while (cursor + 8 <= end)
        {
            string chunkId = Encoding.ASCII.GetString(data, cursor, 4);
            uint chunkSize = ReadUInt32(data, cursor + 4);
            long chunkDataStart = (long)cursor + 8;
            long chunkDataEnd = chunkDataStart + chunkSize;
            if (chunkDataEnd > end)
                break;

            if (chunkId == "fmt " && chunkSize >= 16)
            {
                int f = checked((int)chunkDataStart);
                formatCode = ReadUInt16LittleEndian(data, f);
                channels = ReadUInt16LittleEndian(data, f + 2);
                sampleRate = ReadUInt32(data, f + 4);
                byteRate = ReadUInt32(data, f + 8);
                bitsPerSample = ReadUInt16LittleEndian(data, f + 14);
            }
            else if (chunkId == "data")
            {
                dataOffset = checked((uint)(chunkDataStart - start));
                dataSize = chunkSize;
                foundData = true;
            }

            long next = chunkDataEnd + (chunkSize & 1);
            if (next > end || next <= cursor)
                break;
            cursor = checked((int)next);
        }

        if (!foundData)
            return null;

        return new WavMetadata
        {
            DataOffset = dataOffset,
            DataSize = dataSize,
            DataEndOffset = checked(dataOffset + dataSize),
            SampleRate = sampleRate,
            ByteRate = byteRate,
            Channels = channels,
            BitsPerSample = bitsPerSample,
            FormatCode = formatCode
        };
    }

    private static string GetLeafFileName(string path)
    {
        int separator = Math.Max(path.LastIndexOf('/'), path.LastIndexOf('\\'));
        return separator >= 0 ? path[(separator + 1)..] : path;
    }

    private static ushort ReadUInt16LittleEndian(byte[] data, int offset)
    {
        return (ushort)(data[offset] | (data[offset + 1] << 8));
    }

    private static ushort ReadUInt16BigEndian(byte[] data, int offset)
    {
        if (offset < 0 || offset + 2 > data.Length)
            throw new InvalidDataException($"Cannot read big-endian value at 0x{offset:X8}.");
        return (ushort)((data[offset] << 8) | data[offset + 1]);
    }

    private static uint ReadUInt32BigEndian(byte[] data, int offset)
    {
        if (offset < 0 || offset + 4 > data.Length)
            throw new InvalidDataException($"Cannot read big-endian value at 0x{offset:X8}.");
        return (uint)((data[offset] << 24) | (data[offset + 1] << 16) |
                      (data[offset + 2] << 8) | data[offset + 3]);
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
