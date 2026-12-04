using ScanTalon.Domain.Scanning;

namespace ScanTalon.App.ViewModels;

/// <summary>A choice in a combo box: what the user reads and the value behind it.</summary>
public sealed record Option<T>(string Label, T Value)
{
    public override string ToString() => Label;
}

/// <summary>A size choice. A null region means "the area marked on the preview".</summary>
public sealed record SizeOption(string Label, string Key, ScanRegion? Region)
{
    public const string SelectionKey = "selection";
    public const string FullKey = "full";

    public bool IsSelection => Key == SelectionKey;

    public override string ToString() => Label;
}
