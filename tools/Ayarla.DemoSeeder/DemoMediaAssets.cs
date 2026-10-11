using SkiaSharp;

namespace Ayarla.DemoSeeder;

internal static class DemoMediaAssets
{
    public static byte[] ReadPhoto(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Required demo photograph is missing.", path);
        using var bitmap = SKBitmap.Decode(path) ?? throw new InvalidOperationException("Invalid demo photograph.");
        if (bitmap.Width > 4096 || bitmap.Height > 4096 || (long)bitmap.Width * bitmap.Height > 12000000)
            throw new InvalidOperationException("Demo photograph exceeds supported dimensions.");
        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(SKEncodedImageFormat.Jpeg, 85) ?? throw new InvalidOperationException("Could not encode demo photograph.");
        if (encoded.Size > 2097152) throw new InvalidOperationException("Demo photograph exceeds media quota.");
        return encoded.ToArray();
    }

    public static byte[][] ReadPortraits(string directory, BusinessSpec spec) =>
        Enumerable.Range(1, spec.Staff.Length)
            .Select(index => ReadPhoto(Path.Combine(directory, $"{spec.Slug}-staff{index}.png"))).ToArray();

    // Original code-native mark system, extended with recognizable category symbols.
    // At discovery-card size the symbol matters more than a tiny full business name.
    public static byte[] DrawLogo(BusinessSpec spec)
    {
        using var surface = SKSurface.Create(new SKImageInfo(512, 512));
        var c = surface.Canvas;
        c.Clear(SKColor.Parse(spec.Color));
        using var line = new SKPaint { Color = SKColors.White, IsAntialias = true,
            Style = SKPaintStyle.Stroke, StrokeWidth = 18, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
        using var fill = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var border = new SKPaint { Color = new SKColor(255, 255, 255, 65), IsAntialias = true,
            Style = SKPaintStyle.Stroke, StrokeWidth = 4 };
        c.DrawRoundRect(new SKRect(24, 24, 488, 488), 84, 84, border);

        void Wave(float y)
        {
            using var p = new SKPathBuilder(); p.MoveTo(113, y);
            p.CubicTo(170, y - 34, 211, y + 34, 256, y);
            p.CubicTo(307, y - 34, 351, y + 34, 399, y);
            using var path = p.Detach(); c.DrawPath(path, line);
        }
        void Leaf(float x, float y, float rotation)
        {
            c.Save(); c.Translate(x, y); c.RotateDegrees(rotation);
            using var p = new SKPathBuilder(); p.MoveTo(0, 0);
            p.CubicTo(-95, -45, -76, -130, 0, -158);
            p.CubicTo(76, -130, 95, -45, 0, 0);
            using var path = p.Detach(); c.DrawPath(path, line); c.DrawLine(0, -15, 0, -122, line); c.Restore();
        }
        void Scissors()
        {
            c.DrawCircle(165, 320, 43, line); c.DrawCircle(340, 320, 43, line);
            c.DrawLine(187, 283, 335, 128, line); c.DrawLine(320, 283, 174, 128, line);
            c.DrawCircle(253, 215, 12, fill);
        }

        switch (spec.Slug)
        {
            case "findik-makas":
                Scissors(); Leaf(256, 432, 70); break;
            case "kiyi-berber":
                c.DrawRoundRect(new SKRect(190, 108, 322, 346), 22, 22, line);
                c.DrawLine(190, 180, 275, 108, line); c.DrawLine(190, 269, 322, 153, line);
                c.DrawLine(222, 346, 322, 248, line); Wave(407); break;
            case "mavi-ada":
                Leaf(256, 334, 0); Leaf(252, 344, -45); Leaf(260, 344, 45); Wave(402); break;
            case "yesil-rota":
                Leaf(256, 342, 35); c.DrawCircle(156, 172, 25, fill);
                c.DrawLine(156, 216, 186, 304, line); c.DrawLine(186, 304, 127, 385, line);
                c.DrawLine(186, 304, 282, 392, line); c.DrawLine(164, 249, 239, 221, line); break;
            case "pati-sahil":
                c.DrawOval(new SKRect(177, 240, 339, 350), fill);
                c.DrawOval(new SKRect(119, 190, 179, 272), fill);
                c.DrawOval(new SKRect(185, 135, 245, 219), fill);
                c.DrawOval(new SKRect(267, 135, 327, 219), fill);
                c.DrawOval(new SKRect(334, 190, 394, 272), fill); Wave(412); break;
            case "baskent-denge":
                c.DrawOval(new SKRect(111, 329, 401, 404), line);
                c.DrawOval(new SKRect(157, 241, 355, 311), line);
                c.DrawOval(new SKRect(201, 157, 311, 221), line);
                c.DrawLine(256, 106, 256, 120, line); break;
            case "moda-cizgi":
                Scissors(); Wave(414); break;
            case "ege-ritim":
                c.DrawCircle(256, 133, 29, fill);
                c.DrawLine(256, 190, 256, 291, line);
                c.DrawLine(149, 224, 256, 190, line); c.DrawLine(256, 190, 363, 224, line);
                c.DrawLine(256, 291, 173, 355, line); c.DrawLine(256, 291, 339, 355, line); Wave(418); break;
            default: throw new InvalidOperationException("Unknown demo logo.");
        }
        using var image = surface.Snapshot();
        using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
        return encoded.ToArray();
    }

    // Kept solely to identify old seeded badges; never used for new profile images.
    public static bool MatchesLegacyBadge(byte[] actual, byte[] expected)
    {
        if (actual.AsSpan().SequenceEqual(expected)) return true;
        using var left = SKBitmap.Decode(actual);
        using var right = SKBitmap.Decode(expected);
        if (left is null || right is null || left.Width != 512 || left.Height != 512 ||
            right.Width != 512 || right.Height != 512) return false;
        // Regenerated Windows font rasterization can vary at a handful of glyph-edge
        // pixels (observed: 12 of 262144). Do not treat that as a custom photograph.
        // All background/border pixels must be exact; only <=32 text-region pixels
        // may differ, with <=64 per RGB channel and no alpha change. This is not a
        // general image-similarity check and never accepts arbitrary uploaded media.
        var changed = 0;
        for (var y = 0; y < 512; y++)
            for (var x = 0; x < 512; x++)
            {
                var a = left.GetPixel(x, y); var b = right.GetPixel(x, y);
                if (a == b) continue;
                if (x < 64 || x >= 448 || y < 128 || y >= 384 || ++changed > 32 ||
                    a.Alpha != b.Alpha || Math.Abs(a.Red - b.Red) > 64 ||
                    Math.Abs(a.Green - b.Green) > 64 || Math.Abs(a.Blue - b.Blue) > 64) return false;
            }
        return true;
    }

    public static byte[] DrawLegacyBadge(string initials, string color)
    {
        using var surface = SKSurface.Create(new SKImageInfo(512, 512));
        var canvas = surface.Canvas; canvas.Clear(SKColor.Parse(color));
        using var ring = new SKPaint { Color = new SKColor(255, 255, 255, 70), IsAntialias = true,
            Style = SKPaintStyle.Stroke, StrokeWidth = 4 };
        canvas.DrawRoundRect(new SKRect(30, 30, 482, 482), 70, 70, ring);
        using var paint = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var typeface = SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Bold);
        using var font = new SKFont(typeface, 175);
        var width = font.MeasureText(initials, out var bounds, paint);
        canvas.DrawText(initials, (512 - width) / 2, 256 - (bounds.Top + bounds.Bottom) / 2, SKTextAlign.Left, font, paint);
        using var image = surface.Snapshot();
        using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
        return encoded.ToArray();
    }
}
