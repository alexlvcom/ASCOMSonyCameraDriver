using NINA.Core.Model;
using NINA.Image.ImageData;
using NINA.Image.Interfaces;
using System.IO;

namespace NinaSonyIso;

public sealed class SnapshotExposureData : IExposureData {
    private const string HeifPrefix = "data:image/heif;base64,";
    private const string JpegPrefix = "data:image/jpeg;base64,";
    private readonly IExposureData inner;
    private readonly byte[] bytes;
    private readonly bool heif;

    public SnapshotExposureData(IExposureData inner, byte[] bytes, bool heif) {
        this.inner = inner;
        this.bytes = bytes;
        this.heif = heif;
        bool valid = heif
            ? bytes.Length >= 16 && bytes.AsSpan(4, 4).SequenceEqual("ftyp"u8)
            : bytes.Length >= 4 && bytes[0] == 0xff && bytes[1] == 0xd8 && bytes[^2] == 0xff && bytes[^1] == 0xd9;
        if (!valid) throw new InvalidDataException($"The driver did not return a valid {(heif ? "HEIF" : "JPEG")} snapshot.");
    }

    internal static SnapshotExposureData FromDataUri(IExposureData inner, string data) {
        if (data.StartsWith(HeifPrefix, StringComparison.Ordinal))
            return new SnapshotExposureData(inner, Convert.FromBase64String(data[HeifPrefix.Length..]), true);
        if (data.StartsWith(JpegPrefix, StringComparison.Ordinal))
            return new SnapshotExposureData(inner, Convert.FromBase64String(data[JpegPrefix.Length..]), false);
        throw new InvalidDataException("The driver returned an unknown snapshot format.");
    }

    public int BitDepth => inner.BitDepth;
    public ImageMetaData MetaData => inner.MetaData;
    public async Task<IImageData> ToImageData(IProgress<ApplicationStatus> progress, CancellationToken token) =>
        new SnapshotImageData(await inner.ToImageData(progress, token), bytes, heif);
}
