<#
.SYNOPSIS
  Regenerates the image assets used by the Windows app from the macOS app icon.

.DESCRIPTION
  Crops the rounded-square icon out of the unified macOS app icon
  (mac/Resources/AppIcon-source.png; older checkouts: codex/Resources/AppIcon-source.png) and writes:
  - windows/src/AgentMeter.App/Assets/AgentMeter.png  (128 px, popup header)
  - windows/src/AgentMeter.App/Assets/AgentMeter.ico  (16-256 px, executable icon)
  - windows/docs/icon.png                             (128 px, README)

  The outputs are committed to the repository, so run this only when the icon changes.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File windows/scripts/generate-assets.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$assetDir = Join-Path $repoRoot 'windows\src\AgentMeter.App\Assets'
$docsDir = Join-Path $repoRoot 'windows\docs'
New-Item -ItemType Directory -Force -Path $assetDir, $docsDir | Out-Null

$sourceCandidates = @(
    (Join-Path $repoRoot 'mac\Resources\AppIcon-source.png'),
    (Join-Path $repoRoot 'codex\Resources\AppIcon-source.png')
)
$sourcePath = $sourceCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $sourcePath) {
    throw "App icon source not found. Looked in: $($sourceCandidates -join ', ')"
}

Add-Type -AssemblyName System.Drawing

$source = @"
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

public static class AgentMeterAssetBuilder
{
    // Finds the bounding box of pixels that differ enough from the background (the rounded square),
    // crops it to a square and applies a rounded-corner mask.
    public static Bitmap CropIcon(string sourcePath, int threshold, int outputSize)
    {
        using (var source = new Bitmap(sourcePath))
        {
            Color background = source.GetPixel(4, 4);
            int minX = source.Width, minY = source.Height, maxX = -1, maxY = -1;
            for (int y = 0; y < source.Height; y++)
            {
                for (int x = 0; x < source.Width; x++)
                {
                    Color c = source.GetPixel(x, y);
                    int diff = Math.Max(Math.Abs(c.R - background.R), Math.Max(Math.Abs(c.G - background.G), Math.Abs(c.B - background.B)));
                    if (diff > threshold)
                    {
                        if (x < minX) minX = x;
                        if (y < minY) minY = y;
                        if (x > maxX) maxX = x;
                        if (y > maxY) maxY = y;
                    }
                }
            }
            if (maxX < 0) throw new InvalidOperationException("Could not find the icon bounds: " + sourcePath);

            int width = maxX - minX + 1;
            int height = maxY - minY + 1;
            int side = Math.Max(width, height);
            float cx = minX + width / 2f;
            float cy = minY + height / 2f;
            // Trim the thin light outline at the very edge.
            float inset = side * 0.012f;
            var crop = new RectangleF(cx - side / 2f + inset, cy - side / 2f + inset, side - inset * 2, side - inset * 2);

            var output = new Bitmap(outputSize, outputSize, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(output))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                using (var path = RoundedRect(new RectangleF(0, 0, outputSize, outputSize), outputSize * 0.225f))
                {
                    g.SetClip(path);
                    g.DrawImage(source, new RectangleF(0, 0, outputSize, outputSize), crop, GraphicsUnit.Pixel);
                }
            }
            return output;
        }
    }

    public static Bitmap Resize(Bitmap source, int size)
    {
        var output = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(output))
        {
            g.Clear(Color.Transparent);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.DrawImage(source, new Rectangle(0, 0, size, size));
        }
        return output;
    }

    // Writes an ICO with BMP (DIB) frames up to 64 px and a PNG frame for 256 px.
    public static void WriteIco(Bitmap master, string outputPath, int[] sizes)
    {
        var images = new List<byte[]>();
        foreach (int size in sizes)
        {
            using (var bitmap = Resize(master, size))
            {
                images.Add(size >= 256 ? ToPng(bitmap) : ToDib(bitmap));
            }
        }

        using (var stream = new FileStream(outputPath, FileMode.Create, FileAccess.Write))
        using (var writer = new BinaryWriter(stream))
        {
            writer.Write((ushort)0);
            writer.Write((ushort)1);
            writer.Write((ushort)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                int size = sizes[i];
                writer.Write((byte)(size >= 256 ? 0 : size));
                writer.Write((byte)(size >= 256 ? 0 : size));
                writer.Write((byte)0);
                writer.Write((byte)0);
                writer.Write((ushort)1);
                writer.Write((ushort)32);
                writer.Write(images[i].Length);
                writer.Write(offset);
                offset += images[i].Length;
            }
            foreach (var image in images)
            {
                writer.Write(image);
            }
        }
    }

    private static byte[] ToPng(Bitmap bitmap)
    {
        using (var memory = new MemoryStream())
        {
            bitmap.Save(memory, ImageFormat.Png);
            return memory.ToArray();
        }
    }

    private static byte[] ToDib(Bitmap bitmap)
    {
        int size = bitmap.Width;
        int maskStride = ((size + 31) / 32) * 4;
        using (var memory = new MemoryStream())
        using (var writer = new BinaryWriter(memory))
        {
            writer.Write(40);
            writer.Write(size);
            writer.Write(size * 2);
            writer.Write((ushort)1);
            writer.Write((ushort)32);
            writer.Write(0);
            writer.Write(size * size * 4 + maskStride * size);
            writer.Write(0);
            writer.Write(0);
            writer.Write(0);
            writer.Write(0);
            for (int y = size - 1; y >= 0; y--)
            {
                for (int x = 0; x < size; x++)
                {
                    Color c = bitmap.GetPixel(x, y);
                    writer.Write(c.B);
                    writer.Write(c.G);
                    writer.Write(c.R);
                    writer.Write(c.A);
                }
            }
            for (int y = size - 1; y >= 0; y--)
            {
                var row = new byte[maskStride];
                for (int x = 0; x < size; x++)
                {
                    if (bitmap.GetPixel(x, y).A == 0)
                    {
                        row[x / 8] |= (byte)(0x80 >> (x % 8));
                    }
                }
                writer.Write(row);
            }
            return memory.ToArray();
        }
    }

    private static GraphicsPath RoundedRect(RectangleF rect, float radius)
    {
        float d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
"@

if (-not ('AgentMeterAssetBuilder' -as [type])) {
    Add-Type -TypeDefinition $source -ReferencedAssemblies System.Drawing
}

Write-Host "Source: $sourcePath"
$master = [AgentMeterAssetBuilder]::CropIcon($sourcePath, 28, 512)
try {
    $header = [AgentMeterAssetBuilder]::Resize($master, 128)
    $header.Save((Join-Path $assetDir 'AgentMeter.png'), [System.Drawing.Imaging.ImageFormat]::Png)
    $header.Save((Join-Path $docsDir 'icon.png'), [System.Drawing.Imaging.ImageFormat]::Png)
    $header.Dispose()
    [AgentMeterAssetBuilder]::WriteIco($master, (Join-Path $assetDir 'AgentMeter.ico'), [int[]](16, 20, 24, 32, 40, 48, 64, 256))
} finally {
    $master.Dispose()
}
Write-Host "Done: $assetDir"
