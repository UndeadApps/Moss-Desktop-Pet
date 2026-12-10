using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

internal static class PrepareArt
{
    public static void Main(string[] args)
    {
        string directory = args[0];
        using (var atlas = new Bitmap(Path.Combine(directory, "moss-atlas.png")))
        {
            int width = atlas.Width / 2;
            int height = atlas.Height / 2;
            for (int index = 0; index < 4; index++)
            {
                using (var pose = atlas.Clone(new Rectangle((index % 2) * width,
                    (index / 2) * height, width, height), PixelFormat.Format32bppArgb))
                using (var sprite = Trim(pose))
                {
                    if (index == 2) RemoveSittingMatte(sprite);
                    sprite.Save(Path.Combine(directory, "pose-" + index + ".png"), ImageFormat.Png);
                    if (index == 2) WriteIcon(sprite, Path.Combine(directory, "moss.ico"));
                }
            }
        }
        PackSequence(directory, "moss-walk-atlas.png", 3, 2, 4);
        PackSequence(directory, "moss-expression-atlas.png", 2, 2, 10);
    }

    private static void PackSequence(string directory, string name, int columns, int rows, int start)
    {
        using (var sheet = new Bitmap(Path.Combine(directory, name)))
        {
            for (int index = 0; index < columns * rows; index++)
            {
                int column = index % columns, row = index / columns;
                var cellBounds = Rectangle.FromLTRB(column * sheet.Width / columns, row * sheet.Height / rows,
                    (column + 1) * sheet.Width / columns, (row + 1) * sheet.Height / rows);
                using (var cell = sheet.Clone(cellBounds, PixelFormat.Format32bppArgb))
                using (var sprite = ExtractAlphaSubject(cell))
                    sprite.Save(Path.Combine(directory, "pose-" + (start + index) + ".png"), ImageFormat.Png);
            }
        }
    }

    private static void RemoveSittingMatte(Bitmap image)
    {
        // This part of the seated atlas has enclosed background between the ear, tail and shoulder.
        // Preserve the cream fur and use the neutral matte color only in that area.
        for (int y = image.Height * 49 / 100; y < image.Height * 79 / 100; y++)
        for (int x = image.Width / 20; x < image.Width * 48 / 100; x++)
        {
            Color pixel = image.GetPixel(x, y);
            int chroma = Math.Max(pixel.R, Math.Max(pixel.G, pixel.B)) -
                Math.Min(pixel.R, Math.Min(pixel.G, pixel.B));
            if (pixel.B >= 172 && chroma <= 30) image.SetPixel(x, y, Color.Transparent);
        }
    }

    private static Bitmap ExtractAlphaSubject(Bitmap image)
    {
        int width = image.Width, height = image.Height;
        int count = width * height;
        var solid = new bool[count];
        var seen = new bool[count];
        for (int i = 0; i < count; i++) solid[i] = image.GetPixel(i % width, i / width).A >= 110;
        var largest = new List<int>();
        var component = new List<int>();
        var queue = new Queue<int>();
        for (int i = 0; i < count; i++)
        {
            if (seen[i] || !solid[i]) continue;
            seen[i] = true;
            queue.Enqueue(i);
            component.Clear();
            while (queue.Count != 0)
            {
                int offset = queue.Dequeue();
                component.Add(offset);
                int x = offset % width, y = offset / width;
                if (x > 0) Enqueue(offset - 1, queue, solid, seen);
                if (x < width - 1) Enqueue(offset + 1, queue, solid, seen);
                if (y > 0) Enqueue(offset - width, queue, solid, seen);
                if (y < height - 1) Enqueue(offset + width, queue, solid, seen);
            }
            if (component.Count > largest.Count) largest = new List<int>(component);
        }
        if (largest.Count == 0) throw new InvalidDataException("No opaque subject found in a sprite cell.");
        var mask = new bool[count];
        foreach (int pixel in largest)
        {
            int x = pixel % width, y = pixel / width;
            for (int dy = Math.Max(0, y - 1); dy <= Math.Min(height - 1, y + 1); dy++)
            for (int dx = Math.Max(0, x - 1); dx <= Math.Min(width - 1, x + 1); dx++)
                mask[dx + dy * width] = true;
        }
        int left = width, top = height, right = -1, bottom = -1;
        for (int i = 0; i < count; i++)
        {
            int x = i % width, y = i / width;
            if (!mask[i])
            {
                image.SetPixel(x, y, Color.Transparent);
                continue;
            }
            left = Math.Min(left, x);
            right = Math.Max(right, x);
            top = Math.Min(top, y);
            bottom = Math.Max(bottom, y);
        }
        return image.Clone(Rectangle.FromLTRB(left, top, right + 1, bottom + 1), PixelFormat.Format32bppArgb);
    }

    private static void Enqueue(int offset, Queue<int> queue, bool[] solid, bool[] seen)
    {
        if (!solid[offset] || seen[offset]) return;
        seen[offset] = true;
        queue.Enqueue(offset);
    }

    private static Bitmap Trim(Bitmap image)
    {
        int width = image.Width, height = image.Height;
        var exterior = new bool[width * height];
        var visited = new bool[width * height];
        var queue = new Queue<int>();
        for (int x = 0; x < width; x++) { queue.Enqueue(x); queue.Enqueue(x + (height - 1) * width); }
        for (int y = 1; y < height - 1; y++) { queue.Enqueue(y * width); queue.Enqueue(y * width + width - 1); }
        while (queue.Count > 0)
        {
            int offset = queue.Dequeue();
            if (visited[offset]) continue;
            visited[offset] = true;
            int x = offset % width, y = offset / width;
            Color pixel = image.GetPixel(x, y);
            int chroma = Math.Max(pixel.R, Math.Max(pixel.G, pixel.B)) -
                Math.Min(pixel.R, Math.Min(pixel.G, pixel.B));
            // The atlas has a faint neutral matte in the transparent margins. Keep internal highlights.
            if (pixel.A >= 145 && chroma >= 24) continue;
            exterior[offset] = true;
            if (x > 0) queue.Enqueue(offset - 1);
            if (x + 1 < width) queue.Enqueue(offset + 1);
            if (y > 0) queue.Enqueue(offset - width);
            if (y + 1 < height) queue.Enqueue(offset + width);
        }

        int left = width, top = height, right = -1, bottom = -1;
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            if (exterior[y * width + x])
            {
                image.SetPixel(x, y, Color.Transparent);
                continue;
            }
            left = Math.Min(left, x);
            right = Math.Max(right, x);
            top = Math.Min(top, y);
            bottom = Math.Max(bottom, y);
        }
        if (right < left) throw new InvalidDataException("No sprite pixels found.");
        return image.Clone(Rectangle.FromLTRB(left, top, right + 1, bottom + 1), PixelFormat.Format32bppArgb);
    }

    private static void WriteIcon(Bitmap sprite, string path)
    {
        using (var output = new BinaryWriter(File.Create(path)))
        using (var frame = new Bitmap(256, 256, PixelFormat.Format32bppArgb))
        using (var graphics = Graphics.FromImage(frame))
        using (var png = new MemoryStream())
        {
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            double scale = 244.0 / Math.Max(sprite.Width, sprite.Height);
            int width = (int)Math.Round(sprite.Width * scale);
            int height = (int)Math.Round(sprite.Height * scale);
            graphics.DrawImage(sprite, new Rectangle((256 - width) / 2, (256 - height) / 2, width, height));
            frame.Save(png, ImageFormat.Png);
            output.Write((ushort)0);
            output.Write((ushort)1);
            output.Write((ushort)1);
            output.Write(0);
            output.Write((ushort)1);
            output.Write((ushort)32);
            output.Write((int)png.Length);
            output.Write(22);
            output.Write(png.ToArray());
        }
    }
}
