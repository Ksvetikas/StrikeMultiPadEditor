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
                0x0C => "Sync Group (stronger candidate; LED color alternative unresolved)",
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
                0x0C => "Unresolved: Sync Group or LED Color candidate. Backup005 stores value 0 with metadata 00 10 (17 possible codes). The manual lists Sync Group as Off plus groups 1–16, and separately lists 17 choices for Logo Color, Play Color, and Stop Color. Firmware 1.3 contains all these exact labels. The range and default value fit both interpretations; Backup005 has no non-default value to distinguish them",
                0x0E => "Play Beat / Stop Beat pair candidate strengthened by firmware 1.3 UI labels \"Play Beat:\" and \"Stop Beat:\". ID 0E and ID 17 both store 40 with metadata 00 10, consistent with a paired setting; which ID is Play versus Stop is unknown",
                0x0F => "Stop Mode candidate strengthened by the exact firmware 1.3 UI label \"Stop Mode:\". Metadata 00 05 gives six codes (0–5), consistent with the six documented choices; Backup005 has only the default value 0, so the ID/value mapping remains unverified",
                0x09 => "Curve candidate strengthened by the exact firmware 1.3 UI label \"Curve:\". The manual lists six curve choices; Backup005 stores only 0, consistent with the Normal default, but the ID and other code mappings are not device-verified",
                0x10 => "Fixed Level candidate strengthened by the exact firmware 1.3 UI label \"Fixed Level:\". 1,575 records store 0 and nine store 90; all nine nonzero records are at position 0 in the nine named non-empty KITC kits, including Lenny Kravitz position 1. The value 90 fits fixed velocity and 0 fits Off; binary ID remains unverified",
                0x11 => "Strong Sensitivity candidate: values fit the documented 01–32 range and metadata is 01 20 throughout. CUSTOM DRUMS and Lenny Kravitz preserve matching values for several shared MIDI notes (46=24, 43=16, 42=16, 50=16); MIDI note 51 differs (32 vs 16), consistent with a kit-specific override. CUSTOM DRUMS also uses 30/32 at selected positions. This cross-kit pattern is stronger evidence than range alone, though the binary ID is not device-verified",
                0x12 => "Threshold candidate strengthened by the exact firmware 1.3 UI label \"Threshold:\". 1,582 records store the documented default 4; the only two zero values are CUSTOM DRUMS positions 3 and 4. Binary ID remains unverified",
                0x13 => "Pad-level Play Mode confirmed by the exact firmware 1.3 UI label and the user's device confirmation: all pads in the Lenny Kravitz kit use Loop, and Backup005 stores KITI ID 13 value 0. Therefore code 0 = Loop is confirmed. Codes 1–7 remain unmapped; firmware resource strings indicate the available mode names but do not establish numeric order",
                0x14 => "All records store 0 with metadata 00 0D. The 14-value domain is close to, but does not exactly match, the documented Control Mode choices; weak candidate only",
                0x15 => "Sound On/Off candidate strengthened by the firmware 1.3 UI label \"Sound:\". Metadata 00 01 gives two states; Backup005 stores only 0, so the ID and polarity are not device-verified",
                0x17 => "Play Beat / Stop Beat pair candidate strengthened by firmware 1.3 UI labels. ID 0E and ID 17 both store 40 with metadata 00 10; which ID is Play versus Stop is unknown",
                0x16 => "Kit FX Level candidate strengthened by the exact firmware 1.3 UI label \"Kit FX Level:\". 1,581 records store 40 and three store 0; metadata is 00 7F. The three exceptions include two CUSTOM DRUMS positions and one Empty KITC position; binary ID remains unverified",
                _ => "Unknown"
            };
        }

        return id switch
        {
            0x00 => "Strong match to documented Sound > Mix > Volume (000–100)",
            0x02 => "Layer Pan candidate strengthened by the manual's L15–Center–R15 range and firmware 1.3 UI label. All 3,168 layers store 15, consistent with Center. Metadata 00 20 is not yet fully interpreted and no non-default value occurs in Backup005, so retain candidate status and do not write this field",
            0x09 => "Playback Mode is supported by the exact firmware 1.3 UI label. Alesis' official Strike MultiPad FAQ lists four layer modes: OneShot, Alter, Loop, and RoundRobin, and says RoundRobin automatically sets both layers to RoundRobin. Backup005 has 3,148 records at code 0, 17 at code 1, one at code 2, and two at code 5. Code 5 is a strong RoundRobin candidate because both assigned layers in CUSTOM DRUMS position 6 carry code 5, matching the official paired-layer rule. Codes 0, 1, 2, and 5 remain candidate numeric mappings; no layer-mode code is safe to write from the available evidence. The pad-level KITI ID 13 Loop setting is separate",
            0x10 => "Unidentified layer parameter. The firmware label \"Velocity Low:\" is better matched to byte +02 in the four-byte layer header, which directly precedes the high-bound byte and forms observed velocity zones. Layer parameter ID 10 is always 0 with metadata 00 7F in Backup005; do not label it Velocity Low",
            0x19 => "Poly/Mono is now the stronger candidate: firmware 1.3 contains the exact label \"Poly/Mono:\" and metadata 00 01 fits two choices. Crucially, both complete KITC dumps contain many unassigned layers with value 1 (CUSTOM DRUMS: 21; Lenny Kravitz: 28), so value 1 is not simply an assigned-layer flag. The 47 zero values in the full backup remain confined to one Empty KITH template. Lenny Kravitz Verse (Playback Mode code 2 = confirmed Loop) also stores 1; Alesis says Loop forces Mono, which is consistent with 1=Mono if code 2 is Loop. ID mapping and 0/1 polarity are not yet proven",
            0x1A => "Fade In/Out pair candidate; firmware contains exact labels \"Fade In:\" and \"Fade Out:\". Metadata 00 64 matches the documented 0–100 range, but all values are zero and this ID's role is unproven",
            0x1B => "Fade In/Out pair candidate; firmware contains exact labels \"Fade In:\" and \"Fade Out:\". metadata 00 64 matches the documented 0–100 range, but all values are zero and this ID's role is unproven",
            0x1C => "Priority candidate strengthened by the exact firmware 1.3 UI label \"Priority:\". all 3,168 layers store 0 with metadata 00 02. The metadata matches the three documented Low/Medium/High choices; 0 may be Low, but no non-default value is present to confirm the mapping",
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
