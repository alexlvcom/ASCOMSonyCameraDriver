using System.IO;
using System.Windows.Media.Imaging;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Image.FileFormat;
using NINA.Image.ImageData;
using NINA.Image.Interfaces;
using Nito.AsyncEx;

namespace NinaSonyIso;

// Only JPEG SNAPSHOT exposures reach this wrapper. Science images retain the
// original IImageData and NINA's normal FITS/XISF saving behavior.
public sealed class JpegSnapshotData : IImageData {
    private readonly IImageData inner;
    private readonly byte[] jpeg;
    public JpegSnapshotData(IImageData inner, byte[] jpeg) { this.inner = inner; this.jpeg = jpeg; }
    public IImageArray Data => inner.Data;
    public ImageProperties Properties => inner.Properties;
    public AsyncLazy<IImageStatistics> Statistics => inner.Statistics;
    public void SetImageStatistics(IImageStatistics value) => inner.SetImageStatistics(value);
    public IStarDetectionAnalysis StarDetectionAnalysis { get => inner.StarDetectionAnalysis; set => inner.StarDetectionAnalysis = value; }
    public ImageMetaData MetaData => inner.MetaData;
    public IRenderedImage RenderImage() => inner.RenderImage();
    public BitmapSource RenderBitmapSource() => inner.RenderBitmapSource();
    public ImagePatterns GetImagePatterns() => inner.GetImagePatterns();
    public Task<string> SaveToDisk(FileSaveInfo info, CancellationToken token, bool forceFileType) => SaveToDisk(info, token, forceFileType, null!);
    public async Task<string> SaveToDisk(FileSaveInfo info, CancellationToken token, bool forceFileType, IList<ImagePattern> customPatterns) {
        // Explicit exports may still request a scientific image format.
        if (forceFileType) return await inner.SaveToDisk(info, token, true, customPatterns);
        token.ThrowIfCancellationRequested();
        var patterns = GetImagePatterns();
        if (customPatterns != null) foreach (var item in customPatterns) patterns.Add(item);
        string relative = patterns.GetImageFileString(info.FilePattern);
        string path = Path.Combine(info.FilePath, relative + ".jpg");
        string? directory = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(directory)) throw new IOException("No JPEG snapshot destination directory.");
        Directory.CreateDirectory(directory);
        // Write in the destination filesystem, then atomically publish. A
        // cancelled or failed write never replaces an existing capture.
        string temporary = Path.Combine(directory, ".sony-snapshot-" + Guid.NewGuid().ToString("N") + ".tmp");
        try {
            await File.WriteAllBytesAsync(temporary, jpeg, token);
            token.ThrowIfCancellationRequested();
            for (int suffix = 0; ; suffix++) {
                string destination = suffix == 0 ? path : Path.Combine(directory, Path.GetFileNameWithoutExtension(path) + "_" + suffix + ".jpg");
                try { File.Move(temporary, destination); Logger.Info($"Saved original Sony JPEG snapshot: {destination} ({jpeg.Length} bytes)"); return destination; }
                catch (IOException) when (File.Exists(destination)) { }
            }
        } finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    [Obsolete("Legacy N.I.N.A. save compatibility.")]
    public Task<string> PrepareSave(FileSaveInfo info, CancellationToken token) => inner.PrepareSave(info, token);
    [Obsolete("Legacy N.I.N.A. save compatibility.")]
    public string FinalizeSave(string file, string pattern, IList<ImagePattern> customPatterns) => inner.FinalizeSave(file, pattern, customPatterns);
}
