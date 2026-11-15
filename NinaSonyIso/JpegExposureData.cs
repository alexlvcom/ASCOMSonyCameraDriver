using NINA.Core.Model;
using NINA.Image.ImageData;
using NINA.Image.Interfaces;
using System.IO;

namespace NinaSonyIso;

public sealed class JpegExposureData : IExposureData {
    private readonly IExposureData inner;
    private readonly byte[] jpeg;
    public JpegExposureData(IExposureData inner, byte[] jpeg) {
        this.inner = inner;
        this.jpeg = jpeg;
        if (jpeg.Length < 4 || jpeg[0] != 0xff || jpeg[1] != 0xd8 || jpeg[^2] != 0xff || jpeg[^1] != 0xd9)
            throw new InvalidDataException("The driver did not return a complete JPEG snapshot.");
    }
    public int BitDepth => inner.BitDepth;
    public ImageMetaData MetaData => inner.MetaData;
    public async Task<IImageData> ToImageData(IProgress<ApplicationStatus> progress, CancellationToken token) =>
        new JpegSnapshotData(await inner.ToImageData(progress, token), jpeg);
}
