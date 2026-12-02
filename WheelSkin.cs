using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace WheelMenu;

internal static class WheelSkin
{
    private const int MaxEdge = 896;
    private const int MaxStoredBytes = 4 * 1024 * 1024;

    public static byte[] Import(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > 32 * 1024 * 1024)
            throw new InvalidDataException("请选择 32 MB 以内的图片。");

        try
        {
            using var image = Image.FromStream(stream);
            if ((long)image.Width * image.Height > 36_000_000)
                throw new InvalidDataException("请选择不超过 3600 万像素的图片。");

            int cropSize = Math.Min(image.Width, image.Height);
            int edge = Math.Min(cropSize, MaxEdge);
            var crop = new Rectangle((image.Width - cropSize) / 2, (image.Height - cropSize) / 2, cropSize, cropSize);
            using var square = new Bitmap(edge, edge, PixelFormat.Format32bppPArgb);
            using (var graphics = Graphics.FromImage(square))
            {
                graphics.CompositingMode = CompositingMode.SourceCopy;
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.DrawImage(image, new Rectangle(0, 0, edge, edge), crop, GraphicsUnit.Pixel);
            }
            using var data = new MemoryStream();
            square.Save(data, ImageFormat.Png);
            return data.ToArray();
        }
        catch (Exception error) when (IsImageError(error))
        {
            throw new InvalidDataException("无法读取图片。请选择有效的 PNG、JPG 或 BMP 文件。", error);
        }
    }

    public static byte[]? ReadPayload(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.String ||
            value.GetString()!.Length > 4 * ((MaxStoredBytes + 2) / 3))
            return null;
        return value.TryGetBytesFromBase64(out var image) && image.Length <= MaxStoredBytes ? image : null;
    }

    public static Bitmap? OpenBackdrop(byte[]? data)
    {
        if (data is not { Length: > 0 and <= MaxStoredBytes })
            return null;

        Bitmap? backdrop = null;
        try
        {
            using var stream = new MemoryStream(data, writable: false);
            using var image = Image.FromStream(stream);
            int edge = image.Width;
            if (image.RawFormat.Guid != ImageFormat.Png.Guid || edge != image.Height || edge > MaxEdge)
                return null;

            backdrop = new Bitmap(edge, edge, PixelFormat.Format32bppPArgb);
            using var graphics = Graphics.FromImage(backdrop);
            using var attributes = new ImageAttributes();
            attributes.SetColorMatrix(new ColorMatrix
            {
                Matrix00 = .72f,
                Matrix11 = .72f,
                Matrix22 = .72f,
                Matrix33 = .65f
            });
            graphics.DrawImage(image, new Rectangle(0, 0, edge, edge), 0, 0, edge, edge, GraphicsUnit.Pixel, attributes);
            return backdrop;
        }
        catch (Exception error) when (IsImageError(error))
        {
            backdrop?.Dispose();
            return null;
        }
    }

    private static bool IsImageError(Exception error) => error is ArgumentException or ExternalException or OutOfMemoryException;
}
