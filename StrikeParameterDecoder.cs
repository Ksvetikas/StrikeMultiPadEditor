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
            if (IsKiti && Id == 0x13)
                return Value == 0
                    ? "0 (Loop; device-confirmed pad-level Play Mode)"
                    : $"{Value} (pad-level Play Mode code; mapping unverified)";
            if (IsKiti && Id == 0x09)
                return $"{Value} ({StrikeParameterDecoder.GetVelocityCurveName(Value)})";
            if (!IsKiti && Id == 0x09)
                return Value switch
                {
                    0 => "0 (OneShot candidate; common default)",
                    5 => "5 (RoundRobin; strong candidate)",
                    1 => "1 (Alter candidate; menu-order inference)",
                    2 => "2 (Loop; confirmed by Backup005 and device screenshot)",
                    _ => $"{Value} (unknown Playback Mode code)"
                };
            if (!IsKiti && Id == 0x19)
                return Value switch
                {
                    0 => "0 (Mono; complementary value inferred)",
                    1 => "1 (Poly; confirmed by Backup005 and device screenshot)",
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
        // Require a complete KITI record; otherwise a truncated record could
        // accidentally borrow parameter bytes from the following structure.
        if (data == null || kitiOffset < 0 ||
            kitiOffset > data.Length - 0x180)
            return new List<StrikeParameter>();

        return DecodeTable(data, kitiOffset + KitiParameterOffset, true);
    }

    public static List<StrikeParameter> DecodeLayerTable(byte[] data, int layerOffset)
    {
        // A layer table is meaningful only inside a complete 0x60-byte block.
        if (data == null || layerOffset < 0 ||
            layerOffset > data.Length - 0x60)
            return new List<StrikeParameter>();

        return DecodeTable(data, layerOffset + LayerParameterOffset, false);
    }

    /// <summary>
    /// Finds the value byte for a parameter in a KITI or layer table.
    /// The four-byte slot ID is checked again against the source bytes so
    /// callers cannot accidentally write through a stale decoded offset.
    /// </summary>
    public static bool TryGetValueOffset(
        byte[]? data,
        int recordOffset,
        bool isKiti,
        byte parameterId,
        out int valueOffset)
    {
        valueOffset = -1;

        int recordSize = isKiti ? 0x180 : 0x60;
        int tableOffset = isKiti ? KitiParameterOffset : LayerParameterOffset;

        if (data == null ||
            recordOffset < 0 ||
            recordOffset > data.Length - recordSize)
            return false;

        int firstSlot = recordOffset + tableOffset;
        int tableLength = ParameterSlotCount * ParameterSlotSize;

        if (firstSlot < recordOffset ||
            firstSlot > recordOffset + recordSize - tableLength)
            return false;

        int matchingValueOffset = -1;

        for (int slot = 0; slot < ParameterSlotCount; slot++)
        {
            int slotOffset = firstSlot + slot * ParameterSlotSize;
            if (data[slotOffset] != parameterId)
                continue;

            // A duplicated ID makes the target ambiguous. Refuse to write
            // rather than silently choosing the first matching slot.
            if (matchingValueOffset >= 0)
                return false;

            matchingValueOffset = slotOffset + 1;
        }

        if (matchingValueOffset < 0)
            return false;

        valueOffset = matchingValueOffset;
        return true;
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
                0x0C => "Sync Group / LED Color (unresolved candidate)",
                0x0E => "Play Beat / Stop Beat (paired candidate; order unresolved)",
                0x0F => "Stop Mode (candidate)",
                0x09 => "Curve (candidate)",
                0x10 => "Fixed Level (candidate)",
                0x11 => "Sensitivity (strong candidate)",
                0x12 => "Threshold (candidate)",
                0x13 => "Play Mode (code 0 = Loop; device-confirmed)",
                0x14 => "Control Mode (weak candidate)",
                0x15 => "Sound On/Off (candidate)",
                0x16 => "Kit FX Level (candidate)",
                0x17 => "Play Beat / Stop Beat (paired candidate; order unresolved)",
                _ => "Unidentified KITI parameter"
            };
        }

        return id switch
        {
            0x00 => "Layer volume",
            0x02 => "Layer pan (candidate)",
            0x09 => "Playback Mode (code 2 = Loop confirmed; other codes remain candidates)",
            0x10 => "Unidentified layer parameter (not the velocity-zone low byte)",
            0x19 => "Poly/Mono (value 1 = Poly confirmed; value 0 = Mono inferred)",
            0x1A => "Fade In / Fade Out (paired candidate; order unresolved)",
            0x1B => "Fade In / Fade Out (paired candidate; order unresolved)",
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
                0x0C => "Unconfirmed Sync Group / LED Color field. Backup005 stores value 0 in all 1,584 KITI records; metadata 00 10 is compatible with both Sync Group (Off + groups 1–16) and the 17 Logo/Play/Stop Color choices. The corrected factory-format scan finds no ID 0C with metadata 00 10 in 535 exact KITI records or in 24 KITH headers. It does find two ID 0C entries in the earlier factory layer-table slot at +0x8B, but those carry metadata 19 00, not the Backup005 metadata 00 10, so they cannot be identified as the same setting. This absence does not prove the setting is absent or identify an alternate encoding. Keep the field ambiguous and read-only",
                0x0E => "Play Beat / Stop Beat pair candidate based on firmware 1.3 UI labels only. The previously reported factory .kit co-variation is withdrawn pending parser validation; direct checks show that the assumed KITI +0x28 parameter layout does not expose these IDs in factory files. The Backup005 values do not establish which ID is Play versus Stop or the meanings of values. Keep unmapped and read-only",
                0x0F => "Stop Mode candidate supported by the exact firmware 1.3 UI label \"Stop Mode:\" and metadata 00 05, which is consistent with six documented choices. Backup005 has only value 0. The previously reported factory .kit values are withdrawn pending parser validation; no numeric labels are established",
                0x09 => "Curve candidate supported by the exact firmware 1.3 UI label \"Curve:\". The manual lists six curve choices; Backup005 stores only 0, consistent with the Normal default. The prior factory .kit value variation is withdrawn pending parser validation; the ID and other code mappings are not device-verified",
                0x10 => "Fixed Level candidate supported by the exact firmware 1.3 UI label \"Fixed Level:\". Backup005 stores mostly 0 with nine values of 90. The previously reported factory .kit values are withdrawn pending parser validation; the binary ID and Off/fixed-velocity interpretation remain unverified",
                0x11 => "Sensitivity candidate; metadata 01 20 is consistent throughout Backup005, but the prior factory .kit value-domain evidence is withdrawn pending parser validation. The binary ID and value range are not device-verified",
                0x12 => "Threshold candidate strengthened by the exact firmware 1.3 UI label \"Threshold:\". 1,582 records store the documented default 4; the only two zero values are CUSTOM DRUMS positions 3 and 4. Binary ID remains unverified",
                0x13 => "Pad-level Play Mode confirmed by the exact firmware 1.3 UI label and the user's device confirmation: value 0 = Loop. The prior claim that factory .kit files contain value 1 is withdrawn pending parser validation. Codes 1–7 remain unmapped; firmware resource strings do not establish numeric order",
                0x14 => "All records store 0 with metadata 00 0D. The 14-value domain is close to, but does not exactly match, the documented Control Mode choices; weak candidate only",
                0x15 => "Sound On/Off candidate strengthened by the firmware 1.3 UI label \"Sound:\". Metadata 00 01 gives two states; Backup005 stores only 0, so the ID and polarity are not device-verified",
                0x17 => "Play Beat / Stop Beat pair candidate based on firmware 1.3 UI labels only. The previously reported factory .kit co-variation is withdrawn pending parser validation; direct checks show that the assumed KITI +0x28 parameter layout does not expose these IDs in factory files. The control order and value meanings remain unknown",
                0x16 => "Kit FX Level candidate strengthened by the exact firmware 1.3 UI label \"Kit FX Level:\". 1,581 records store 40 and three store 0; metadata is 00 7F. The three exceptions include two CUSTOM DRUMS positions and one Empty KITC position; binary ID remains unverified",
                _ => "Unknown"
            };
        }

        return id switch
        {
            0x00 => "Strong match to documented Sound > Mix > Volume (000–100)",
            0x02 => "Layer Pan candidate strengthened by the manual's L15–Center–R15 range and firmware 1.3 UI label. All 3,168 layers store 15, consistent with Center. Metadata 00 20 is not yet fully interpreted and no non-default value occurs in Backup005, so retain candidate status and do not write this field",
            0x09 => "Playback Mode is supported by the exact firmware 1.3 UI label. Alesis' official Strike MultiPad FAQ lists four layer modes: OneShot, Alter, Loop, and RoundRobin, and says RoundRobin automatically sets both layers to RoundRobin. Backup005 has 3,148 records at code 0, 17 at code 1, one at code 2, and two at code 5. Code 5 remains a RoundRobin candidate because both assigned layers in CUSTOM DRUMS position 6 carry code 5, matching the official paired-layer rule. The corrected factory preset scan independently finds 53 Layer ID 09 entries with metadata 00 05: values 0 (48), 2 (1), and 4 (4). Factory code 2 corroborates the screenshot-confirmed Loop mapping; code 4 remains unmapped. No other layer-mode code is safe to write. The pad-level KITI ID 13 Loop setting is separate",
            0x10 => "Unidentified layer parameter. The firmware label \"Velocity Low:\" is better matched to byte +02 in the four-byte layer header. In the factory preset file, Layer ID 10 occurs 108 times at the same layer-table position, always value 0 with metadata 00 7F. This confirms it is a separate layer-table entry, not the velocity-zone low byte, but its meaning remains unknown",
            0x19 => "Poly/Mono mapping is screenshot-confirmed against Backup005: Layer ID 19 value 1 = Poly. The Lenny Kravitz Verse layer shows Playback Mode Loop and Poly together, proving that selecting Loop may initially set Mono but Poly can subsequently be selected. Factory preset data independently contains Layer ID 19 values 0 (13 records) and 1 (202 records), always metadata 00 01, supporting a two-state field. Value 0 = Mono remains an inferred complementary value, not directly screenshot-confirmed.",
            0x1A => "Fade In/Out pair candidate strengthened by factory preset data: Layer ID 1A occurs 269 times, with values 0 (268) and 10 (1), always metadata 00 64. This fits the documented 0–100 range and the firmware labels Fade In / Fade Out; which ID is Fade In versus Fade Out remains unresolved.",
            0x1B => "Fade In/Out pair candidate strengthened by factory preset data: Layer ID 1B occurs 320 times, with values 0 (318), 60 (1), and 100 (1), always metadata 00 64. This fits the documented 0–100 range and the firmware labels Fade In / Fade Out; which ID is Fade In versus Fade Out remains unresolved.",
            0x1C => "Priority candidate strengthened by the exact firmware 1.3 UI label Priority. Factory preset data contains Layer ID 1C 372 times, with value 0 (371) and value 2 (1), always metadata 00 02. This supports a three-choice field, but the numeric labels (including whether 0 = Low and 2 = High) remain unverified.",
            _ => "Unknown"
        };
    }

    public static string GetVelocityCurveName(byte value)
    {
        return value switch
        {
            0 => "Normal (documented default; binary code candidate)",
            1 => "Exp1 (menu-order candidate)",
            2 => "Exp2 (menu-order candidate)",
            3 => "Log1 (menu-order candidate)",
            4 => "Log2 (menu-order candidate)",
            5 => "Loud (menu-order candidate)",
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
