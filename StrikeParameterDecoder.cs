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
                    ? "0 (Loop; device-confirmed KITI-position Play Mode)"
                    : $"{Value} (KITI-position Play Mode code; mapping unverified)";
            if (IsKiti && Id == 0x09)
                return $"{Value} ({StrikeParameterDecoder.GetVelocityCurveName(Value)})";
            if (!IsKiti && Id == 0x09)
                return Value switch
                {
                    0 => "0 (OneShot candidate; common default)",
                    4 => "4 (RoundRobin; strong factory and user-kit evidence)",
                    1 => "1 (Alter candidate; menu-order inference)",
                    2 => "2 (Loop; confirmed by Backup005 and device screenshot)",
                    5 => "5 (unmapped Playback Mode code)",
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
                0x0C => "Sync Group (very strong candidate; firmware exposes separate Logo/Stop/Play Color controls)",
                0x0E => "LED Play Beat / Stop Beat (paired candidate; order unresolved)",
                0x0F => "LED Stop Mode (strong candidate; numeric labels unverified)",
                0x09 => "Curve (candidate)",
                0x10 => "Fixed Level (strong candidate; value labels unverified)",
                0x11 => "Sensitivity (strong candidate)",
                0x12 => "Threshold (candidate)",
                0x13 => "KITI position Play Mode (code 0 = Loop; device-confirmed)",
                0x14 => "Control Mode (strong candidate; menu-order code labels inferred)",
                0x15 => "Sound On/Off (candidate)",
                0x16 => "Kit FX Level (strong candidate; device-side confirmation pending)",
                0x17 => "LED Play Beat / Stop Beat (paired candidate; order unresolved)",
                _ => "Unidentified KITI parameter"
            };
        }

        return id switch
        {
            0x00 => "Layer volume",
            0x02 => "Layer Pan (strong candidate)",
            0x09 => "Playback Mode (code 2 = Loop confirmed; code 4 = RoundRobin strongly supported; code 5 unresolved)",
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
                0x00 => "Strong Kit Level match. The corrected factory preset contains 2,400 KITI ID 00 entries with metadata 00 64: values 50 (3), 80 (19), 90 (2,375), and 99 (3). This corroborates the documented 0–100 range and default 90.",
                0x02 => "KITI Pan candidate only: all 2,400 factory records and all 1,584 Backup005 records store 15, with factory metadata 00 1F. This is consistent with a centered value but gives no variation; do not conflate this KITI field with the independently supported Layer ID 02 Pan candidate.",
                0x08 => "Strong MIDI Note Output match: the manual documents 000–127, and the corrected factory preset contains 2,400 KITI ID 08 entries with metadata 00 7F and observed values spanning 36–127. The value is retained numerically.",
                0x0C => "Very strong Sync Group candidate. The firmware 1.3 string table contains the exact Sync Group label and separately exposes Logo Color, Stop Color, and Play Color controls, materially weakening a single LED Color interpretation. The corrected factory preset contains 2,400 KITI ID 0C entries with metadata 00 10: values 0 (2,231), 1 (163), 2 (3), and 3 (3). In Latin Loops, KITI positions 0–2 use group value 3, positions 3–5 use 2, and positions 6–8 use 1; all corresponding layer Playback Mode entries are code 2 (Loop). Synth Loops uses value 1 across positions 0–8, also with Loop playback. These grouped-position patterns further favor Sync Group. Backup005 stores only 0 in all 1,584 KITI records. The field is not device-confirmed; keep enum labels and writes disabled pending direct confirmation.",
                0x0E => "Play Beat / Stop Beat pair candidate supported by firmware labels and the manual's four beat divisions (1/2, 1/4, 1/8, 1/16). The factory preset has 2,400 entries: values 0 (560), 1 (40), and 40 (1,800). The 100 user KIT slots contain 33 distinct files (792 KITI positions): values 0 (560), 1 (40), and 40 (192). In both collections, value 40 occurs in both fields at every position in the same kits; where 40 is absent, ID 0E uses 0/1 and ID 17 is 0. This independently supports the paired-control interpretation and special/default-sentinel role of 40, but neither the ID order nor beat-division codes are known. Keep numeric and read-only.",
                0x0F => "Stop Mode candidate supported by the exact firmware 1.3 UI label and metadata 00 05, which matches the six documented choices: Off, Solid Dim, Solid Medium, Solid Bright, BPM Pulse, and BPM Pong. The corrected factory preset contains 2,400 entries with values 0 (2,173), 1 (165), 2 (42), and 3 (20). A menu-order inference would map 0–3 to the first four choices, but this is not device-confirmed; codes 4–5 are not present in this factory set. Keep numeric labels unverified.",
                0x09 => "Curve candidate supported by the exact firmware 1.3 UI label Curve. The manual lists six choices; Backup005 stores only 0, consistent with the Normal default. The corrected factory preset contains 2,400 KITI ID 09 entries with metadata 00 04: value 0 (2,272) and value 2 (128). Factory metadata differs from Backup005 metadata 00 05, and no numeric curve labels are device-verified; retain candidate status.",
                0x10 => "Fixed Level candidate supported by the exact firmware 1.3 UI label Fixed Level. The corrected factory preset contains 2,400 entries with metadata 00 7F: values 0 (2,350), 60 (1), 80 (24), and 127 (25). This fits an Off/fixed-velocity range, but the ID and value interpretation remain candidates pending device-side comparison.",
                0x11 => "Sensitivity candidate supported by the firmware 1.3 UI label. The corrected factory preset contains 2,400 entries with metadata 01 20 and values 4, 5, 8, 10, 16, 20, 22, 24, 30, and 32. The distribution is compatible with a sensitivity control, but exact range and ID mapping remain unverified.",
                0x12 => "Threshold candidate supported by the exact firmware 1.3 UI label Threshold. All 2,400 corrected factory entries store value 4 with metadata 00 20; Backup005 also overwhelmingly stores the documented default 4. The binary ID remains a candidate pending a non-default device comparison.",
                0x13 => "KITI-position Play Mode confirmed by the exact firmware 1.3 UI label and device confirmation: value 0 = Loop. The corrected factory preset contains 2,400 entries with metadata 00 07: value 0 (2,371) and value 1 (29). Code 1 and codes 2–7 remain unmapped; factory occurrence alone does not establish their labels.",
                0x14 => "Strong Control Mode candidate. The corrected factory preset contains 2,400 entries with metadata 00 0D: values 0 (2,342), 5 (1), 6 (25), 7 (25), 8 (3), and 11 (4). Codes 6 and 7 co-occur in 25 kits at KITI positions 17 and 19, with MIDI notes 57 and 126; these fit the manual menu-order entries Looper Rec and Looper Play/Stop. Values 5, 8, and 11 also fit Panic, Kit FX 1 On/Off, and MST FX On/Off by menu order. Metadata 00 0D does not directly match a simple 0–11 domain for the 12 documented choices if interpreted as an upper bound; its semantics are not established, so this discrepancy remains open. This strongly supports Control Mode and a menu-order interpretation, but is not device-confirmed; retain numeric values until a controlled comparison.",
                0x15 => "Sound On/Off candidate strengthened by the firmware 1.3 UI label \"Sound:\". Metadata 00 01 gives two states; Backup005 stores only 0, so the ID and polarity are not device-verified",
                0x17 => "Play Beat / Stop Beat pair candidate supported by firmware labels and the manual's four beat divisions (1/2, 1/4, 1/8, 1/16). The factory preset has 2,400 entries: value 0 (600) and 40 (1,800). Across 33 distinct user KIT files (792 KITI positions), ID 17 has value 0 (600) and 40 (192), with value 40 exactly aligned to ID 0E value 40. This independently supports a paired-control interpretation and the sentinel role of 40, but does not establish which ID is Play Beat versus Stop Beat or map 0/1 to beat divisions. Keep numeric and read-only.",
                0x16 => "Kit FX Level candidate strengthened by the exact firmware 1.3 UI label Kit FX Level. The corrected factory preset contains 2,400 entries with metadata 00 7F and values spanning 0–127; value 40 is dominant (1,823 entries). This strongly supports the association, while the binary ID remains a candidate pending device-side comparison.",
                _ => "Unknown"
            };
        }

        return id switch
        {
            0x00 => "Strong match to documented Sound > Mix > Volume (0–100). The corrected factory preset scan finds 4,800 layer entries with ID 00 / metadata 00 64; values span 0–100, with 90 in 4,432 entries.",
            0x02 => "Strong Layer Pan candidate: the manual documents L15–Center–R15, and the corrected factory preset scan finds 4,800 layer entries with ID 02 / metadata 00 20. Values span 0–30, with 15 in 4,634 entries; Backup005 also stores 15 in all 3,168 layers. This matches the documented pan scale, but no write support is enabled pending a controlled device-side comparison.",
            0x09 => "Playback Mode is supported by the exact firmware 1.3 UI label. Alesis' official Strike MultiPad FAQ lists OneShot, Alter, Loop, and RoundRobin, and says RoundRobin automatically sets both layers to RoundRobin. Backup005 has 3,148 records at code 0, 17 at code 1, one at code 2, and two at code 5. The corrected factory preset contains 4,800 layer entries with ID 09 / metadata 00 05: values 0 (4,204), 2 (122), and 4 (474). Of the 474 code-4 entries, 452 are assigned layers forming exactly 226 two-layer positions; every one of those 226 positions has code 4 on both assigned layers. The remaining 22 code-4 entries are unassigned template layers. Independently, the 33 distinct user KIT files contain another 452 assigned code-4 layers forming exactly 226 paired positions, with both assigned layers at code 4 in every pair, plus 22 unassigned code-4 templates and no single assigned code-4 positions. This exact structural repeat across factory and user kits makes code 4 a very strong RoundRobin candidate, but it remains unconfirmed and read-only. Code 5 appears only in the two paired assigned layers in Backup005 and is absent from both factory and user KIT files; keep it explicitly unmapped. Code 0 remains the OneShot candidate, code 1 the Alter candidate, and code 2 is screenshot-confirmed Loop. The KITI ID 13 Loop setting is separate.",
            0x10 => "Unidentified layer parameter. The firmware label Velocity Low is matched to byte +02 in the four-byte layer header. The corrected factory preset contains 4,800 Layer ID 10 entries, all value 0 with metadata 00 7F. This confirms a separate layer-table entry, not the velocity-zone low byte; its meaning remains unknown.",
            0x19 => "Poly/Mono mapping is screenshot-confirmed against Backup005: Layer ID 19 value 1 = Poly. The Lenny Kravitz Verse layer shows Playback Mode Loop and Poly together, proving Poly can be selected after Loop. The corrected factory preset contains 4,800 Layer ID 19 entries with metadata 00 01: value 0 (416) and value 1 (4,384), supporting a two-state field. Value 0 = Mono remains an inferred complementary value, not directly screenshot-confirmed.",
            0x1A => "Fade In/Out pair candidate supported by factory and user KIT data. Factory values: 0 (4,778), 10 (22). Across 33 distinct user KIT files (1,584 layer entries): 0 (1,562), 10 (22). The matching nonzero count supports a real 0–100 control, but ID-to-label order remains unresolved.",
            0x1B => "Fade In/Out pair candidate supported by factory and user KIT data. Factory values: 0 (4,770), 60 (20), 100 (10). Across 33 distinct user KIT files (1,584 layer entries): 0 (1,554), 60 (20), 100 (10). Matching nonzero counts support a real 0–100 control, but ID-to-label order remains unresolved.",
            0x1C => "Priority candidate supported by the exact firmware 1.3 UI label and independent factory/user KIT data. Factory values: 0 (4,792), 2 (8). Across 33 distinct user KIT files (1,584 layer entries): 0 (1,576), 2 (8). The repeated rare code supports the field candidate, but the three numeric labels remain unverified.",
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
