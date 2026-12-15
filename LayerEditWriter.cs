using System;

namespace StrikeMultiPadEditor;

/// <summary>
/// Applies validated edits to one Strike MultiPad layer block.
/// The operation validates every requested field before changing any bytes.
/// </summary>
public static class LayerEditWriter
{
    private const int LayerBlockSize = 0x60;

    public static bool TryApply(
        byte[]? data,
        int layerOffset,
        int velocityLow,
        int velocityHigh,
        int? sampleIndex,
        int? layerVolume,
        out string error,
        int? layerPlaybackMode = null)
    {
        error = string.Empty;

        if (data == null || layerOffset < 0 ||
            layerOffset > data.Length - LayerBlockSize)
        {
            error = "The selected layer block is incomplete or outside the kit data.";
            return false;
        }

        if (velocityLow < 0 || velocityLow > 127 ||
            velocityHigh < 0 || velocityHigh > 127 ||
            velocityLow > velocityHigh)
        {
            error = "Velocity Low and High must be from 0 to 127, with Low no greater than High.";
            return false;
        }

        if (sampleIndex.HasValue &&
            (sampleIndex.Value < 0 || sampleIndex.Value > ushort.MaxValue))
        {
            error = "The sample reference must fit in an unsigned 16-bit value.";
            return false;
        }

        if (layerVolume.HasValue &&
            (layerVolume.Value < 0 || layerVolume.Value > 100))
        {
            error = "Layer Volume must be from 0 to 100.";
            return false;
        }

        if (layerPlaybackMode.HasValue && layerPlaybackMode.Value != 2)
        {
            error = "Only the device-confirmed Loop value (code 2) can be written.";
            return false;
        }

        int? volumeValueOffset = null;
        if (layerVolume.HasValue)
        {
            if (!StrikeParameterDecoder.TryGetValueOffset(
                    data, layerOffset, false, 0x00, out int offset))
            {
                error = "The layer volume parameter slot is missing or ambiguous.";
                return false;
            }
            volumeValueOffset = offset;
        }

        int? playbackValueOffset = null;
        if (layerPlaybackMode.HasValue)
        {
            if (!StrikeParameterDecoder.TryGetValueOffset(
                    data, layerOffset, false, 0x09, out int offset))
            {
                error = "The layer Playback Mode parameter slot is missing or ambiguous.";
                return false;
            }
            playbackValueOffset = offset;
        }

        // All validation and parameter-slot resolution is complete.
        // Apply only the requested bytes; leave all metadata and other fields intact.
        if (sampleIndex.HasValue)
        {
            data[layerOffset] = (byte)(sampleIndex.Value >> 8);
            data[layerOffset + 1] = (byte)(sampleIndex.Value & 0xFF);
        }

        data[layerOffset + 2] = (byte)velocityLow;
        data[layerOffset + 3] = (byte)velocityHigh;

        if (volumeValueOffset.HasValue)
            data[volumeValueOffset.Value] = (byte)layerVolume!.Value;

        if (playbackValueOffset.HasValue)
            data[playbackValueOffset.Value] = (byte)layerPlaybackMode!.Value;

        return true;
    }
}
