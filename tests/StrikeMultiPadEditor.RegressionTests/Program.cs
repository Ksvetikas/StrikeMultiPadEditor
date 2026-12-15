using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using StrikeMultiPadEditor;

static class RegressionTests
{
    private static int _passed;

    static int Main()
    {
        Run("parameter table decoding and metadata retention", ParameterTableDecoding);
        Run("confirmed layer mode display labels", ConfirmedLayerModeDisplayLabels);
        Run("KITI Sync Group remains an unconfirmed candidate", KitiSyncGroupCandidate);
        Run("factory preset layer evidence retains candidate confidence", FactoryPresetLayerEvidenceConfidence);
        Run("factory preset aligned KITH/KITI and layer tables", FactoryPresetAlignedEvidence);
        Run("record-bounded parameter table decoding", RecordBoundedParameterTableDecoding);
        Run("safe parameter value offset resolution", ParameterValueOffsetResolution);
        Run("atomic layer editing and byte preservation", AtomicLayerEditing);
        Run("confirmed Loop write and playback-slot guards", ConfirmedLoopPlaybackEditing);
        Run("candidate layer header decoding", CandidateLayerHeaderDecoding);
        Run("backup KITC extraction and trailing-byte retention", BackupKitExtraction);
        Run("backup signature validation", BackupSignatureValidation);

        Console.WriteLine($"Passed {_passed} binary regression checks.");
        return 0;
    }

    private static void Run(string name, Action test)
    {
        test();
        _passed++;
        Console.WriteLine($"PASS: {name}");
    }

    private static void ParameterTableDecoding()
    {
        byte[] data = new byte[0x180];
        Array.Fill(data, (byte)0xFF, 0x08, 22 * 4);
        data[0x08] = 0x09;
        data[0x09] = 0x02;
        data[0x0A] = 0x12;
        data[0x0B] = 0x34;
        data[0x0C] = 0x00;
        data[0x0D] = 0x55;
        data[0x0E] = 0x66;
        data[0x0F] = 0x77;

        var decoded = StrikeParameterDecoder.DecodeLayerTable(data, 0);
        Assert(decoded.Count == 2, "Expected two populated slots.");
        Assert(decoded[0].Id == 0x09 && decoded[0].Value == 0x02,
            "Playback parameter ID/value mismatch.");
        Assert(decoded[0].Metadata1 == 0x12 && decoded[0].Metadata2 == 0x34,
            "Playback metadata was not retained.");
        Assert(decoded[0].RelativeOffset == 0x08,
            "Layer parameter relative offset mismatch.");
        Assert(decoded[1].RawHex == "00 55 66 77",
            "Second slot raw bytes mismatch.");
    }

    private static void ConfirmedLayerModeDisplayLabels()
    {
        Assert(StrikeParameterDecoder.GetMeaning(0x09, false).Contains("code 2 = Loop confirmed"), "Layer Playback Mode should report the confirmed Loop mapping.");
        Assert(StrikeParameterDecoder.GetMeaning(0x19, false).Contains("value 1 = Poly confirmed"), "Layer Poly/Mono should report the confirmed Poly mapping.");
        var loop = new StrikeParameter { Id = 0x09, Value = 2, IsKiti = false };
        var poly = new StrikeParameter { Id = 0x19, Value = 1, IsKiti = false };
        var mono = new StrikeParameter { Id = 0x19, Value = 0, IsKiti = false };
        var roundRobin = new StrikeParameter { Id = 0x09, Value = 4, IsKiti = false };
        var unknownPlayback = new StrikeParameter { Id = 0x09, Value = 5, IsKiti = false };
        Assert(loop.DisplayValue.Contains("Loop; confirmed"), "Layer Playback Mode code 2 should display confirmed Loop.");
        Assert(roundRobin.DisplayValue.Contains("RoundRobin; strong factory and user-kit evidence"), "Layer Playback Mode code 4 should display the strong RoundRobin candidate.");
        Assert(unknownPlayback.DisplayValue.Contains("unmapped Playback Mode code"), "Layer Playback Mode code 5 must remain unmapped.");
        Assert(poly.DisplayValue.Contains("Poly; confirmed"), "Layer Poly/Mono value 1 should display confirmed Poly.");
        Assert(StrikeParameterDecoder.GetMeaning(0x19, false).Contains("value 0 = Mono inferred"), "Layer Poly/Mono value 0 must remain explicitly inferred.");
        Assert(mono.DisplayValue.Contains("Mono; complementary value inferred"), "Layer Poly/Mono value 0 must remain explicitly inferred.");
        var padLoop = new StrikeParameter { Id = 0x13, Value = 0, IsKiti = true };
        Assert(padLoop.DisplayValue.Contains("Loop; device-confirmed KITI-position Play Mode"), "KITI Play Mode value 0 should display confirmed KITI-position Loop.");
        var unknownPadMode = new StrikeParameter { Id = 0x13, Value = 1, IsKiti = true };
        Assert(unknownPadMode.DisplayValue.Contains("mapping unverified"), "Unverified KITI Play Mode codes must not be assigned a guessed mode.");
        Assert(!unknownPadMode.DisplayValue.Contains("Loop;"), "Only device-confirmed KITI Play Mode code 0 should be labelled Loop.");
        var padModeTwo = new StrikeParameter { Id = 0x13, Value = 2, IsKiti = true };
        Assert(padModeTwo.DisplayValue.Contains("mapping unverified"), "KITI Play Mode code 2 must remain unmapped even though layer Playback Mode code 2 is confirmed Loop.");

        // Pad response controls are useful to show, but their binary mappings
        // are not device-confirmed. Protect the UI from silently upgrading
        // these candidates to confirmed labels.
        Assert(StrikeParameterDecoder.GetMeaning(0x09, true).Contains("candidate"),
            "KITI Curve must remain a candidate mapping.");
        Assert(StrikeParameterDecoder.GetMeaning(0x10, true).Contains("candidate"),
            "KITI Fixed Level must remain a candidate mapping.");
        Assert(StrikeParameterDecoder.GetMeaning(0x11, true).Contains("candidate"),
            "KITI Sensitivity must remain a candidate mapping.");
        Assert(StrikeParameterDecoder.GetMeaning(0x12, true).Contains("candidate"),
            "KITI Threshold must remain a candidate mapping.");
        var normalCurve = new StrikeParameter { Id = 0x09, Value = 0, IsKiti = true };
        Assert(normalCurve.DisplayValue.Contains("documented default; binary code candidate"),
            "Curve code 0 may show the documented Normal default but must retain candidate status.");
        var expCurve = new StrikeParameter { Id = 0x09, Value = 1, IsKiti = true };
        Assert(expCurve.DisplayValue.Contains("menu-order candidate"),
            "Non-default curve codes must remain menu-order candidates.");
    }

    private static void KitiSyncGroupCandidate()
    {
        string meaning = StrikeParameterDecoder.GetMeaning(0x0C, true);
        Assert(meaning.Contains("Sync Group") && meaning.Contains("candidate"),
            "KITI ID 0C should be presented as a Sync Group candidate.");
        var groupOne = new StrikeParameter { Id = 0x0C, Value = 1, IsKiti = true };
        Assert(groupOne.DisplayValue == "1",
            "KITI ID 0C values must remain numeric until the enum is confirmed.");
    }

    private static void FactoryPresetLayerEvidenceConfidence()
    {
        string volumeConfidence = DecodeParameterForConfidence(0x00, 90, false).Confidence;
        Assert(volumeConfidence.Contains("4,800 layer entries") && volumeConfidence.Contains("4,432 entries"),
            "Factory layer data must support the 0-100 Layer Volume mapping.");

        string panConfidence = DecodeParameterForConfidence(0x02, 15, false).Confidence;
        Assert(panConfidence.Contains("4,800 layer entries") && panConfidence.Contains("0–30") && panConfidence.Contains("4,634 entries"),
            "Factory layer data must support the L15-Center-R15 Pan scale without enabling writes.");
        Assert(StrikeParameterDecoder.GetMeaning(0x02, false).Contains("strong candidate"),
            "Layer Pan must retain candidate status until device-side confirmation.");

        string playbackConfidence = DecodeParameterForConfidence(0x09, 2, false).Confidence;
        Assert(playbackConfidence.Contains("4,800 layer entries") &&
               playbackConfidence.Contains("code 2 is screenshot-confirmed Loop") &&
               playbackConfidence.Contains("exactly 226 two-layer positions") &&
               playbackConfidence.Contains("33 distinct user KIT files contain another 452 assigned code-4 layers") &&
               playbackConfidence.Contains("no single assigned code-4 positions") &&
               playbackConfidence.Contains("Code 5 appears only in the two paired assigned layers") &&
               playbackConfidence.Contains("keep it explicitly unmapped"),
            "Factory playback data must corroborate Loop without guessing the other enum codes.");

        string syncGroupConfidence = DecodeParameterForConfidence(0x0C, 0, true).Confidence;
        Assert(syncGroupConfidence.Contains("2,400 KITI ID 0C entries") &&
               syncGroupConfidence.Contains("Latin Loops") &&
               syncGroupConfidence.Contains("Synth Loops") &&
               syncGroupConfidence.Contains("writes disabled"),
            "KITI ID 0C must remain ambiguous and read-only after the factory-format cross-check.");

        string kitLevelConfidence = DecodeParameterForConfidence(0x00, 90, true).Confidence;
        Assert(kitLevelConfidence.Contains("2,400 KITI ID 00 entries") &&
               kitLevelConfidence.Contains("2,375") &&
               kitLevelConfidence.Contains("default 90"),
            "Factory Kit Level values must corroborate the documented range and default.");

        string midiNoteConfidence = DecodeParameterForConfidence(0x08, 60, true).Confidence;
        Assert(midiNoteConfidence.Contains("2,400 KITI ID 08 entries") &&
               midiNoteConfidence.Contains("36–127"),
            "Factory MIDI Note Output values must corroborate the documented field.");

        string curveConfidence = DecodeParameterForConfidence(0x09, 2, true).Confidence;
        Assert(curveConfidence.Contains("2,400 KITI ID 09 entries") &&
               curveConfidence.Contains("metadata differs"),
            "Factory Curve values must not be assigned menu labels or merged with Backup005 metadata.");

        string fixedLevelConfidence = DecodeParameterForConfidence(0x10, 80, true).Confidence;
        Assert(fixedLevelConfidence.Contains("2,400 entries") &&
               fixedLevelConfidence.Contains("127 (25)") &&
               fixedLevelConfidence.Contains("remain candidates"),
            "Factory Fixed Level values must strengthen the candidate without confirming the mapping.");

        string sensitivityConfidence = DecodeParameterForConfidence(0x11, 16, true).Confidence;
        Assert(sensitivityConfidence.Contains("metadata 01 20") &&
               sensitivityConfidence.Contains("exact range and ID mapping remain unverified"),
            "Factory Sensitivity values must retain candidate status.");

        string beatConfidence = DecodeParameterForConfidence(0x0E, 0, true).Confidence;
        Assert(beatConfidence.Contains("values 0 (560), 1 (40), and 40 (1,800)") &&
               beatConfidence.Contains("33 distinct files (792 KITI positions)") &&
               beatConfidence.Contains("neither the ID order nor beat-division codes are known"),
            "Factory Play Beat / Stop Beat candidates must remain unordered and unmapped.");

        string stopModeConfidence = DecodeParameterForConfidence(0x0F, 1, true).Confidence;
        Assert(stopModeConfidence.Contains("six documented choices") &&
               stopModeConfidence.Contains("menu-order inference") &&
               stopModeConfidence.Contains("not device-confirmed"),
            "Factory Stop Mode codes must remain menu-order candidates, not confirmed labels.");

        string controlModeConfidence = DecodeParameterForConfidence(0x14, 6, true).Confidence;
        Assert(controlModeConfidence.Contains("2,400 entries") &&
               controlModeConfidence.Contains("KITI positions 17 and 19") &&
               controlModeConfidence.Contains("Looper Rec and Looper Play/Stop") &&
               controlModeConfidence.Contains("not device-confirmed"),
            "Factory Control Mode patterns must support menu-order candidates without confirming the enum.");

        string padModeConfidence = DecodeParameterForConfidence(0x13, 0, true).Confidence;
        Assert(padModeConfidence.Contains("value 0 (2,371)") &&
               padModeConfidence.Contains("Code 1 and codes 2–7 remain unmapped"),
            "Factory pad Play Mode value 1 must not receive a guessed label.");

        string kitFxConfidence = DecodeParameterForConfidence(0x16, 40, true).Confidence;
        Assert(kitFxConfidence.Contains("value 40 is dominant (1,823 entries)") &&
               kitFxConfidence.Contains("remains a candidate"),
            "Factory Kit FX Level values must strengthen but not confirm the ID.");

        Assert(StrikeParameterDecoder.GetMeaning(0x02, true).Contains("candidate"),
            "KITI ID 02 must remain distinct from the Layer ID 02 Pan candidate.");

        string polyConfidence = DecodeParameterForConfidence(0x19, 1, false).Confidence;
        Assert(polyConfidence.Contains("4,384") &&
               polyConfidence.Contains("Mono remains an inferred"),
            "Factory evidence must corroborate Poly/Mono without upgrading Mono to confirmed.");

        string fadeMeaning = StrikeParameterDecoder.GetMeaning(0x1A, false);
        Assert(fadeMeaning.Contains("paired candidate") &&
               fadeMeaning.Contains("order unresolved"),
            "Fade In/Out labels must retain their unresolved order.");

        string fadeConfidence = DecodeParameterForConfidence(0x1B, 60, false).Confidence;
        Assert(fadeConfidence.Contains("Factory values: 0 (4,770), 60 (20), 100 (10)") &&
               fadeConfidence.Contains("ID-to-label order remains unresolved"),
            "Factory fade values must strengthen the pair without assigning field order.");

        string priorityConfidence = DecodeParameterForConfidence(0x1C, 2, false).Confidence;
        Assert(priorityConfidence.Contains("values 0 (4,792), 2 (8)") &&
               priorityConfidence.Contains("remain unverified"),
            "Priority value 2 must remain unmapped despite its factory occurrence.");
    }

    private static void FactoryPresetAlignedEvidence()
    {
        string relativePath = Path.Combine(
            "resources",
            "alesis strike multipad back up sd(no wav files)",
            "BACKUP",
            "KIT",
            "STRIKE_PRESET_KIT.fac");

        string? root = Directory.GetCurrentDirectory();
        string? factoryPath = null;
        while (root != null)
        {
            string candidate = Path.Combine(root, relativePath);
            if (File.Exists(candidate))
            {
                factoryPath = candidate;
                break;
            }

            root = Directory.GetParent(root)?.FullName;
        }

        Assert(factoryPath != null,
            "The committed factory preset reference file must be available to regression tests.");

        byte[] data = File.ReadAllBytes(factoryPath!);
        Assert(data.Length == 992_288,
            "Factory preset file length changed; review the structural parser before updating evidence.");

        var kithOffsets = new List<int>();
        for (int offset = 0; offset <= data.Length - 4; offset++)
        {
            if (data[offset] == (byte)'K' &&
                data[offset + 1] == (byte)'I' &&
                data[offset + 2] == (byte)'T' &&
                data[offset + 3] == (byte)'H')
            {
                kithOffsets.Add(offset);
            }
        }

        Assert(kithOffsets.Count == 100,
            "Expected 100 factory KITH blocks.");
        for (int i = 0; i < kithOffsets.Count; i++)
        {
            Assert(kithOffsets[i] == kithOffsets[0] + i * 0x2660,
                $"Factory KITH block {i} is not at the expected fixed stride.");
            Assert(data[kithOffsets[i] + 4] == 0x02 &&
                   data[kithOffsets[i] + 5] == 0x60,
                $"Factory KITH block {i} has an unexpected header signature.");
        }

        var syncGroupValues = new Dictionary<byte, int>();
        var controlModeValues = new Dictionary<byte, int>();
        var layerPanValues = new Dictionary<byte, int>();
        var layerPlaybackValues = new Dictionary<byte, int>();
        int kitiCount = 0;
        int layerCount = 0;
        int code4AssignedLayers = 0;
        int code4UnassignedLayers = 0;
        int code4PairedAssignedPositions = 0;
        int beatSentinelKits = 0;
        int configuredBeatKits = 0;
        int controlLooperRecPositions = 0;
        int controlLooperPlayStopPositions = 0;
        int pairedControlKits = 0;

        static void CountValue(Dictionary<byte, int> counts, byte value)
        {
            counts[value] = counts.GetValueOrDefault(value) + 1;
        }

        for (int kit = 0; kit < kithOffsets.Count; kit++)
        {
            int kithOffset = kithOffsets[kit];
            int beatSentinelRecords = 0;
            int configuredBeatRecords = 0;
            bool hasLooperRec = false;
            bool hasLooperPlayStop = false;
            for (int position = 0; position < 24; position++)
            {
                int kitiOffset = kithOffset + 0x260 + position * 0x180;
                Assert(data[kitiOffset] == (byte)'K' &&
                       data[kitiOffset + 1] == (byte)'I' &&
                       data[kitiOffset + 2] == (byte)'T' &&
                       data[kitiOffset + 3] == (byte)'I' &&
                       data[kitiOffset + 4] == 0x01 &&
                       data[kitiOffset + 5] == 0x80 &&
                       data[kitiOffset + 6] == 0x00 &&
                       data[kitiOffset + 7] == 0x00,
                    $"Factory KITI record {kit}:{position} has an unexpected signature.");

                List<StrikeParameter> padParameters =
                    StrikeParameterDecoder.DecodeKitiTable(data, kitiOffset);
                StrikeParameter syncGroup = padParameters.Single(x => x.Id == 0x0C);
                StrikeParameter controlMode = padParameters.Single(x => x.Id == 0x14);
                StrikeParameter midiNote = padParameters.Single(x => x.Id == 0x08);
                StrikeParameter playBeat = padParameters.Single(x => x.Id == 0x0E);
                StrikeParameter stopBeat = padParameters.Single(x => x.Id == 0x17);

                if (playBeat.Value == 40 && stopBeat.Value == 40)
                    beatSentinelRecords++;
                else if (playBeat.Value <= 1 && stopBeat.Value == 0)
                    configuredBeatRecords++;

                Assert(syncGroup.Metadata1 == 0x00 && syncGroup.Metadata2 == 0x10,
                    "Factory KITI ID 0C metadata changed.");
                Assert(controlMode.Metadata1 == 0x00 && controlMode.Metadata2 == 0x0D,
                    "Factory KITI ID 14 metadata changed.");
                Assert(playBeat.Metadata1 == 0x00 && playBeat.Metadata2 == 0x10 &&
                       stopBeat.Metadata1 == 0x00 && stopBeat.Metadata2 == 0x10,
                    "Factory LED beat-field metadata changed.");

                CountValue(syncGroupValues, syncGroup.Value);
                CountValue(controlModeValues, controlMode.Value);

                if (position == 17 && controlMode.Value == 6 && midiNote.Value == 57)
                {
                    hasLooperRec = true;
                    controlLooperRecPositions++;
                }
                if (position == 19 && controlMode.Value == 7 && midiNote.Value == 126)
                {
                    hasLooperPlayStop = true;
                    controlLooperPlayStopPositions++;
                }

                kitiCount++;

                byte[] positionPlaybackModes = new byte[2];
                bool[] positionLayerAssigned = new bool[2];
                int layerIndex = 0;
                foreach (int layerRelativeOffset in new[] { 0x80, 0xE0 })
                {
                    List<StrikeParameter> layerParameters =
                        StrikeParameterDecoder.DecodeLayerTable(
                            data, kitiOffset + layerRelativeOffset);
                    StrikeParameter pan = layerParameters.Single(x => x.Id == 0x02);
                    StrikeParameter playback = layerParameters.Single(x => x.Id == 0x09);

                    Assert(pan.Metadata1 == 0x00 && pan.Metadata2 == 0x20,
                        "Factory Layer ID 02 metadata changed.");
                    Assert(playback.Metadata1 == 0x00 && playback.Metadata2 == 0x05,
                        "Factory Layer ID 09 metadata changed.");

                    CountValue(layerPanValues, pan.Value);
                    CountValue(layerPlaybackValues, playback.Value);
                    int layerOffset = kitiOffset + layerRelativeOffset;
                    positionLayerAssigned[layerIndex] =
                        !(data[layerOffset] == 0xFF && data[layerOffset + 1] == 0xFF);
                    positionPlaybackModes[layerIndex] = playback.Value;
                    if (playback.Value == 4)
                    {
                        if (positionLayerAssigned[layerIndex])
                            code4AssignedLayers++;
                        else
                            code4UnassignedLayers++;
                    }
                    layerIndex++;
                    layerCount++;
                }

                if (positionLayerAssigned[0] && positionLayerAssigned[1] &&
                    positionPlaybackModes[0] == 4 && positionPlaybackModes[1] == 4)
                    code4PairedAssignedPositions++;
            }

            if (hasLooperRec && hasLooperPlayStop)
                pairedControlKits++;

            if (beatSentinelRecords == 24)
                beatSentinelKits++;
            else if (configuredBeatRecords == 24)
                configuredBeatKits++;
            else
                Assert(false, $"Factory KITH block {kit} has an unexpected Play Beat / Stop Beat pattern.");
        }

        Assert(beatSentinelKits == 75 && configuredBeatKits == 25,
            "Factory beat-field sentinel pattern changed.");
        Assert(controlLooperRecPositions == 25 &&
               controlLooperPlayStopPositions == 25 &&
               pairedControlKits == 25,
            "Factory Control Mode Looper Rec / Looper Play-Stop pair changed.");
        Assert(kitiCount == 2_400 && layerCount == 4_800,
            "Factory KITI and dual-layer table totals changed.");

        Assert(syncGroupValues.GetValueOrDefault((byte)0) == 2_231 &&
               syncGroupValues.GetValueOrDefault((byte)1) == 163 &&
               syncGroupValues.GetValueOrDefault((byte)2) == 3 &&
               syncGroupValues.GetValueOrDefault((byte)3) == 3,
            "Factory KITI ID 0C value distribution changed.");

        Assert(controlModeValues.GetValueOrDefault((byte)0) == 2_342 &&
               controlModeValues.GetValueOrDefault((byte)5) == 1 &&
               controlModeValues.GetValueOrDefault((byte)6) == 25 &&
               controlModeValues.GetValueOrDefault((byte)7) == 25 &&
               controlModeValues.GetValueOrDefault((byte)8) == 3 &&
               controlModeValues.GetValueOrDefault((byte)11) == 4,
            "Factory KITI ID 14 value distribution changed.");

        Assert(layerPanValues.GetValueOrDefault((byte)15) == 4_634 &&
               layerPanValues.Keys.Min() == 0 &&
               layerPanValues.Keys.Max() == 30,
            "Factory Layer ID 02 pan domain changed.");

        Assert(layerPlaybackValues.GetValueOrDefault((byte)0) == 4_204 &&
               layerPlaybackValues.GetValueOrDefault((byte)2) == 122 &&
               layerPlaybackValues.GetValueOrDefault((byte)4) == 474,
            "Factory Layer ID 09 playback distribution changed.");
        Assert(code4AssignedLayers == 452 &&
               code4UnassignedLayers == 22 &&
               code4PairedAssignedPositions == 226,
            "Factory RoundRobin candidate must remain paired across all assigned code-4 positions.");
    }

    private static void RecordBoundedParameterTableDecoding()
    {
        // Although the KITI parameter table itself would fit in this buffer,
        // the containing 0x180-byte record is incomplete and must be rejected.
        byte[] truncatedKiti = new byte[0x100];
        Array.Fill(truncatedKiti, (byte)0xFF, 0x28, 22 * 4);
        truncatedKiti[0x28] = 0x00;
        truncatedKiti[0x29] = 0x5A;
        Assert(StrikeParameterDecoder.DecodeKitiTable(truncatedKiti, 0).Count == 0,
            "A truncated KITI record must not be decoded.");

        // Likewise, reject a layer block that is shorter than 0x60 bytes,
        // even if its available bytes contain a plausible parameter table.
        byte[] truncatedLayer = new byte[0x5F];
        Array.Fill(truncatedLayer, (byte)0xFF, 0x08, truncatedLayer.Length - 0x08);
        truncatedLayer[0x08] = 0x00;
        truncatedLayer[0x09] = 0x64;
        Assert(StrikeParameterDecoder.DecodeLayerTable(truncatedLayer, 0).Count == 0,
            "A truncated layer block must not be decoded.");

        Assert(StrikeParameterDecoder.DecodeKitiTable(new byte[0x180], -1).Count == 0,
            "A negative KITI offset must be rejected.");
        Assert(StrikeParameterDecoder.DecodeLayerTable(new byte[0x60], 1).Count == 0,
            "An out-of-bounds layer offset must be rejected.");
    }

    private static void ParameterValueOffsetResolution()
    {
        byte[] data = new byte[0x180];
        Array.Fill(data, (byte)0xFF, 0x08, 22 * 4);
        data[0x08] = 0x09;
        data[0x09] = 0x02;
        data[0x0A] = 0xA5;
        data[0x0B] = 0x5A;

        Assert(StrikeParameterDecoder.TryGetValueOffset(
            data, 0, false, 0x09, out int valueOffset),
            "Expected to resolve layer parameter ID 09.");
        Assert(valueOffset == 0x09, "Wrong parameter value offset.");

        byte[] before = (byte[])data.Clone();
        data[valueOffset] = 0x03;
        for (int i = 0; i < data.Length; i++)
            if (i != valueOffset)
                Assert(data[i] == before[i], $"Unexpected byte change at 0x{i:X}.");

        Assert(data[0x0A] == 0xA5 && data[0x0B] == 0x5A,
            "Parameter metadata bytes changed.");

        Assert(!StrikeParameterDecoder.TryGetValueOffset(
            data, 0, false, 0x7E, out _),
            "Unknown parameter ID must not resolve.");
        Assert(!StrikeParameterDecoder.TryGetValueOffset(
            data, data.Length - 0x20, false, 0x09, out _),
            "Truncated layer record must not resolve.");

        // Duplicate parameter IDs are ambiguous and must not silently
        // resolve to whichever slot happens to appear first.
        data[0x0C] = 0x09;
        data[0x0D] = 0x44;
        Assert(!StrikeParameterDecoder.TryGetValueOffset(
            data, 0, false, 0x09, out _),
            "Duplicate parameter IDs must be rejected as ambiguous.");

        byte[] kiti = new byte[0x180];
        Array.Fill(kiti, (byte)0xFF, 0x28, 22 * 4);
        kiti[0x28] = 0x13;
        kiti[0x29] = 0x00;
        Assert(StrikeParameterDecoder.TryGetValueOffset(
            kiti, 0, true, 0x13, out int kitiValueOffset) &&
            kitiValueOffset == 0x29,
            "KITI parameter offset resolution failed.");
    }

    private static void AtomicLayerEditing()
    {
        const int layerOffset = 0x80;
        byte[] data = new byte[0x180];
        Array.Fill(data, (byte)0xFF, layerOffset + 0x08, 22 * 4);

        // Volume and playback slots with non-default metadata.
        data[layerOffset + 0x08] = 0x00;
        data[layerOffset + 0x09] = 50;
        data[layerOffset + 0x0A] = 0xA1;
        data[layerOffset + 0x0B] = 0xB2;
        data[layerOffset + 0x0C] = 0x09;
        data[layerOffset + 0x0D] = 0x01;
        data[layerOffset + 0x0E] = 0xC3;
        data[layerOffset + 0x0F] = 0xD4;

        byte[] before = (byte[])data.Clone();
        Assert(LayerEditWriter.TryApply(
            data, layerOffset, 12, 110, 0x1234, 75, out string error),
            $"A valid layer edit should succeed: {error}");

        Assert(data[layerOffset] == 0x12 && data[layerOffset + 1] == 0x34,
            "Sample reference must be written big-endian.");
        Assert(data[layerOffset + 2] == 12 && data[layerOffset + 3] == 110,
            "Velocity boundaries were not written.");
        Assert(data[layerOffset + 0x09] == 75,
            "Layer volume was not updated.");
        Assert(data[layerOffset + 0x0D] == before[layerOffset + 0x0D],
            "Unverified playback-mode value must be preserved.");

        int[] allowedOffsets =
        {
            layerOffset, layerOffset + 1, layerOffset + 2, layerOffset + 3,
            layerOffset + 0x09
        };
        for (int i = 0; i < data.Length; i++)
            if (!allowedOffsets.Contains(i))
                Assert(data[i] == before[i],
                    $"Unexpected byte changed at 0x{i:X}.");

        Assert(data[layerOffset + 0x0A] == 0xA1 &&
               data[layerOffset + 0x0B] == 0xB2 &&
               data[layerOffset + 0x0E] == 0xC3 &&
               data[layerOffset + 0x0F] == 0xD4,
            "Parameter metadata must remain unchanged.");

        // Invalid velocity must reject the whole operation without
        // changing any of the layer bytes.
        byte[] invalidBefore = (byte[])data.Clone();
        Assert(!LayerEditWriter.TryApply(
            data, layerOffset, 90, 20, null, null, out _),
            "An invalid velocity range must be rejected.");
        Assert(data.SequenceEqual(invalidBefore),
            "Invalid velocity input must leave kit data unchanged.");
    }

    private static void ConfirmedLoopPlaybackEditing()
    {
        const int layerOffset = 0x80;
        byte[] data = new byte[0x180];
        Array.Fill(data, (byte)0xFF, layerOffset + 0x08, 22 * 4);

        data[layerOffset] = 0x12;
        data[layerOffset + 1] = 0x34;
        data[layerOffset + 2] = 12;
        data[layerOffset + 3] = 111;
        data[layerOffset + 0x08] = 0x09;
        data[layerOffset + 0x09] = 0x01;
        data[layerOffset + 0x0A] = 0xC3;
        data[layerOffset + 0x0B] = 0xD4;

        byte[] before = (byte[])data.Clone();
        Assert(LayerEditWriter.TryApply(
            data, layerOffset, 12, 111, null, null, out string error,
            layerPlaybackMode: 2),
            $"The confirmed Loop write should succeed: {error}");
        Assert(data[layerOffset + 0x09] == 2,
            "Playback Mode value byte should be changed to confirmed Loop code 2.");
        Assert(data[layerOffset + 0x08] == 0x09 &&
               data[layerOffset + 0x0A] == 0xC3 &&
               data[layerOffset + 0x0B] == 0xD4,
            "Playback parameter ID and metadata must be preserved.");

        for (int i = 0; i < data.Length; i++)
            if (i != layerOffset + 0x09)
                Assert(data[i] == before[i],
                    $"Loop write changed unrelated byte at 0x{i:X}.");

        // Missing and duplicate Playback Mode IDs must reject the entire edit.
        byte[] missing = new byte[0x180];
        Array.Fill(missing, (byte)0xFF, layerOffset + 0x08, 22 * 4);
        byte[] missingBefore = (byte[])missing.Clone();
        Assert(!LayerEditWriter.TryApply(
            missing, layerOffset, 12, 111, null, null, out _,
            layerPlaybackMode: 2),
            "A missing Playback Mode slot must be rejected.");
        Assert(missing.SequenceEqual(missingBefore),
            "A missing Playback Mode slot must not partially edit the layer.");

        byte[] duplicate = new byte[0x180];
        Array.Fill(duplicate, (byte)0xFF, layerOffset + 0x08, 22 * 4);
        duplicate[layerOffset + 0x08] = 0x09;
        duplicate[layerOffset + 0x09] = 1;
        duplicate[layerOffset + 0x0C] = 0x09;
        duplicate[layerOffset + 0x0D] = 1;
        byte[] duplicateBefore = (byte[])duplicate.Clone();
        Assert(!LayerEditWriter.TryApply(
            duplicate, layerOffset, 12, 111, null, null, out _,
            layerPlaybackMode: 2),
            "Duplicate Playback Mode slots must be rejected as ambiguous.");
        Assert(duplicate.SequenceEqual(duplicateBefore),
            "A duplicate Playback Mode slot must not partially edit the layer.");

        byte[] unsupported = (byte[])before.Clone();
        Assert(!LayerEditWriter.TryApply(
            unsupported, layerOffset, 12, 111, null, null, out _,
            layerPlaybackMode: 4),
            "Unconfirmed RoundRobin candidate code 4 must not be writable.");
        Assert(unsupported.SequenceEqual(before),
            "An unsupported Playback Mode code must not change kit data.");

        Assert(!LayerEditWriter.TryApply(
            data, data.Length - 0x5F, 12, 111, null, null, out _,
            layerPlaybackMode: 2),
            "An incomplete layer block must be rejected.");
    }

    private static void CandidateLayerHeaderDecoding()
    {
        byte[] data = new byte[0x180];
        Encoding.ASCII.GetBytes("KITI").CopyTo(data, 0);
        data[4] = 0x01;
        data[5] = 0x80;

        // Layer A header: sample index 0x0123, velocity 12–111.
        data[0x80] = 0x01;
        data[0x81] = 0x23;
        data[0x82] = 12;
        data[0x83] = 111;
        data[0x88] = 0x09;
        data[0x89] = 0x02;
        data[0x8A] = 0x00;
        data[0x8B] = 0x05;

        // Layer B is explicitly unassigned.
        data[0xE0] = 0xFF;
        data[0xE1] = 0xFF;

        var kit = new KitFile { FileName = "Regression.kit", Data = data };
        var layers = CandidateLayerDecoder.Decode(kit);

        Assert(layers.Count == 2, "Expected Layer A and Layer B.");
        CandidateLayer layerA = layers.Single(layer => layer.LayerName == "Layer A");
        CandidateLayer layerB = layers.Single(layer => layer.LayerName == "Layer B");
        Assert(layerA.IsAssigned, "Layer A should be assigned.");
        Assert(layerA.SampleReference == "01 23", "Sample reference byte order mismatch.");
        Assert(layerA.VelocityLow == 12 && layerA.VelocityHigh == 111,
            "Velocity boundaries were decoded incorrectly.");
        Assert(layerA.LayerParameters.Single(p => p.Id == 0x09).Value == 2,
            "Layer playback parameter was not decoded.");
        Assert(!layerB.IsAssigned, "Layer B should be unassigned.");
    }

    private static void BackupKitExtraction()
    {
        const int entryOffset = 0x40;
        const int headerSize = 0x180;
        const int payloadSize = 0x2660;
        byte[] expectedTrailing = { 0xA1, 0xB2, 0xC3, 0xD4, 0xE5 };
        int payloadOffset = entryOffset + headerSize;
        int fileLength = payloadOffset + payloadSize + expectedTrailing.Length;
        byte[] backup = new byte[fileLength];

        Encoding.ASCII.GetBytes("PACKBKF\0").CopyTo(backup, 0);
        Encoding.ASCII.GetBytes("FILEH").CopyTo(backup, entryOffset);
        uint nextPointer = (uint)(fileLength + 18);
        BitConverter.GetBytes(nextPointer).CopyTo(backup, entryOffset + 0x10);

        Encoding.ASCII.GetBytes("KITC").CopyTo(backup, payloadOffset);
        Encoding.ASCII.GetBytes("Regression Kit").CopyTo(backup, payloadOffset + 0xC0);
        expectedTrailing.CopyTo(backup, payloadOffset + payloadSize);

        string path = Path.Combine(Path.GetTempPath(), $"strike-regression-{Guid.NewGuid():N}.bkf");
        try
        {
            File.WriteAllBytes(path, backup);
            var kits = BackupKitExtractor.ReadKits(path);
            Assert(kits.Count == 1, "Expected exactly one kit.");
            Assert(kits[0].KitType == "KITC", "Kit type mismatch.");
            Assert(kits[0].FileName == "Regression Kit.kit", "Kit name mismatch.");
            Assert(kits[0].Data.Length == payloadSize, "Kit payload size mismatch.");
            Assert(kits[0].TrailingBytes.SequenceEqual(expectedTrailing),
                "Trailing bytes were not retained exactly.");
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    private static void BackupSignatureValidation()
    {
        string path = Path.Combine(Path.GetTempPath(), $"strike-invalid-{Guid.NewGuid():N}.bkf");
        try
        {
            File.WriteAllBytes(path, new byte[0x300]);
            bool rejected = false;
            try { BackupKitExtractor.ReadKits(path); }
            catch (InvalidDataException) { rejected = true; }
            Assert(rejected, "Invalid backup signature should be rejected.");
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    private static StrikeParameter DecodeParameterForConfidence(byte id, byte value, bool isKiti)
    {
        byte[] data = new byte[0x180];
        int tableOffset = isKiti ? 0x28 : 0x08;
        Array.Fill(data, (byte)0xFF, tableOffset, 22 * 4);
        data[tableOffset] = id;
        data[tableOffset + 1] = value;

        return isKiti
            ? StrikeParameterDecoder.DecodeKitiTable(data, 0).Single()
            : StrikeParameterDecoder.DecodeLayerTable(data, 0).Single();
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
