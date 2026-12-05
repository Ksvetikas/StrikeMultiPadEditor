using System;
using System.Collections.Generic;
using System.Linq;

namespace StrikeMultiPadEditor;

/// <summary>
/// A four-byte parameter entry found in a KITI position or layer table.
/// The last two bytes are retained as metadata; they are not assumed to
/// mean minimum and maximum for every parameter.
/// </summary>
public sealed class StrikeParameter
{
    public byte Id { get; init; }
    public byte Value { get; init; }
    public byte Metadata1 { get; init; }
    public byte Metadata2 { get; init; }
    public int RelativeOffset { get; init; }
    public bool IsKiti { get; init; }
    public string RawHex => $"{Id:X2} {Value:X2} {Metadata1:X2} {Metadata2:X2}";
    public string Meaning { get; init; } = "Unidentified parameter";
    public string Confidence { get; init; } = "Unknown";

    public string DisplayValue
    {
        get
        {
            if (IsKiti && Id == 0x08)
                return $"{Value} (MIDI note output)";
            if (IsKiti && Id == 0x09)
                return $"{Value} ({StrikeParameterDecoder.GetVelocityCurveName(Value)} candidate)";
            if (!IsKiti && Id == 0x09)
                return Value == 5
                    ? "5 (RoundRobin candidate)"
                    : $"{Value} (Playback Mode code; mapping unknown)";
            return Value.ToString();
        }
    }
}

public static class StrikeParameterDecoder
{
    public const int KitiParameterOffset = 0x28;
    public const int LayerParameterOffset = 0x08;
    public const int ParameterSlotSize = 4;
    public const int ParameterSlotCount = 22;

    public static List<StrikeParameter> DecodeKitiTable(byte[] data, int kitiOffset)
    {
        return DecodeTable(data, kitiOffset + KitiParameterOffset, true);
    }

    public static List<StrikeParameter> DecodeLayerTable(byte[] data, int layerOffset)
    {
        return DecodeTable(data, layerOffset + LayerParameterOffset, false);
    }

    private static List<StrikeParameter> DecodeTable(
        byte[] data, int tableOffset, bool isKiti)
    {
        var result = new List<StrikeParameter>();

        if (data == null || tableOffset < 0 ||
            tableOffset + ParameterSlotCount * ParameterSlotSize > data.Length)
            return result;

        for (int slot = 0; slot < ParameterSlotCount; slot++)
        {
            int offset = tableOffset + slot * ParameterSlotSize;
            byte id = data[offset];

            // FF marks an unused parameter slot in the examined records.
            if (id == 0xFF)
                continue;

            result.Add(new StrikeParameter
            {
                Id = id,
                Value = data[offset + 1],
                Metadata1 = data[offset + 2],
                Metadata2 = data[offset + 3],
                RelativeOffset = offset - (isKiti ? tableOffset - KitiParameterOffset : tableOffset - LayerParameterOffset),
                IsKiti = isKiti,
                Meaning = GetMeaning(id, isKiti),
                Confidence = GetConfidence(id, isKiti)
            });
        }

        return result;
    }

    public static string GetMeaning(byte id, bool isKiti)
    {
        if (isKiti)
        {
            return id switch
            {
                0x00 => "Kit Level",
                0x02 => "Pan (candidate)",
                0x08 => "MIDI Note Output",
                0x09 => "Curve (candidate)",
                0x10 => "Fixed Level (candidate)",
                0x11 => "Sensitivity",
                0x12 => "Threshold",
                0x16 => "Kit FX Level (candidate)",
                _ => "Unidentified KITI parameter"
            };
        }

        return id switch
        {
            0x00 => "Layer volume",
            0x02 => "Layer pan",
            0x09 => "Playback Mode (candidate)",
            0x19 => "Poly/Mono (candidate)",
            0x1A => "Fade setting A (candidate)",
            0x1B => "Fade setting B (candidate)",
            0x1C => "Sample priority (candidate)",
            // The remaining layer IDs are retained without assigning names.
            _ => "Unidentified layer parameter"
        };
    }

    private static string GetConfidence(byte id, bool isKiti)
    {
        if (isKiti)
        {
            return id switch
            {
                0x00 => "Matches documented Kit Level range and default (0–100; default 90)",
                0x02 => "Pan candidate; value 15 matches center of the documented L15–Center–R15 scale",
                0x08 => "Matches documented per-control MIDI Note Output field (000–127)",
                0x09 => "The manual lists six Curve choices, but this backup stores only 0; 0=Normal is a default-based candidate and other codes are unverified",
                0x10 => "Observed 0/90 values fit documented Off/001–127 Fixed Level settings",
                0x11 => "Observed values fit documented Sensitivity range (01–32)",
                0x12 => "Observed values fit documented Threshold range (00–32; default 04)",
                0x16 => "Range matches documented Kit FX Level (000–127); field mapping remains a candidate",
                _ => "Unknown"
            };
        }

        return id switch
        {
            0x00 => "Strong match to documented Sound > Mix > Volume (000–100)",
            0x02 => "Strong match to documented Sound > Mix > Pan (L15–Center–R15)",
            0x09 => "Observed codes are 0, 1, 2 and 5; the manual lists four Playback Mode choices. Code 5 appears on both assigned waves of the one dual-assigned example, making RoundRobin a candidate; the remaining code mapping is unknown",
            0x19 => "Observed values 0 and 1 match the two Poly/Mono choices; which code means Poly or Mono is not established",
            0x1A => "Metadata range 0–100 matches Fade In/Out; which ID is which is not established",
            0x1B => "Metadata range 0–100 matches Fade In/Out; which ID is which is not established",
            0x1C => "Metadata range 0–2 matches Low/Medium/High priority; numeric code mapping is not established",
            _ => "Unknown"
        };
    }

    public static string GetVelocityCurveName(byte value)
    {
        return value switch
        {
            0 => "Normal",
            1 => "Exp1",
            2 => "Exp2",
            3 => "Log1",
            4 => "Log2",
            5 => "Loud",
            _ => "Unknown curve code"
        };
    }

    public static string FormatTable(
        IEnumerable<StrikeParameter> parameters,
        string tableName)
    {
        var lines = new List<string> { tableName };

        foreach (StrikeParameter parameter in parameters.OrderBy(p => p.RelativeOffset))
        {
            lines.Add(
                $"  ID {parameter.Id:X2} | {parameter.Meaning} | " +
                $"value={parameter.DisplayValue} | " +
                $"metadata={parameter.Metadata1:X2} {parameter.Metadata2:X2} | " +
                $"raw={parameter.RawHex} | confidence={parameter.Confidence}");
        }

        if (lines.Count == 1)
            lines.Add("  No populated parameter entries detected.");

        return string.Join(Environment.NewLine, lines);
    }
}
