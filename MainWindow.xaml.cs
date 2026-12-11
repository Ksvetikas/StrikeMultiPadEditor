
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using Forms = System.Windows.Forms;
using System.Windows.Data;

using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using MessageBox = System.Windows.MessageBox;

namespace StrikeMultiPadEditor;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<KitFile> _kits = new();
    private readonly ObservableCollection<CandidateLayer> _candidateLayers = new();

    private readonly ICollectionView _kitView;
    private string? _currentBackupPath;
    private string? _currentSdFolderPath;
    private Dictionary<string, WaveSampleNameMatch> _catalogueSampleNameLookup = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, WaveSampleNameMatch> _factorySampleNameLookup = new(StringComparer.OrdinalIgnoreCase);

    public MainWindow()
    {
        InitializeComponent();

        _kitView = CollectionViewSource.GetDefaultView(_kits);
        _kitView.Filter = FilterKits;

        KitGrid.ItemsSource = _kitView;
        CandidateLayerGrid.ItemsSource = _candidateLayers;

        ClearPadParameterDisplay("Select a kit and then a physical pad.");
    }

    // ---------------------------------------------------------
    // KIT LIBRARY AND SEARCH
    // ---------------------------------------------------------

    private bool FilterKits(object item)
    {
        if (item is not KitFile kit)
            return false;

        string search = SearchBox.Text.Trim();

        return string.IsNullOrWhiteSpace(search) ||
               kit.FileName.Contains(
                   search,
                   StringComparison.OrdinalIgnoreCase);
    }

    private void SearchBox_TextChanged(
        object sender,
        System.Windows.Controls.TextChangedEventArgs e)
    {
        _kitView.Refresh();
    }

    // ---------------------------------------------------------
    // OPEN BACKUP
    // ---------------------------------------------------------

    private void OpenBackup_Click(
        object sender,
        RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Strike Backup (*.bkf)|*.bkf|All files (*.*)|*.*"
        };

        if (dialog.ShowDialog() != true)
            return;

        _currentBackupPath = dialog.FileName;
        _currentSdFolderPath = null;
        SamplePickerCombo.ItemsSource = null;
        SamplePickerCombo.IsEnabled = false;

        try
        {
            var loadedKits =
                BackupKitExtractor.ReadKits(dialog.FileName);

            _catalogueSampleNameLookup = WaveSampleNameDecoder.BuildCatalogueLookup(dialog.FileName);
            _factorySampleNameLookup = WaveSampleNameDecoder.BuildLookup(dialog.FileName);

            _kits.Clear();
            _candidateLayers.Clear();

            foreach (KitFile kit in loadedKits)
                _kits.Add(kit);

            _kitView.Refresh();

            KitCountText.Text =
                $"{_kits.Count} kit records loaded";

            StatusText.Text =
                $"Loaded {Path.GetFileName(dialog.FileName)} — " +
                $"{_kits.Count} kit records detected.";

            if (KitGrid.Items.Count > 0)
            {
                KitGrid.SelectedIndex = 0;
            }
            else
            {
                ClearSelectedKit();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                ex.Message,
                "Backup Read Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void OpenSdCardFolder_Click(
        object sender,
        RoutedEventArgs e)
    {
        using var dialog = new Forms.FolderBrowserDialog
        {
            Description = "Select the extracted Strike MultiPad SD-card backup folder (the folder containing KIT and WAV).",
            ShowNewFolderButton = false
        };

        if (dialog.ShowDialog() != Forms.DialogResult.OK)
            return;

        string folderPath = dialog.SelectedPath;

        try
        {
            List<KitFile> loadedKits = SdCardKitLoader.ReadKits(folderPath);
            Dictionary<string, WaveSampleNameMatch> sampleLookup =
                SdCardSampleNameDecoder.BuildLookup(folderPath);

            _currentBackupPath = null;
            _currentSdFolderPath = folderPath;
            _catalogueSampleNameLookup = sampleLookup;
            SamplePickerCombo.ItemsSource = sampleLookup.Values
                .OrderBy(item => item.SampleIndex)
                .ToList();
            SamplePickerCombo.IsEnabled = true;
            _factorySampleNameLookup =
                new Dictionary<string, WaveSampleNameMatch>(
                    StringComparer.OrdinalIgnoreCase);

            _kits.Clear();
            _candidateLayers.Clear();

            foreach (KitFile kit in loadedKits)
                _kits.Add(kit);

            _kitView.Refresh();

            KitCountText.Text =
                $"{_kits.Count} SD-card kits loaded";

            StatusText.Text =
                $"Loaded SD-card folder {Path.GetFileName(folderPath)} — " +
                $"{_kits.Count} kits and {sampleLookup.Count:N0} sample metadata records indexed.";

            if (KitGrid.Items.Count > 0)
                KitGrid.SelectedIndex = 0;
            else
                ClearSelectedKit();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                ex.Message,
                "SD-card Folder Read Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    // ---------------------------------------------------------
    // KIT SELECTION AND CANDIDATE LAYER DECODING
    // ---------------------------------------------------------

    private void KitGrid_SelectionChanged(
        object sender,
        System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (KitGrid.SelectedItem is not KitFile kit)
        {
            ClearSelectedKit();
            return;
        }

        string displayName =
            Path.GetFileNameWithoutExtension(kit.FileName);

        SelectedKitName.Text = displayName;
        SelectedKitSubtext.Text = "Kit selected";

        InspectorKitName.Text = displayName;
        KitTypeText.Text = kit.KitType;
        KitOffsetText.Text = kit.IsStandaloneFile
            ? "SD-card file"
            : $"0x{kit.RecordOffset:X8}";

        CandidateLayerGrid.SelectedIndex = -1;
        _candidateLayers.Clear();

        PopulateCandidateLayers(kit);

        ClearPadParameterDisplay(
            "Select a candidate layer row to inspect stored KITI and layer parameters. " +
            "The physical-pad-to-KITI mapping is not yet established.");

        if (_candidateLayers.Count > 0)
            CandidateLayerGrid.SelectedIndex = 0;

        StatusText.Text =
            $"Selected {kit.FileName} | " +
            $"{_candidateLayers.Count} candidate sound layers found.";
    }

    private void PopulateCandidateLayers(KitFile kit)
    {
        _candidateLayers.Clear();

        foreach (CandidateLayer layer in CandidateLayerDecoder.Decode(kit))
        {
            if (_catalogueSampleNameLookup.TryGetValue(
                    layer.SampleReference,
                    out WaveSampleNameMatch? catalogueMatch))
            {
                layer.SampleName = catalogueMatch.SampleName;
                layer.SampleNameSource =
                    string.IsNullOrWhiteSpace(_currentSdFolderPath)
                        ? "Full sample catalogue"
                        : "SD-card HAD metadata";
            }
            else if (_factorySampleNameLookup.TryGetValue(
                         layer.SampleReference,
                         out WaveSampleNameMatch? factoryMatch))
            {
                layer.SampleName = factoryMatch.SampleName;
                layer.SampleNameSource = "Factory table (fallback)";
            }
            else if (layer.IsAssigned)
            {
                layer.SampleName = "Unknown reference";
                layer.SampleNameSource = "Unresolved";
            }
            else
            {
                layer.SampleName = "Unassigned";
                layer.SampleNameSource = "—";
            }

            _candidateLayers.Add(layer);
        }
    }

    private void ClearSelectedKit()
    {
        SelectedKitName.Text = "No kit selected";
        SelectedKitSubtext.Text = "Select a kit from the library";

        InspectorKitName.Text = "—";
        KitTypeText.Text = "—";
        KitOffsetText.Text = "—";

        CandidateLayerGrid.SelectedIndex = -1;
        _candidateLayers.Clear();

        ClearPadParameterDisplay("Select a kit to begin.");
    }

    // ---------------------------------------------------------
    // PAD PARAMETER DISPLAY
    // ---------------------------------------------------------

    private void ClearPadParameterDisplay(string message)
    {
        PadParameterTitle.Text = "No pad selected";
        PadParameterStatusText.Text = message;

        PadSensitivityText.Text = "—";
        PadCurveText.Text = "—";
        PadThresholdText.Text = "—";
        PadFixedLevelText.Text = "—";
        PadKitLevelText.Text = "—";
        PadPanText.Text = "—";
        PadStopModeText.Text = "—";
        PadSoundText.Text = "—";
        PadKitFxLevelText.Text = "—";

        WaveASampleText.Text = "—";
        WaveAVolumeText.Text = "—";
        WaveAPanText.Text = "—";
        WaveAPlaybackText.Text = "—";

        WaveBSampleText.Text = "—";
        WaveBVolumeText.Text = "—";
        WaveBPanText.Text = "—";
        WaveBPlaybackText.Text = "—";

        SamplePickerCombo.SelectedItem = null;
        VelocityLowTextBox.Text = "";
        VelocityHighTextBox.Text = "";
        LayerVolumeTextBox.Text = "";
        LayerPlaybackCombo.SelectedIndex = 0;
        LayerPlaybackCombo.IsEnabled = false;
        LayerEditStatusText.Text = "Select a candidate sound layer to edit.";
    }

    private void CandidateLayerGrid_SelectionChanged(
        object sender,
        System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (CandidateLayerGrid.SelectedItem is not CandidateLayer selectedLayer)
            return;

        CandidateLayer? waveA = _candidateLayers.FirstOrDefault(
            layer => layer.RecordNumber == selectedLayer.RecordNumber &&
                     layer.LayerName == "Layer A");

        CandidateLayer? waveB = _candidateLayers.FirstOrDefault(
            layer => layer.RecordNumber == selectedLayer.RecordNumber &&
                     layer.LayerName == "Layer B");

        PadParameterTitle.Text =
            $"KITI record #{selectedLayer.RecordNumber} " +
            $"(zero-based position {selectedLayer.RecordNumber - 1}) — " +
            selectedLayer.LayerName;

        PadParameterStatusText.Text =
            "Stored KITI and layer fields decoded. Physical pad mapping remains unverified.";

        PadSensitivityText.Text =
            FormatParameter(selectedLayer.PositionParameters, 0x11);
        PadCurveText.Text =
            FormatParameter(selectedLayer.PositionParameters, 0x09);
        PadThresholdText.Text =
            FormatParameter(selectedLayer.PositionParameters, 0x12);
        PadFixedLevelText.Text =
            FormatParameter(selectedLayer.PositionParameters, 0x10);
        PadKitLevelText.Text =
            FormatParameter(selectedLayer.PositionParameters, 0x00);
        PadPanText.Text =
            FormatParameter(selectedLayer.PositionParameters, 0x02);
        PadStopModeText.Text =
            FormatParameter(selectedLayer.PositionParameters, 0x0F);
        PadSoundText.Text =
            FormatParameter(selectedLayer.PositionParameters, 0x15);
        PadKitFxLevelText.Text =
            FormatParameter(selectedLayer.PositionParameters, 0x16);

        WaveASampleText.Text = FormatSample(waveA);
        WaveAVolumeText.Text = FormatParameter(waveA?.LayerParameters, 0x00);
        WaveAPanText.Text = FormatParameter(waveA?.LayerParameters, 0x02);
        WaveAPlaybackText.Text = FormatParameter(waveA?.LayerParameters, 0x09);

        WaveBSampleText.Text = FormatSample(waveB);
        WaveBVolumeText.Text = FormatParameter(waveB?.LayerParameters, 0x00);
        WaveBPanText.Text = FormatParameter(waveB?.LayerParameters, 0x02);
        WaveBPlaybackText.Text = FormatParameter(waveB?.LayerParameters, 0x09);

        LoadLayerEditor(selectedLayer);
    }

    private void LoadLayerEditor(CandidateLayer layer)
    {
        VelocityLowTextBox.Text = layer.VelocityLow.ToString();
        VelocityHighTextBox.Text = layer.VelocityHigh.ToString();

        StrikeParameter? volumeParameter =
            layer.LayerParameters.FirstOrDefault(parameter => parameter.Id == 0x00);
        LayerVolumeTextBox.Text =
            volumeParameter?.Value.ToString() ?? "";

        StrikeParameter? playbackParameter =
            layer.LayerParameters.FirstOrDefault(parameter => parameter.Id == 0x09);
        LayerPlaybackCombo.IsEnabled =
            KitGrid.SelectedItem is KitFile selectedKit &&
            FindLayerParameterValueOffset(layer, selectedKit.Data, 0x09).HasValue;
        LayerPlaybackCombo.SelectedIndex =
            playbackParameter?.Value == 0x02 ? 1 : 0;

        SamplePickerCombo.SelectedItem =
            _catalogueSampleNameLookup.TryGetValue(
                layer.SampleReference,
                out WaveSampleNameMatch? match) &&
            match.SampleIndex >= 0
                ? match
                : null;

        LayerEditStatusText.Text =
            string.IsNullOrWhiteSpace(_currentSdFolderPath)
                ? "Velocity editing is available. Load an SD-card folder to enable sample selection."
                : "Changes are staged here until you click APPLY LAYER CHANGES.";
    }

    private void ApplyLayerEdits_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (KitGrid.SelectedItem is not KitFile kit ||
            CandidateLayerGrid.SelectedItem is not CandidateLayer layer)
        {
            LayerEditStatusText.Text = "Select a kit and a candidate sound layer first.";
            return;
        }

        if (!int.TryParse(VelocityLowTextBox.Text, out int velocityLow) ||
            !int.TryParse(VelocityHighTextBox.Text, out int velocityHigh) ||
            velocityLow < 0 || velocityLow > 127 ||
            velocityHigh < 0 || velocityHigh > 127 ||
            velocityLow > velocityHigh)
        {
            MessageBox.Show(
                "Velocity Low and High must be whole numbers from 0 to 127, and Low cannot exceed High.",
                "Invalid Velocity Range",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if (layer.DataOffset < 0 ||
            layer.DataOffset + 4 > kit.Data.Length)
        {
            MessageBox.Show(
                "The selected layer data is outside the kit file.",
                "Layer Edit Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return;
        }

        int? layerVolume = null;
        if (!string.IsNullOrWhiteSpace(LayerVolumeTextBox.Text))
        {
            if (!int.TryParse(LayerVolumeTextBox.Text, out int parsedVolume) ||
                parsedVolume < 0 || parsedVolume > 100)
            {
                MessageBox.Show(
                    "Layer Volume must be a whole number from 0 to 100.",
                    "Invalid Layer Volume",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            layerVolume = parsedVolume;
        }

        StrikeParameter? volumeParameter =
            layer.LayerParameters.FirstOrDefault(parameter => parameter.Id == 0x00);
        if (layerVolume.HasValue && volumeParameter == null)
        {
            MessageBox.Show(
                "This layer has no identified volume parameter slot. The volume value was not changed.",
                "Layer Volume Unavailable",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        int? volumeValueOffset = layerVolume.HasValue
            ? FindLayerParameterValueOffset(layer, kit.Data, 0x00)
            : null;
        if (layerVolume.HasValue && !volumeValueOffset.HasValue)
        {
            MessageBox.Show(
                "The layer volume parameter slot could not be verified. No changes were applied.",
                "Layer Volume Unavailable",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        int? playbackValueOffset =
            LayerPlaybackCombo.SelectedIndex == 1
                ? FindLayerParameterValueOffset(layer, kit.Data, 0x09)
                : null;
        if (LayerPlaybackCombo.SelectedIndex == 1 &&
            !playbackValueOffset.HasValue)
        {
            MessageBox.Show(
                "This layer has no verifiable playback-mode parameter slot. No changes were applied.",
                "Playback Mode Unavailable",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        WaveSampleNameMatch? selectedSample =
            SamplePickerCombo.SelectedItem as WaveSampleNameMatch;

        if (selectedSample != null &&
            (selectedSample.SampleIndex < 0 ||
             selectedSample.SampleIndex > ushort.MaxValue))
        {
            MessageBox.Show(
                "The selected sample does not have a valid SD-card reference number.",
                "Sample Selection Error",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        // The sample reference is stored as a two-byte big-endian index,
        // followed by the velocity-low and velocity-high bytes.
        if (selectedSample != null)
        {
            kit.Data[layer.DataOffset] =
                (byte)(selectedSample.SampleIndex >> 8);
            kit.Data[layer.DataOffset + 1] =
                (byte)(selectedSample.SampleIndex & 0xFF);
        }

        kit.Data[layer.DataOffset + 2] = (byte)velocityLow;
        kit.Data[layer.DataOffset + 3] = (byte)velocityHigh;

        if (layerVolume.HasValue && volumeValueOffset.HasValue)
            kit.Data[volumeValueOffset.Value] = (byte)layerVolume.Value;

        // Code 2 = Loop is device-confirmed for the Verse sample in the
        // Lenny Kravitz kit. Preserve other raw values; write code 2 only
        // when the user explicitly selects Loop.
        if (playbackValueOffset.HasValue)
            kit.Data[playbackValueOffset.Value] = 0x02;

        int recordNumber = layer.RecordNumber;
        string layerName = layer.LayerName;

        CandidateLayerGrid.SelectedIndex = -1;
        PopulateCandidateLayers(kit);

        CandidateLayer? refreshed = _candidateLayers.FirstOrDefault(
            item => item.RecordNumber == recordNumber &&
                    item.LayerName == layerName);

        if (refreshed != null)
            CandidateLayerGrid.SelectedItem = refreshed;

        LayerEditStatusText.Text =
            "Changes applied in memory. Export the edited kit to save them to a file.";
        StatusText.Text =
            $"Edited KITI record {recordNumber}, {layerName}.";
    }

    private static int? FindLayerParameterValueOffset(
        CandidateLayer layer,
        byte[] kitData,
        byte parameterId)
    {
        // Require the decoded layer to contain the parameter, then resolve
        // its current on-disk slot independently before allowing a write.
        if (!layer.LayerParameters.Any(item => item.Id == parameterId))
            return null;

        return StrikeParameterDecoder.TryGetValueOffset(
            kitData,
            layer.DataOffset,
            false,
            parameterId,
            out int valueOffset)
                ? valueOffset
                : null;
    }

    private void SaveEditedKit_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (KitGrid.SelectedItem is not KitFile kit)
        {
            MessageBox.Show(
                "Select a kit first.",
                "Export Edited Kit",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var dialog = new SaveFileDialog
        {
            FileName = Path.GetFileName(kit.FileName),
            Filter = "Strike Kit File (*.kit)|*.kit",
            AddExtension = true,
            DefaultExt = ".kit"
        };

        if (dialog.ShowDialog() != true)
            return;

        try
        {
            File.WriteAllBytes(dialog.FileName, kit.Data);
            LayerEditStatusText.Text =
                $"Exported edited kit: {Path.GetFileName(dialog.FileName)}";
            StatusText.Text =
                $"Edited kit saved to {dialog.FileName}";
            MessageBox.Show(
                $"The kit was exported successfully.\n\n{dialog.FileName}",
                "Export Edited Kit",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                ex.Message,
                "Export Edited Kit Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private static string FormatSample(CandidateLayer? layer)
    {
        if (layer == null)
            return "Layer data unavailable";

        if (!layer.IsAssigned)
            return "Unassigned";

        return $"{layer.SampleName} [{layer.SampleReference}] — velocity {layer.VelocityRangeText}";
    }

    private static string FormatParameter(
        IEnumerable<StrikeParameter>? parameters,
        byte id)
    {
        List<StrikeParameter> matches =
            parameters?.Where(item => item.Id == id).ToList() ?? new List<StrikeParameter>();

        if (matches.Count == 0)
            return "Not present";

        if (matches.Count > 1)
            return $"Ambiguous: parameter ID {id:X2} appears in {matches.Count} slots";

        StrikeParameter parameter = matches[0];
        return $"{parameter.DisplayValue} — {parameter.Meaning} " +
               $"[meta {parameter.Metadata1:X2} {parameter.Metadata2:X2}; " +
               $"slot +0x{parameter.RelativeOffset:X2}]";
    }

    // ---------------------------------------------------------
    // EXPORT SELECTED KIT
    // ---------------------------------------------------------

    private void ExtractKit_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (KitGrid.SelectedItem is not KitFile kit)
        {
            MessageBox.Show(
                "Select a kit first.",
                "Export Kit",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            return;
        }

        var dialog = new SaveFileDialog
        {
            FileName = Path.GetFileName(kit.FileName),
            Filter = "Kit File (*.kit)|*.kit"
        };

        if (dialog.ShowDialog() != true)
            return;

        try
        {
            File.WriteAllBytes(dialog.FileName, kit.Data);

            StatusText.Text =
                $"Exported {kit.FileName}.";

            MessageBox.Show(
                $"Kit exported successfully:\n{dialog.FileName}",
                "Export Complete",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                ex.Message,
                "Export Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    // ---------------------------------------------------------
    // HARDWARE POSITION SELECTION
    // ---------------------------------------------------------

    private void HardwarePosition_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button button ||
            button.Tag is not string positionName)
            return;

        SelectedPositionName.Text = positionName;

        bool isPad = positionName.StartsWith(
            "Pad ",
            StringComparison.OrdinalIgnoreCase);

        SelectedPositionType.Text = isPad
            ? "Physical sample pad"
            : positionName == "HH" ||
              positionName.StartsWith(
                  "Trigger In ",
                  StringComparison.OrdinalIgnoreCase)
                ? "Trigger input"
                : "Foot control";

        CandidateLayerGrid.SelectedIndex = -1;
        ClearPadParameterDisplay(
            isPad
                ? "Physical pad-to-KITI mapping is not established. Select a candidate layer row below to inspect stored values."
                : "This control is not one of the nine physical pads.");

        PadParameterTitle.Text = isPad
            ? positionName.ToUpperInvariant()
            : "No physical pad selected";

        StatusText.Text =
            $"Selected hardware position: {positionName}";
    }

    // ---------------------------------------------------------
    // COPY ALL CANDIDATE LAYER DATA
    // ---------------------------------------------------------

    private void CopyAllLayerData_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (KitGrid.SelectedItem is not KitFile selectedKit)
        {
            StatusText.Text = "Select a kit first.";
            return;
        }

        bool hasLoadedSource =
            (!string.IsNullOrWhiteSpace(_currentBackupPath) &&
             File.Exists(_currentBackupPath)) ||
            (!string.IsNullOrWhiteSpace(_currentSdFolderPath) &&
             Directory.Exists(_currentSdFolderPath));

        if (!hasLoadedSource)
        {
            MessageBox.Show(
                "Open a .bkf backup or an extracted SD-card backup folder first.",
                "Copy All Layer Data",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        string sourcePath = !string.IsNullOrWhiteSpace(_currentSdFolderPath)
            ? _currentSdFolderPath
            : _currentBackupPath!;
        string sourceName = !string.IsNullOrWhiteSpace(_currentSdFolderPath)
            ? Path.GetFileName(Path.TrimEndingDirectorySeparator(_currentSdFolderPath))
            : Path.GetFileNameWithoutExtension(_currentBackupPath!);

        // Decode the selected kit at click time. This avoids relying on
        // the currently displayed layer collection and guarantees that the
        // export corresponds to the kit selected in the library.
        List<CandidateLayer> layers =
            CandidateLayerDecoder.Decode(selectedKit);

        foreach (CandidateLayer layer in layers)
        {
            if (_catalogueSampleNameLookup.TryGetValue(
                    layer.SampleReference,
                    out WaveSampleNameMatch? catalogueMatch))
            {
                layer.SampleName = catalogueMatch.SampleName;
                layer.SampleNameSource =
                    string.IsNullOrWhiteSpace(_currentSdFolderPath)
                        ? "Full sample catalogue"
                        : "SD-card HAD metadata";
            }
            else if (_factorySampleNameLookup.TryGetValue(
                         layer.SampleReference,
                         out WaveSampleNameMatch? factoryMatch))
            {
                layer.SampleName = factoryMatch.SampleName;
                layer.SampleNameSource = "Factory table (fallback)";
            }
            else if (layer.IsAssigned)
            {
                layer.SampleName = "Unknown reference";
                layer.SampleNameSource = "Unresolved";
            }
            else
            {
                layer.SampleName = "Unassigned";
                layer.SampleNameSource = "—";
            }
        }

        if (layers.Count == 0)
        {
            StatusText.Text = "No layer blocks were found in the selected kit.";
            MessageBox.Show(
                "No layer blocks were found in the selected kit.",
                "Copy All Layer Data",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var output = new StringBuilder();

        output.AppendLine("ALESIS STRIKE MULTIPAD - COMPLETE KIT LAYER DATA");
        output.AppendLine($"Source: {sourcePath}");
        output.AppendLine($"Kit: {selectedKit.FileName}");
        output.AppendLine(selectedKit.IsStandaloneFile
            ? "Kit source: standalone SD-card .kit file"
            : $"Kit record offset: 0x{selectedKit.RecordOffset:X8}");
        output.AppendLine($"Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        output.AppendLine($"KITI layer blocks: {layers.Count}");
        output.AppendLine();

        foreach (CandidateLayer layer in layers)
        {
            output.AppendLine(
                $"KITI RECORD {layer.RecordNumber} - {layer.LayerName}");

            output.AppendLine(
                $"Record offset: 0x{layer.RecordOffset:X4}");

            output.AppendLine(
                $"Layer offset: 0x{layer.DataOffset:X4}");

            output.AppendLine(
                $"Sample reference: {layer.SampleReference}");
            output.AppendLine(
                $"Sample name: {layer.SampleName}");
            output.AppendLine(
                $"Sample name source: {layer.SampleNameSource}");
            output.AppendLine(
                $"Velocity range: {layer.VelocityRangeText}");
            output.AppendLine(
                $"Auxiliary bytes +04..+07: {layer.AuxiliaryBytesHex}");
            output.AppendLine(
                $"Auxiliary byte +05: {layer.AuxiliaryByte05Value:X2}");
            output.AppendLine();
            output.AppendLine(
                StrikeParameterDecoder.FormatTable(
                    layer.PositionParameters,
                    "KITI POSITION PARAMETERS:"));
            output.AppendLine();
            output.AppendLine(
                StrikeParameterDecoder.FormatTable(
                    layer.LayerParameters,
                    "LAYER PARAMETERS:"));

            string hex = layer.RawBlockHex;

            for (int i = 0; i < hex.Length; i += 32)
            {
                int count = Math.Min(32, hex.Length - i);

                output.Append($"+0x{i / 2:X2}: ");

                for (int j = i; j < i + count; j += 2)
                {
                    if (j > i)
                        output.Append(' ');

                    output.Append(hex.Substring(j, 2));
                }

                output.AppendLine();
            }

            output.AppendLine();
        }

        output.AppendLine("KIT ENTRY TRAILING BYTES (outside the KITI records):");
        output.AppendLine($"Kit: {selectedKit.FileName}");
        output.AppendLine($"Record offset: 0x{selectedKit.RecordOffset:X8}");
        output.AppendLine($"Trailing byte count: {selectedKit.TrailingBytes.Length}");

        for (int i = 0; i < selectedKit.TrailingBytes.Length; i += 16)
        {
            int count = Math.Min(16, selectedKit.TrailingBytes.Length - i);
            byte[] row = new byte[count];
            Array.Copy(selectedKit.TrailingBytes, i, row, 0, count);

            string hex = BitConverter.ToString(row).Replace("-", " ");
            string ascii = new string(row.Select(b =>
                b >= 32 && b <= 126 ? (char)b : '.').ToArray());

            output.AppendLine($"+0x{i:X2}: {hex}  {ascii}");
        }

        output.AppendLine();

        try
        {
            // Keep all source-derived result files together in the project.
            string projectDirectory = FindProjectDirectory();
            string outputDirectory = Path.Combine(
                projectDirectory,
                sourceName + "_SampleReferenceResults");

            Directory.CreateDirectory(outputDirectory);

            string kitBaseName = Path.GetFileNameWithoutExtension(
                selectedKit.FileName);

            foreach (char invalidCharacter in Path.GetInvalidFileNameChars())
                kitBaseName = kitBaseName.Replace(invalidCharacter, '_');

            if (string.IsNullOrWhiteSpace(kitBaseName))
                kitBaseName = "SelectedKit";

            string reportPath = Path.Combine(
                outputDirectory,
                $"{kitBaseName}_AllLayerData.txt");

            string reportText = output.ToString();

            File.WriteAllText(
                reportPath,
                reportText,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

            bool clipboardCopied = false;

            try
            {
                System.Windows.Clipboard.SetText(reportText);
                clipboardCopied = true;
            }
            catch
            {
                // The text file is the primary output; clipboard is optional.
            }

            var reportInfo = new FileInfo(reportPath);

            StatusText.Text =
                $"Layer data saved: {Path.GetFileName(reportPath)}";

            MessageBox.Show(
                "The complete layer data has been saved as a text file.\n\n" +
                $"Folder:\n{outputDirectory}\n\n" +
                $"File: {Path.GetFileName(reportPath)}\n" +
                $"Size: {reportInfo.Length:N0} bytes\n\n" +
                (clipboardCopied
                    ? "The same report was also copied to the clipboard."
                    : "The report was saved; clipboard copying was unavailable."),
                "Copy All Layer Data",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Could not save the layer data report:\n\n{ex.Message}",
                "Copy All Layer Data Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            StatusText.Text = "Layer data report export failed.";
        }
    }

    private void CopySampleReferenceScan_Click(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(_currentBackupPath) ||
                !File.Exists(_currentBackupPath))
            {
                MessageBox.Show(
                    "Please open a backup file first.",
                    "Sample Reference Scan",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                return;
            }

            var matches = BackupReferenceScanner.Scan(
                _currentBackupPath);

            var report = new StringBuilder();

            report.AppendLine(
                "STRIKE MULTIPAD - SAMPLE REFERENCE SCAN");

            report.AppendLine(
                $"Backup: {Path.GetFileName(_currentBackupPath)}");

            report.AppendLine(
                $"Backup size: {new FileInfo(_currentBackupPath).Length:N0} bytes");

            report.AppendLine(
                $"Total matches: {matches.Count}");

            report.AppendLine();

            string[] references =
            [
                "1A D1", "1A CD", "19 34", "1B E0",
                "1B DE", "1B E2", "01 F4", "01 BF",
                "03 73", "03 74", "01 B3"
            ];

            foreach (string reference in references)
            {
                var found = matches
                    .Where(x => x.Reference == reference)
                    .ToList();

                report.AppendLine(
                    $"REFERENCE {reference}: {found.Count} matches");

                foreach (var match in found.Take(30))
                {
                    report.AppendLine(
                        $"  Offset: {match.OffsetText} | " +
                        $"Order: {match.ByteOrder}");

                    report.AppendLine(
                        $"  HEX: {match.HexContext}");

                    report.AppendLine(
                        $"  TEXT: {match.TextContext}");
                }

                if (found.Count > 30)
                {
                    report.AppendLine(
                        $"  ... {found.Count - 30} additional matches omitted");
                }

                report.AppendLine();
            }

            System.Windows.Clipboard.SetText(report.ToString());

            MessageBox.Show(
                $"Sample reference scan copied.\n\n" +
                $"Total matches: {matches.Count}\n\n" +
                "Paste the results into this chat.",
                "Sample Reference Scan",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Could not complete the scan:\n\n{ex.Message}",
                "Sample Reference Scan",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    // private void CopySampleReferenceResults_Click(
    //     object sender,
    //     RoutedEventArgs e)
    // {
    //     try
    //     {
    //         if (string.IsNullOrWhiteSpace(_currentBackupPath) ||
    //             !System.IO.File.Exists(_currentBackupPath))
    //         {
    //             MessageBox.Show(
    //                 "Open a backup file first.",
    //                 "Sample Reference Results",
    //                 MessageBoxButton.OK,
    //                 MessageBoxImage.Information);

    //             return;
    //         }

    //         var results =
    //             BackupSampleMetadataScanner.Scan(_currentBackupPath);

    //         var report = new System.Text.StringBuilder();

    //         report.AppendLine("STRIKE MULTIPAD - SAMPLE METADATA RESULTS");
    //         report.AppendLine($"Backup: {_currentBackupPath}");
    //         report.AppendLine($"HAD records found: {results.Count}");
    //         report.AppendLine();

    //         report.AppendLine(
    //             "HAD FILE | SAMPLE NAME | WAV PATH | HAD OFFSET | WAV METADATA OFFSET | STATUS");

    //         report.AppendLine(
    //             "--------------------------------------------------------------------------------");

    //         foreach (var item in results)
    //         {
    //             report.AppendLine(
    //                 $"{item.HadFileName} | " +
    //                 $"{(string.IsNullOrWhiteSpace(item.SampleName) ? "(unknown)" : item.SampleName)} | " +
    //                 $"{(string.IsNullOrWhiteSpace(item.SamplePath) ? "(none)" : item.SamplePath)} | " +
    //                 $"0x{item.HadMetadataOffset:X8} | " +
    //                 $"{(item.SampleMetadataOffset == 0 ? "(none)" : $"0x{item.SampleMetadataOffset:X8}")} | " +
    //                 $"{item.Status}");
    //         }

    //         System.Windows.Clipboard.SetText(report.ToString());

    //         MessageBox.Show(
    //             $"Copied {results.Count} sample metadata results to the clipboard.\n\n" +
    //             "Paste the results into this chat.",
    //             "Sample Reference Results",
    //             MessageBoxButton.OK,
    //             MessageBoxImage.Information);
    //     }
    //     catch (Exception ex)
    //     {
    //         MessageBox.Show(
    //             $"Could not scan backup sample metadata:\n\n{ex.Message}",
    //             "Sample Reference Results",
    //             MessageBoxButton.OK,
    //             MessageBoxImage.Error);
    //     }
    // }


    // private void CopySampleReferenceResults_Click(
    //     object sender,
    //     RoutedEventArgs e)
    // {
    //     if (string.IsNullOrWhiteSpace(_currentBackupPath) ||
    //         !File.Exists(_currentBackupPath))
    //     {
    //         MessageBox.Show(
    //             "Open a backup file first.",
    //             "Factory Sample Scan");

    //         return;
    //     }

    //     string results =
    //         FactorySampleReferenceScanner.Scan(_currentBackupPath);

    //     System.Windows.Clipboard.SetText(results);

    //     MessageBox.Show(
    //         "Factory sample index results copied to the clipboard.",
    //         "Factory Sample Scan");
    // }

    // private void CopySampleReferenceResults_Click(
    //     object sender,
    //     RoutedEventArgs e)
    // {
    //     if (string.IsNullOrWhiteSpace(_currentBackupPath) ||
    //         !File.Exists(_currentBackupPath))
    //     {
    //         MessageBox.Show(
    //             "Open a backup file first.",
    //             "Factory Sample Lookup");

    //         return;
    //     }

    //     try
    //     {
    //         string results =
    //             FactorySampleNameTableScanner.Scan(_currentBackupPath);

    //         System.Windows.Clipboard.SetText(results);

    //         MessageBox.Show(
    //             "Factory sample name table copied to the clipboard.",
    //             "Factory Sample Lookup");
    //     }
    //     catch (Exception ex)
    //     {
    //         MessageBox.Show(
    //             ex.Message,
    //             "Factory Sample Lookup Error");
    //     }
    // }

    private void CopySampleReferenceResults_Click(
        object sender,
        RoutedEventArgs e)
    {
        bool usingSdFolder =
            !string.IsNullOrWhiteSpace(_currentSdFolderPath) &&
            Directory.Exists(_currentSdFolderPath);

        bool usingBackup =
            !string.IsNullOrWhiteSpace(_currentBackupPath) &&
            File.Exists(_currentBackupPath);

        if (!usingSdFolder && !usingBackup)
        {
            MessageBox.Show(
                "Open a .bkf backup or an extracted SD-card backup folder first.",
                "Sample Reference Results",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        try
        {
            StatusText.Text = "Scanning sample references...";

            string sourcePath = usingSdFolder
                ? _currentSdFolderPath!
                : _currentBackupPath!;

            string sourceName = usingSdFolder
                ? Path.GetFileName(Path.TrimEndingDirectorySeparator(sourcePath))
                : Path.GetFileNameWithoutExtension(sourcePath);

            string results = usingSdFolder
                ? SdCardSampleNameDecoder.BuildReport(sourcePath)
                : CombinedSampleNameResolver.Scan(sourcePath);

            string projectDirectory = FindProjectDirectory();
            string outputDirectory = Path.Combine(
                projectDirectory,
                sourceName + "_SampleReferenceResults");

            Directory.CreateDirectory(outputDirectory);

            string reportPath = Path.Combine(
                outputDirectory,
                "SampleReferenceResults.txt");
            string readmePath = Path.Combine(
                outputDirectory,
                "README.txt");

            using (var writer = new StreamWriter(
                       reportPath,
                       append: false,
                       new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)))
            {
                writer.WriteLine("ALESIS STRIKE MULTIPAD - SAMPLE REFERENCE RESULTS");
                writer.WriteLine($"Source: {sourcePath}");
                writer.WriteLine($"Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                writer.WriteLine("This report contains analysis results only; it does not include WAV audio.");
                writer.WriteLine();
                writer.Write(results);
            }

            using (var writer = new StreamWriter(
                       readmePath,
                       append: false,
                       new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)))
            {
                writer.WriteLine("Strike MultiPad sample reference analysis");
                writer.WriteLine();
                writer.WriteLine("Open SampleReferenceResults.txt to read the complete report.");
                writer.WriteLine();
                if (usingSdFolder)
                {
                    writer.WriteLine("This report resolves KITI sample references using numbered INTH .had metadata files under WAV/HEAD.");
                    writer.WriteLine("The two-byte KITI reference is interpreted as a big-endian number N and maps to folder N / 100 and file N % 100.");
                    writer.WriteLine("The original WAV audio files are not required for sample-name lookup.");
                }
                else
                {
                    writer.WriteLine("The report separates factory sample-name lookup from embedded HAD/WAV directory metadata.");
                    writer.WriteLine("It compares HAD audio-format descriptors and audio-data offsets/lengths with the corresponding RIFF/WAV headers and data chunks.");
                    writer.WriteLine("A HAD/WAV directory match is not, by itself, proof that a KITI layer reference points to that WAV file.");
                }
                writer.WriteLine();
                writer.WriteLine($"Original source: {sourcePath}");
            }

            try
            {
                System.Windows.Clipboard.SetText(results);
            }
            catch
            {
                // A clipboard failure should not invalidate the report files.
            }

            var reportInfo = new FileInfo(reportPath);
            var readmeInfo = new FileInfo(readmePath);
            StatusText.Text =
                $"Sample reference files saved to {outputDirectory}";

            MessageBox.Show(
                "The sample reference results have been saved as normal files in the project directory.\n\n" +
                $"Folder:\n{outputDirectory}\n\n" +
                $"SampleReferenceResults.txt: {reportInfo.Length:N0} bytes\n" +
                $"README.txt: {readmeInfo.Length:N0} bytes\n\n" +
                "The report was also copied to the clipboard.",
                "Sample Reference Results",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Could not create the sample reference result files:\n\n{ex.Message}",
                "Sample Reference Results Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            StatusText.Text = "Sample reference report export failed.";
        }
    }

    private static string FindProjectDirectory()
    {
        string[] startingDirectories =
        [
            AppContext.BaseDirectory,
            Environment.CurrentDirectory
        ];

        foreach (string startingDirectory in startingDirectories)
        {
            DirectoryInfo? directory = new DirectoryInfo(startingDirectory);

            while (directory != null)
            {
                if (Directory.GetFiles(
                        directory.FullName,
                        "*.csproj",
                        SearchOption.TopDirectoryOnly).Length > 0)
                {
                    return directory.FullName;
                }

                directory = directory.Parent;
            }
        }

        throw new DirectoryNotFoundException(
            "Could not locate the StrikeMultiPadEditor project folder. " +
            "Run the application from its project build, with the .csproj file available in a parent folder.");
    }

    // ---------------------------------------------------------
    // EXPORT ORIGINAL BINARY AS REVERSIBLE TEXT PARTS
    // ---------------------------------------------------------

    private void ExportBinaryText_Click(
        object sender,
        RoutedEventArgs e)
    {
        var openDialog = new OpenFileDialog
        {
            Title = "Select a file to export as reversible text",
            Filter = "All files (*.*)|*.*",
            CheckFileExists = true
        };

        if (openDialog.ShowDialog() != true)
            return;

        using var folderDialog = new Forms.FolderBrowserDialog
        {
            Description = "Choose where to create the text export folder",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true
        };

        try
        {
            folderDialog.SelectedPath = FindProjectDirectory();
        }
        catch
        {
            folderDialog.SelectedPath = Environment.GetFolderPath(
                Environment.SpecialFolder.DesktopDirectory);
        }

        if (folderDialog.ShowDialog() != Forms.DialogResult.OK ||
            string.IsNullOrWhiteSpace(folderDialog.SelectedPath))
            return;

        string sourceName = Path.GetFileNameWithoutExtension(openDialog.FileName);
        string outputDirectory = Path.Combine(
            folderDialog.SelectedPath,
            sourceName + "_TextExport");

        if (Directory.Exists(outputDirectory))
        {
            outputDirectory += "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
        }

        try
        {
            ExportBinaryTextButton.IsEnabled = false;
            StatusText.Text = "Exporting original bytes into verified text parts...";

            BinaryTextExporter.Export(openDialog.FileName, outputDirectory);

            string manifestPath = Path.Combine(outputDirectory, "MANIFEST.txt");
            long totalBytes = new FileInfo(openDialog.FileName).Length;
            int partCount = Directory.GetFiles(
                outputDirectory,
                "part_*.b64.txt",
                SearchOption.TopDirectoryOnly).Length;

            StatusText.Text =
                $"Reversible text export created: {Path.GetFileName(outputDirectory)}";

            MessageBox.Show(
                "The selected file has been exported into reversible text parts.\n\n" +
                $"Source: {Path.GetFileName(openDialog.FileName)}\n" +
                $"Original size: {totalBytes:N0} bytes\n" +
                $"Text parts: {partCount:N0}\n\n" +
                $"Folder:\n{outputDirectory}\n\n" +
                "Add this entire folder to your GitHub repository, including MANIFEST.txt. " +
                "Do not rename or edit the part files. The original file is unchanged.",
                "Binary Text Export Complete",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            StatusText.Text = "Binary text export failed.";
            MessageBox.Show(
                $"Could not export the binary file:\n\n{ex.Message}",
                "Binary Text Export Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            ExportBinaryTextButton.IsEnabled = true;
        }
    }

    // ---------------------------------------------------------
    // EXPORT COMPACT BACKUP ANALYSIS PACKAGE
    // ---------------------------------------------------------

    private void ExportAnalysisPackage_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_currentBackupPath) ||
            !File.Exists(_currentBackupPath))
        {
            MessageBox.Show(
                "Open a backup file first.",
                "Export Analysis Package",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Save Strike MultiPad Analysis Package",
            Filter = "ZIP archive (*.zip)|*.zip",
            DefaultExt = ".zip",
            AddExtension = true,
            FileName = "StrikeMultiPad_AnalysisPackage.zip"
        };

        if (dialog.ShowDialog() != true)
            return;

        try
        {
            ExportAnalysisPackageButton.IsEnabled = false;
            StatusText.Text = "Creating compact analysis package...";

            BackupAnalysisPackageExporter.Export(
                _currentBackupPath,
                dialog.FileName);

            var info = new FileInfo(dialog.FileName);

            StatusText.Text =
                $"Analysis package created: {info.Length:N0} bytes";

            MessageBox.Show(
                "The compact analysis package has been created.\n\n" +
                $"File:\n{dialog.FileName}\n\n" +
                $"Size: {info.Length:N0} bytes\n\n" +
                "Attach this ZIP file to the chat. You do not need to attach the original BKF backup.",
                "Analysis Package Ready",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Could not create the analysis package:\n\n{ex.Message}",
                "Export Analysis Package Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            ExportAnalysisPackageButton.IsEnabled = true;
        }
    }

}
