using SkiaSharp;

namespace GradeDesk.Core;

public static class PhotoValidator
{
    public const int MaxBytes = 2 * 1024 * 1024;
    public const string Limits = "PNG or JPEG, up to 2 MiB, 4096 pixels per side and 12 megapixels.";

    public static async Task<byte[]> ReadAsync(Stream stream)
    {
        var buffer = new byte[MaxBytes + 1];
        var count = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false);
        var photo = buffer[..count];
        Validate(photo);
        return photo;
    }

    public static void Validate(byte[] photo)
    {
        if (photo.Length is 0 or > MaxBytes) throw new DeskException(Limits);
        using var data = SKData.CreateCopy(photo);
        using var codec = SKCodec.Create(data);
        if (codec == null || codec.EncodedFormat is not (SKEncodedImageFormat.Png or SKEncodedImageFormat.Jpeg))
            throw new DeskException("Invalid image. " + Limits);
        var info = codec.Info;
        if (info.Width is < 1 or > 4096 || info.Height is < 1 or > 4096 ||
            info.Width * info.Height > 12_000_000 || codec.FrameCount > 1)
            throw new DeskException("Select a smaller still image. " + Limits);

        ReadOnlySpan<byte> end = codec.EncodedFormat == SKEncodedImageFormat.Png
            ? [73, 69, 78, 68, 174, 66, 96, 130] : [255, 217];
        using var bitmap = new SKBitmap(info.Width, info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        if (!photo.AsSpan().EndsWith(end) || codec.GetPixels(bitmap.Info, bitmap.GetPixels()) != SKCodecResult.Success)
            throw new DeskException("This image is damaged or incomplete. Choose another file.");
    }
}
