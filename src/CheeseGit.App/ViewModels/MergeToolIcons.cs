using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CheeseGit.Core.Platform;

namespace CheeseGit.App.ViewModels;

/// <summary>
/// The merge tools' logos (devicon, as in the old app), rasterized from its SVGs to 32 px PNGs in
/// Assets/MergeTools: Avalonia draws no SVG without an extra renderer, and the logos are only shown at 14 px.
/// </summary>
public static class MergeToolIcons
{
    private static readonly Dictionary<string, Bitmap?> Cache = [];

    public static Bitmap? For(MergeTool? tool)
    {
        if (tool?.Icon is not { } icon) return null;
        var name = Path.ChangeExtension(icon, ".png");
        if (Cache.TryGetValue(name, out var cached)) return cached;
        Bitmap? bitmap = null;
        try
        {
            using var stream = AssetLoader.Open(new Uri($"avares://CheeseGit/Assets/MergeTools/{name}"));
            bitmap = new Bitmap(stream);
        }
        catch (Exception e) when (e is FileNotFoundException or IOException or InvalidOperationException)
        {
            // No logo: the generic merge icon is shown.
        }
        Cache[name] = bitmap;
        return bitmap;
    }
}
