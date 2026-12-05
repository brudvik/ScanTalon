using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using ScanTalon.App.Resources;
using ScanTalon.Domain;
using ScanTalon.Domain.Scanning;

namespace ScanTalon.App.ViewModels;

// The scan settings: source, size, color, resolution, content type and duplex.
// The lists are built from what the connected scanner reports, and every choice is remembered.
public sealed partial class MainViewModel
{
    /// <summary>
    /// Set while the option lists are rebuilt. Rebuilding clears and refills the combo boxes, which
    /// makes them report intermediate selections; those must not overwrite the remembered choices.
    /// </summary>
    private bool _isUpdatingOptions;

    /// <summary>Glass and/or feeder, depending on the scanner.</summary>
    public ObservableCollection<Option<ScanSource>> Sources { get; } = [];

    /// <summary>Color modes the chosen source supports.</summary>
    public ObservableCollection<Option<ColorMode>> ColorModes { get; } = [];

    /// <summary>Resolutions the chosen source supports.</summary>
    public ObservableCollection<Option<int>> Resolutions { get; } = [];

    /// <summary>Paper sizes that fit the chosen source, plus "whole glass" and "marked area" for the glass.</summary>
    public ObservableCollection<SizeOption> Sizes { get; } = [];

    /// <summary>Content types; the scanner uses them to tune sharpening, contrast and compression.</summary>
    public IReadOnlyList<Option<ScanIntent>> Intents { get; } =
    [
        new(ScanIntent.Document, "Intent_Document"),
        new(ScanIntent.TextAndGraphic, "Intent_TextAndGraphic"),
        new(ScanIntent.Photo, "Intent_Photo")
    ];

    /// <summary>The chosen source.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFeeder), nameof(IsPlaten), nameof(IsDuplexMode), nameof(IsOnePassDuplex), nameof(SettingsSummary))]
    [NotifyCanExecuteChangedFor(nameof(PreviewCommand), nameof(ScanCommand), nameof(ScanFrontsCommand), nameof(ScanBacksCommand), nameof(ScanToFolderCommand))]
    public partial Option<ScanSource>? SelectedSource { get; set; }

    /// <summary>The chosen color mode.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SettingsSummary))]
    public partial Option<ColorMode>? SelectedColorMode { get; set; }

    /// <summary>The chosen resolution.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SettingsSummary))]
    public partial Option<int>? SelectedResolution { get; set; }

    /// <summary>The chosen content type.</summary>
    [ObservableProperty]
    public partial Option<ScanIntent>? SelectedIntent { get; set; }

    /// <summary>The chosen size.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SettingsSummary))]
    public partial SizeOption? SelectedSize { get; set; }

    /// <summary>True when scanning from the feeder (shows the duplex and blank-page options).</summary>
    public bool IsFeeder => SelectedSource?.Value == ScanSource.Feeder;

    /// <summary>True when scanning from the glass.</summary>
    public bool IsPlaten => SelectedSource?.Value == ScanSource.Platen;

    /// <summary>Two-sided scanning: in one pass when the feeder can (<see cref="HasDuplexFeeder"/>), otherwise in two.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDuplexMode), nameof(IsOnePassDuplex), nameof(SettingsSummary))]
    [NotifyCanExecuteChangedFor(nameof(ScanCommand), nameof(ScanFrontsCommand), nameof(ScanBacksCommand), nameof(ScanToFolderCommand))]
    public partial bool IsDuplex { get; set; }

    /// <summary>The backs come out upside down, because the stack was turned over its short edge.</summary>
    [ObservableProperty]
    public partial bool RotateBacks180 { get; set; }

    /// <summary>Fills <see cref="Sources"/> from the scanner and selects the remembered one.</summary>
    private void UpdateSources()
    {
        _isUpdatingOptions = true;
        try
        {
            Sources.Clear();
            if (Capabilities?.Platen is not null) Sources.Add(new(ScanSource.Platen, "Source_Platen"));
            if (Capabilities?.Feeder is not null) Sources.Add(new(ScanSource.Feeder, "Source_Feeder"));
            SelectedSource = Sources.FirstOrDefault(s => s.Value == _settings.Source) ?? Sources.FirstOrDefault();
        }
        finally
        {
            _isUpdatingOptions = false;
        }
        UpdateOptionsForSource();
        SelectedIntent = Intents.FirstOrDefault(i => i.Value == _settings.Intent) ?? Intents[0];
    }

    partial void OnSelectedSourceChanged(Option<ScanSource>? value)
    {
        if (value is not null) _settings.Source = value.Value;
        if (!_isUpdatingOptions) UpdateOptionsForSource();
    }

    /// <summary>
    /// Rebuilds resolutions, color modes and sizes for the chosen source: a feeder, for
    /// example, may stop at 300 dpi and refuse paper smaller than A5.
    /// </summary>
    private void UpdateOptionsForSource()
    {
        if (Capabilities is null || SelectedSource is null) return;
        var input = Capabilities.For(SelectedSource.Value);
        if (input is null) return;

        _isUpdatingOptions = true;
        try
        {
            Resolutions.Clear();
            foreach (var dpi in input.Resolutions)
                Resolutions.Add(new(dpi, FixedText: string.Format(Strings.Resolution_Dpi, dpi)));
            SelectedResolution = Resolutions.FirstOrDefault(r => r.Value == _settings.Resolution)
                                 ?? Resolutions.OrderBy(r => Math.Abs(r.Value - 300)).FirstOrDefault();

            ColorModes.Clear();
            foreach (var mode in input.ColorModes)
                ColorModes.Add(new(mode, mode == ColorMode.Color ? "Color_Color" : "Color_Grayscale"));
            SelectedColorMode = ColorModes.FirstOrDefault(c => c.Value == _settings.ColorMode) ?? ColorModes.FirstOrDefault();

            Sizes.Clear();
            if (SelectedSource.Value == ScanSource.Platen)
            {
                if (HasSelection) Sizes.Add(new(SizeOption.SelectionKey, null, "Size_Selection"));
                Sizes.Add(new(SizeOption.FullKey, input.FullArea, "Size_FullPlaten"));
            }
            foreach (var paper in PaperSize.All.Where(p => p.FitsIn(input)))
                Sizes.Add(new(paper.Name, paper.ToRegion(), FixedText: paper.Name));

            SelectedSize = (HasSelection && IsPlaten ? Sizes.FirstOrDefault(s => s.IsSelection) : null)
                           ?? Sizes.FirstOrDefault(s => s.Key == _settings.PaperSize)
                           ?? Sizes.FirstOrDefault(s => s.Key == "A4")
                           ?? Sizes.FirstOrDefault();
        }
        finally
        {
            _isUpdatingOptions = false;
        }
    }

    partial void OnSelectedResolutionChanged(Option<int>? value)
    {
        if (value is not null && !_isUpdatingOptions) _settings.Resolution = value.Value;
    }

    partial void OnSelectedColorModeChanged(Option<ColorMode>? value)
    {
        if (value is not null && !_isUpdatingOptions) _settings.ColorMode = value.Value;
    }

    partial void OnSelectedIntentChanged(Option<ScanIntent>? value)
    {
        if (value is not null) _settings.Intent = value.Value;
    }

    partial void OnSelectedSizeChanged(SizeOption? value)
    {
        // The marked area is not remembered: it belongs to the sheet on the glass right now.
        if (value is not null && !value.IsSelection && !_isUpdatingOptions) _settings.PaperSize = value.Key;
    }

    partial void OnIsDuplexChanged(bool value) => _settings.Duplex = value;

    partial void OnRotateBacks180Changed(bool value) => _settings.RotateBacks180 = value;

    /// <summary>The settings for the next scan, from the current choices.</summary>
    /// <remarks>
    /// The marked area is converted from fractions of the preview image to scanner units (1/300 inch),
    /// offset by where the preview started. The region is clamped to the source, because some scanners refuse
    /// a job that is even slightly larger than its glass or feeder.
    /// </remarks>
    /// <exception cref="DomainException">No scanner connected.</exception>
    private ScanSettings BuildSettings()
    {
        var input = Capabilities?.For(SelectedSource!.Value) ?? throw new DomainException(ErrorCode.ScannerNotReady);
        var region = SelectedSize switch
        {
            { IsSelection: true } when !Selection.IsEmpty => new ScanRegion(
                PreviewArea.X + (int)Math.Round(Selection.X * PreviewArea.Width),
                PreviewArea.Y + (int)Math.Round(Selection.Y * PreviewArea.Height),
                (int)Math.Round(Selection.Width * PreviewArea.Width),
                (int)Math.Round(Selection.Height * PreviewArea.Height)),
            { Region: { } r } => r,
            _ => PaperSize.A4.ToRegion()
        };

        return new ScanSettings(
            SelectedSource!.Value,
            SelectedColorMode?.Value ?? ColorMode.Color,
            SelectedResolution?.Value ?? 300,
            SelectedIntent?.Value ?? ScanIntent.Document,
            region.ClampTo(input.MaxWidth, input.MaxHeight),
            Duplex: IsOnePassDuplex);
    }
}
