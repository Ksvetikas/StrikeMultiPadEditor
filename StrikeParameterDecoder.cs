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
                return Value == 0
                    ? "0 (Normal curve candidate)"
                    : $"{Value} (curve code; mapping unverified)";
            if (!IsKiti && Id == 0x09)
                return Value switch
                {
                    0 => "0 (OneShot candidate; common default)",
                    5 => "5 (RoundRobin; strong candidate)",
                    1 => "1 (Alter candidate; menu-order inference)",
                    2 => "2 (Loop candidate; menu-order inference)",
                    _ => $"{Value} (unknown Playback Mode code)"
                };
            if (!IsKiti && Id == 0x19)
                return Value switch
                {
                    0 => "0 (Poly/Mono or layer-state candidate; mapping unresolved)",
                    1 => "1 (Poly/Mono or layer-state candidate; mapping unresolved)",
                    _ => $"{Value} (unknown binary option)"
                };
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
                0x0C => "Pad option (candidate; Sync Group / LED color unresolved)",
                0x0E => "Beat setting A (candidate; Play/Stop Beat unresolved)",
                0x0F => "Stop Mode (candidate)",
                0x09 => "Curve (candidate)",
                0x10 => "Fixed Level (candidate)",
                0x11 => "Sensitivity (strong candidate)",
                0x12 => "Threshold (candidate)",
                0x13 => "Play Mode (candidate)",
                0x14 => "Control Mode (weak candidate)",
                0x15 => "Sound On/Off (candidate)",
                0x16 => "Kit FX Level (candidate)",
                0x17 => "Beat setting B (candidate; Play/Stop Beat unresolved)",
                _ => "Unidentified KITI parameter"
            };
        }

        return id switch
        {
            0x00 => "Layer volume",
            0x02 => "Layer pan (candidate)",
            0x09 => "Playback Mode (candidate)",
            0x10 => "Velocity Low (candidate)",
            0x19 => "Binary option (Poly/Mono or layer-state candidate; unresolved)",
            0x1A => "Fade setting A (candidate)",
            0x1B => "Fade setting B (candidate)",
            0x1C => "Priority (candidate)",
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
                0x02 => "Pan candidate; all records store 15 with metadata 00 1F, but this backup has no variation to prove the control mapping",
                0x08 => "Matches documented per-control MIDI Note Output field (000–127)",
                0x0C => "All records store 0 with metadata 00 10. The 0–16 domain could fit Sync Group (Off plus groups 1–16) or a 17-choice LED color list; this backup cannot distinguish them",
                0x0E => "All records store 40 with metadata 00 10. It forms an identical-value pair with ID 17; the manual has Play Beat and Stop Beat as a pair, but the encoding does not establish that mapping",
                0x0F => "All records store 0 with metadata 00 05. A six-value domain matches the six documented Stop Mode choices; mapping remains a candidate",
                0x09 => "The manual lists six Curve choices, but this backup stores only 0; 0=Normal is a default-based candidate and other codes are unverified",
                0x10 => "Fixed Level candidate: 1,575 records store 0 and nine store 90; all nine nonzero records are at position 0 in the nine named non-empty KITC kits, including Lenny Kravitz position 1. The value 90 is within the documented fixed-velocity range, while 0 fits Off; the binary ID is not confirmed",
                0x11 => "Strong Sensitivity candidate: values fit the documented 01–32 range and metadata is 01 20 throughout. CUSTOM DRUMS and Lenny Kravitz preserve matching values for several shared MIDI notes (46=24, 43=16, 42=16, 50=16); MIDI note 51 differs (32 vs 16), consistent with a kit-specific override. CUSTOM DRUMS also uses 30/32 at selected positions. This cross-kit pattern is stronger evidence than range alone, though the binary ID is not device-verified",
                0x12 => "Threshold candidate: 1,582 records store the documented default 4; the only two zero values are CUSTOM DRUMS positions 3 and 4",
                0x13 => "All records store 0 with metadata 00 07. A seven-choice domain matches the documented seven Play Mode choices; candidate only",
                0x14 => "All records store 0 with metadata 00 0D. The 14-value domain is close to, but does not exactly match, the documented Control Mode choices; weak candidate only",
                0x15 => "All records store 0 with metadata 00 01. The two-state domain matches the documented Sound On/Off setting; strong candidate, not confirmed",
                0x17 => "All records store 40 with metadata 00 10, identical to KITI ID 0E. The pair may correspond to Play Beat and Stop Beat, but this is unconfirmed",
                0x16 => "Kit FX Level candidate: 1,581 records store 40 and three store 0; metadata is 00 7F. The three exceptions include two CUSTOM DRUMS positions and one Empty KITC position",
                _ => "Unknown"
            };
        }

        return id switch
        {
            0x00 => "Strong match to documented Sound > Mix > Volume (000–100)",
            0x02 => "Layer pan candidate only; all 3,168 records store 15 with metadata 00 20, so this backup has no variation to prove the control mapping",
            0x09 => "Playback Mode candidate: 3,148 records store code 0, 17 store code 1, one stores code 2, and two store code 5. Code 5 is a strong RoundRobin candidate because both assigned layers in CUSTOM DRUMS position 6 carry code 5, matching Alesis' paired-layer rule. Code 0 is the common default and a OneShot candidate. Codes 1 and 2 tentatively align with Alter and Loop in the manual's menu order. The new Lenny Kravitz export identifies code 1 on sample BigBen and code 2 on sample Verse; the Verse layer also has auxiliary byte +05 = 1, a possible Loop-related flag. This single correlation supports but does not prove code 2=Loop; code 1=Alter remains a menu-order inference",
            0x10 => "Weak Velocity Low candidate only: all 3,168 layers store 0 with metadata 00 7F. The manual range ends at 126 (not 127), so the metadata is off by one; no non-default value is present to confirm the mapping",
            0x19 => "Unresolved binary option: all 47 zero values occur in one Empty KITH template, while all 17 assigned layers have value 1. This strongly correlates with sample assignment, so an active-layer/state flag is possible. The Lenny Kravitz Loop-candidate layer also stores 1; if this is Poly/Mono, the manual's rule that Loop forces Mono is consistent with 1=Mono, but neither the field identity nor polarity is confirmed",
            0x1A => "Fade In/Out pair candidate; metadata 00 64 matches the documented 0–100 range, but all values are zero and this ID's role is unproven",
            0x1B => "Fade In/Out pair candidate; metadata 00 64 matches the documented 0–100 range, but all values are zero and this ID's role is unproven",
            0x1C => "Priority candidate: all 3,168 layers store 0 with metadata 00 02. The metadata matches the three documented Low/Medium/High choices; 0 may be Low, but no non-default value is present to confirm the mapping",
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
