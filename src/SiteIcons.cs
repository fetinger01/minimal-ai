using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;

namespace MinimalAi;

/// <summary>
/// The small picture beside each assistant's name in the list. Minimal AI carries no logos of its
/// own. Each picture is the assistant's own site icon, the one a browser shows on a tab, handed
/// over by the web engine once a page of that assistant has loaded. It is kept in a folder beside
/// the session file, so it is there the next time the list opens. Until an assistant has been
/// opened once, its line shows a small ring instead.
/// </summary>
internal static class SiteIcons
{
    private const long MostBytes = 512 * 1024;      // anything larger is not a site icon
    private const int Wanted = 32;                  // pixels: sharp in the list at up to twice normal scaling
    private const int Largest = 96;                 // a bigger picture is scaled down before it is kept
    private static readonly TimeSpan Fresh = TimeSpan.FromDays(7);

    private static readonly Dictionary<string, ImageSource?> Known = new();
    private static readonly Dictionary<string, string> Taken = new();   // the icon address last taken, per assistant and theme

    private static string Folder => Path.Combine(Session.Folder, "Icons");
    private static string Key(Assistant a, bool dark) => a.Id + (dark ? ".dark" : ".light");
    private static string FileOf(Assistant a, bool dark) => Path.Combine(Folder, Key(a, dark) + ".png");

    /// <summary>The assistant's icon for a light or a dark list, or null when none has been seen yet.</summary>
    public static ImageSource? Of(Assistant a, bool dark)
    {
        string key = Key(a, dark);
        if (Known.TryGetValue(key, out var picture)) return picture;
        // A site with one icon for both themes may only ever have been seen in the other one.
        picture = Load(FileOf(a, dark)) ?? Load(FileOf(a, !dark));
        Known[key] = picture;
        return picture;
    }

    /// <summary>A page has announced its icon. Keep it when the page is one of the assistant's own.</summary>
    public static async Task Learn(Assistant a, CoreWebView2 core, bool dark)
    {
        try
        {
            string page = core.Source ?? "", icon = core.FaviconUri ?? "";
            if (icon.Length == 0 || !a.Owns(page)) return;
            // The usage page can belong to another product of the same company, with another icon.
            if (a.Usage != null && page.StartsWith(a.Usage, StringComparison.OrdinalIgnoreCase)) return;

            string key = Key(a, dark), file = FileOf(a, dark);
            if (Taken.TryGetValue(key, out var last) && last == icon) return;
            Taken[key] = icon;
            if (File.Exists(file) && DateTime.UtcNow - File.GetLastWriteTimeUtc(file) < Fresh) return;

            // The engine may announce the icon a moment before it has the picture.
            BitmapSource? picture = null;
            for (int attempt = 0; attempt < 3 && picture == null; attempt++)
            {
                if (attempt > 0) await Task.Delay(1200);
                picture = await Take(core);
            }
            if (picture == null) { Taken.Remove(key); return; }

            Keep(file, picture);
            Known[key] = picture;
            Known.Remove(Key(a, !dark));
            Hub.RepaintAll();
        }
        catch (Exception) { /* a missing picture is not worth an error */ }
    }

    // Ask the engine for the icon it already holds. Nothing is fetched by Minimal AI itself.
    private static async Task<BitmapSource?> Take(CoreWebView2 core)
    {
        try
        {
            using Stream stream = await core.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png);
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy);
            if (copy.Length == 0 || copy.Length > MostBytes) return null;
            copy.Position = 0;

            var decoder = BitmapDecoder.Create(copy, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            BitmapFrame? best = null;
            foreach (var frame in decoder.Frames)
                if (best == null || Better(frame, best)) best = frame;
            if (best == null || best.PixelWidth < 8 || best.PixelHeight < 8) return null;

            BitmapSource picture = new FormatConvertedBitmap(best, PixelFormats.Pbgra32, null, 0);
            int longest = Math.Max(best.PixelWidth, best.PixelHeight);
            if (longest > Largest)
            {
                double scale = (double)Largest / longest;
                picture = new TransformedBitmap(picture, new ScaleTransform(scale, scale));
            }
            var kept = new WriteableBitmap(picture);    // its own copy of the pixels, free of the stream
            kept.Freeze();
            return kept;
        }
        catch (Exception) { return null; }
    }

    // Should the picture ever hold several sizes: the smallest one that is big enough wins, or
    // failing that the biggest; between two of the same size, the one with more colours.
    private static bool Better(BitmapFrame a, BitmapFrame b)
    {
        int wa = a.PixelWidth, wb = b.PixelWidth;
        if (wa == wb) return a.Format.BitsPerPixel > b.Format.BitsPerPixel;
        if (wa >= Wanted && wb >= Wanted) return wa < wb;
        return wa > wb;
    }

    private static void Keep(string file, BitmapSource picture)
    {
        Directory.CreateDirectory(Folder);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(picture));
        string temp = file + ".tmp";
        using (var stream = File.Create(temp)) encoder.Save(stream);
        File.Move(temp, file, overwrite: true);
    }

    private static ImageSource? Load(string file)
    {
        try
        {
            if (!File.Exists(file)) return null;
            var picture = new BitmapImage();
            picture.BeginInit();
            picture.CacheOption = BitmapCacheOption.OnLoad;
            picture.StreamSource = new MemoryStream(File.ReadAllBytes(file));
            picture.EndInit();
            picture.Freeze();
            return picture;
        }
        catch (Exception) { return null; }
    }
}
