//
//  CustomCharacter.cs
//  BarBuddy (Windows)
//

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Rect = System.Drawing.RectangleF;

namespace BarBuddy;

// Exe'nin yanındaki Characters/ klasöründe bir GIF karakterin kimliği.
// Sadece dosya adından türetiliyor, anında hazır.
//
// Dosya adı = menüde görünen ad. GIF'teki karakter sola bakıyorsa adın
// sonuna "_left" eklenir (ör. "Savaşçı_left.gif"), yürürken doğru yöne çevrilir.
sealed record CharacterFile(string Id, string Name, bool FacesLeft, string Path, string? SoundPath, double Scale)
{
    // GIF'teki karakter çerçeveye göre küçük kalıyorsa boy çarpanı (ad → çarpan).
    // Listede olmayan karakter 1x.
    private static readonly Dictionary<string, double> Scales = new()
    {
        ["alkıskedy"] = 1.3,
        ["dancecat"] = 1.3,
    };

    private static string Directory => System.IO.Path.Combine(AppContext.BaseDirectory, "Characters");

    public static CharacterFile FromPath(string path)
    {
        const string leftSuffix = "_left";
        // macOS'ta oluşan dosya adları NFD gelebiliyor; menü ve ölçek tablosu NFC.
        var baseName = System.IO.Path.GetFileNameWithoutExtension(path).Normalize();
        bool facesLeft = baseName.EndsWith(leftSuffix, StringComparison.OrdinalIgnoreCase);
        var name = facesLeft ? baseName[..^leftSuffix.Length] : baseName;
        return new CharacterFile(
            Id: System.IO.Path.GetFileName(path).Normalize(),
            Name: name,
            FacesLeft: facesLeft,
            Path: path,
            SoundPath: FindSound(name),
            Scale: Scales.TryGetValue(name, out var scale) ? scale : 1);
    }

    // Characters/ içinde GIF'le aynı adlı ses: "uicat.mp3", "uicatsound.mp3",
    // "uicat_sound.mp3", "uicat-sound.mp3" veya "uicat sound.mp3".
    private static string? FindSound(string name)
    {
        var names = new[] { name, name + "sound", name + "_sound", name + "-sound", name + " sound" };
        var extensions = new[] { "mp3", "wav", "m4a", "wma" };
        if (!System.IO.Directory.Exists(Directory)) return null;
        var existing = System.IO.Directory.GetFiles(Directory)
            .GroupBy(p => System.IO.Path.GetFileName(p).Normalize(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        foreach (var candidate in names)
            foreach (var ext in extensions)
                if (existing.TryGetValue($"{candidate}.{ext}", out var path))
                    return path;
        return null;
    }

    public static List<CharacterFile> Bundled()
    {
        if (!System.IO.Directory.Exists(Directory)) return new();
        return System.IO.Directory.GetFiles(Directory, "*.gif")
            .Select(FromPath)
            .OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }
}

// Decode edilmiş GIF. Kareler bir kere hazırlanıp bellekte tutuluyor;
// CharacterWindow geçen süreye göre hangi karenin gösterileceğini FrameAt ile soruyor.
sealed class CustomCharacter
{
    public CharacterFile File { get; }
    public IReadOnlyList<BitmapSource> Frames { get; }
    private readonly double[] frameEnds; // her karenin bittiği an, kümülatif (sn)

    public double Duration => frameEnds.Length > 0 ? frameEnds[^1] : 0;
    public double AspectRatio => (double)Frames[0].PixelWidth / Math.Max(Frames[0].PixelHeight, 1);
    public bool FacesLeft => File.FacesLeft;

    private CustomCharacter(CharacterFile file, List<BitmapSource> frames, double[] ends)
    {
        File = file;
        Frames = frames;
        frameEnds = ends;
    }

    public int FrameIndexAt(double time)
    {
        if (Frames.Count <= 1 || Duration <= 0) return 0;
        double t = time % Duration;
        int index = Array.FindIndex(frameEnds, end => t < end);
        return index >= 0 ? index : Frames.Count - 1;
    }

    // Karakter en fazla ~100 DIP gösteriliyor; yüksek DPI için 2x + pay. Büyük
    // GIF'ler (ör. 1000x1000 x 100 kare) aksi halde yüzlerce MB bellek yer.
    private const float MaxPixelSize = 240;
    // Kırpmadan önceki decode boyu; kırpınca ~MaxPixelSize'a insin diye daha büyük.
    private const float DecodePixelSize = 400;

    // Arka plan thread'inde çağrılıyor; kareler Freeze edildiği için UI
    // thread'inde güvenle kullanılabiliyor.
    public static CustomCharacter? Load(CharacterFile file)
    {
        using var gif = System.Drawing.Image.FromFile(file.Path);
        var dimension = new FrameDimension(gif.FrameDimensionsList[0]);
        int count = gif.GetFrameCount(dimension);
        if (count <= 0) return null;

        var delays = Delays(gif, count);
        float scale = Math.Min(1, DecodePixelSize / Math.Max(gif.Width, gif.Height));
        int width = Math.Max(1, (int)(gif.Width * scale));
        int height = Math.Max(1, (int)(gif.Height * scale));

        // Her kare bir kere, küçültülerek decode ediliyor (büyük GIF'lerde
        // tam boy hem yavaş hem bellek canavarı). GDI+ kareleri disposal
        // kurallarına göre birleştirilmiş halde veriyor.
        var decoded = new List<Bitmap>(count);
        var ends = new double[count];
        double total = 0;
        try
        {
            for (int i = 0; i < count; i++)
            {
                gif.SelectActiveFrame(dimension, i);
                var bmp = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(System.Drawing.Color.Transparent);
                    Draw(g, gif, new Rectangle(0, 0, width, height), new Rectangle(0, 0, gif.Width, gif.Height), scale < 1);
                }
                decoded.Add(bmp);
                total += delays[i];
                ends[i] = total;
            }

            // Tüm karelerde dolu olan alanın birleşimi: sabit kırpma alanı ki
            // karakter kareler arasında zıplamasın.
            var content = ContentRect(decoded);
            var frames = decoded.Select(b => Prepare(b, content)).ToList();
            return new CustomCharacter(file, frames, ends);
        }
        finally
        {
            foreach (var b in decoded) b.Dispose();
        }
    }

    private static void Draw(Graphics g, System.Drawing.Image src, Rectangle dest, Rectangle source, bool smooth)
    {
        g.CompositingMode = CompositingMode.SourceOver;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        // Küçük (pixel-art) GIF'ler bulanıklaşmasın.
        g.InterpolationMode = smooth ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
        using var attributes = new ImageAttributes();
        attributes.SetWrapMode(WrapMode.TileFlipXY); // kenarlarda yarı saydam hale çizgisi olmasın
        g.DrawImage(src, dest, source.X, source.Y, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
    }

    // Alfa'sı dolu alanın tüm karelerdeki birleşimi. 0...1 normalize, sol-üst orijinli.
    private static Rect ContentRect(List<Bitmap> images)
    {
        Rect? union = null;
        foreach (var image in images)
        {
            var box = AlphaBounds(image);
            if (box == null) continue;
            union = union == null ? box : Rect.Union(union.Value, box.Value);
        }
        if (union == null) return new Rect(0, 0, 1, 1);
        // Küçük tarama yuvarlama hatası yapabilir, kenarlara biraz pay.
        var r = union.Value;
        r.Inflate(0.02f, 0.02f);
        return Rect.Intersect(r, new Rect(0, 0, 1, 1));
    }

    private static Rect? AlphaBounds(Bitmap image)
    {
        int width = image.Width, height = image.Height;
        var data = image.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly,
                                  System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        try
        {
            var pixels = new byte[data.Stride * height];
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            int minX = width, minY = height, maxX = -1, maxY = -1;
            for (int y = 0; y < height; y++)
            {
                int row = y * data.Stride;
                for (int x = 0; x < width; x++)
                {
                    if (pixels[row + x * 4 + 3] <= 16) continue; // BGRA: alfa 4. bayt
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
            if (maxX < 0) return null;
            return new Rect((float)minX / width, (float)minY / height,
                            (float)(maxX - minX + 1) / width, (float)(maxY - minY + 1) / height);
        }
        finally
        {
            image.UnlockBits(data);
        }
    }

    // Kırp + gerekiyorsa küçült. Küçük (pixel-art) GIF'ler büyütülmüyor.
    private static BitmapSource Prepare(Bitmap image, Rect content)
    {
        var crop = Rectangle.FromLTRB(
            (int)Math.Floor(content.Left * image.Width), (int)Math.Floor(content.Top * image.Height),
            (int)Math.Ceiling(content.Right * image.Width), (int)Math.Ceiling(content.Bottom * image.Height));
        crop.Intersect(new Rectangle(0, 0, image.Width, image.Height));
        if (crop.Width <= 0 || crop.Height <= 0) crop = new Rectangle(0, 0, image.Width, image.Height);

        float scale = Math.Min(1, MaxPixelSize / Math.Max(crop.Width, crop.Height));
        int width = Math.Max(1, (int)(crop.Width * scale));
        int height = Math.Max(1, (int)(crop.Height * scale));

        using var output = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(output))
        {
            g.Clear(System.Drawing.Color.Transparent);
            Draw(g, image, new Rectangle(0, 0, width, height), crop, scale < 1);
        }

        var data = output.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly,
                                   System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        try
        {
            var source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null,
                                             data.Scan0, data.Stride * height, data.Stride);
            source.Freeze();
            return source;
        }
        finally
        {
            output.UnlockBits(data);
        }
    }

    // Tarayıcılar gibi: 0.02 sn altındaki gecikmeleri 0.1 sn sayıyoruz,
    // yoksa bazı GIF'ler aşırı hızlı oynuyor.
    private static double[] Delays(System.Drawing.Image gif, int count)
    {
        var result = Enumerable.Repeat(0.1, count).ToArray();
        const int frameDelayTag = 0x5100; // PropertyTagFrameDelay, 1/100 sn, kare başına 4 bayt
        if (!gif.PropertyIdList.Contains(frameDelayTag)) return result;
        var bytes = gif.GetPropertyItem(frameDelayTag)?.Value;
        if (bytes == null) return result;
        for (int i = 0; i < count && (i + 1) * 4 <= bytes.Length; i++)
        {
            double value = BitConverter.ToInt32(bytes, i * 4) / 100.0;
            result[i] = value < 0.02 ? 0.1 : value;
        }
        return result;
    }
}
