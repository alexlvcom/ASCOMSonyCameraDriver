using System.Reflection;
using System.IO;
using System.Runtime.Loader;
using System.Diagnostics;
using System.ComponentModel.Composition;
using System.ComponentModel.Composition.Hosting;
using NINA.Equipment.Interfaces;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Equipment.Equipment.MyCamera;
using NINA.Equipment.Model;
using NINA.Profile.Interfaces;
using NINA.Image.Interfaces;
using NINA.Image.ImageData;
using NINA.WPF.Base.Interfaces.Mediator;
using Newtonsoft.Json.Linq;
using NINA.Image.FileFormat;
using NINA.Core.Model;
using NinaSonyIso;

internal static class Program {
    static int Main(string[] args) {
        string nina = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "N.I.N.A. - Nighttime Imaging 'N' Astronomy");
        AssemblyLoadContext.Default.Resolving += (context, name) => {
            string path = Path.Combine(nina, name.Name + ".dll");
            return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
        };
        try { Run(args.Contains("--camera"), args.Length >= 2 && args[0] == "--arw" ? args[1] : null, args.Contains("--cfitsio")).GetAwaiter().GetResult(); return 0; }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    static async Task Run(bool cameraTest, string? arwFile, bool cfitsio) {
        var values = new[] { "AUTO", "50", "64", "80", "100", "125", "160", "200", "250", "320", "400", "500", "640", "800", "1000", "1250", "1600", "2000", "2500", "3200", "4000", "5000", "6400", "8000", "10000", "12800", "16000", "20000", "25600", "32000", "40000", "51200", "64000", "80000", "102400", "128000" };
        var map = new IsoMap(values);
        Check(map.ToIndex(2500) == 18 && map.ToIso(18) == 2500 && map.ToIndex(128000) == 35, "ISO/index mapping failed");
        Check(map.ToIndex(0) == 0 && map.ToIso(0) == 0, "AUTO mapping failed");
        Check(new IsoMap(new[] { "ISO AUTO", "ISO 2500" }).ToIso(1) == 2500, "Prefixed labels failed");
        bool invalid = false;
        try { map.ToIndex(18); } catch (ArgumentOutOfRangeException) { invalid = true; }
        Check(invalid, "Old numeric indexes must not become an unsupported ISO");
        invalid = false;
        try { new IsoMap(new[] { "AUTO", "0" }); } catch (InvalidOperationException) { invalid = true; }
        Check(invalid, "Ambiguous ISO list accepted");
        var cameraInterface = typeof(SonyIsoCamera).GetInterfaceMap(typeof(ICamera));
        foreach (string member in new[] { "get_Gain", "set_Gain", "get_Gains", "get_GainMin", "get_GainMax", "StartExposure", "WaitUntilExposureIsReady", "DownloadExposure" }) {
            int index = Array.FindIndex(cameraInterface.InterfaceMethods, x => x.Name == member);
            Check(index >= 0 && cameraInterface.TargetMethods[index].DeclaringType == typeof(SonyIsoCamera), "NINA interface bypasses ISO adapter: " + member);
        }
        var deviceInterface = typeof(SonyIsoCamera).GetInterfaceMap(typeof(IDevice));
        foreach (string member in new[] { "Connect", "get_Id" }) {
            int index = Array.FindIndex(deviceInterface.InterfaceMethods, x => x.Name == member);
            Check(index >= 0 && deviceInterface.TargetMethods[index].DeclaringType == typeof(SonyIsoCamera), "NINA device interface bypasses ISO adapter: " + member);
        }
        Console.WriteLine("PASS: ISO 0..128000 mapping, AUTO, invalid/ambiguous values and NINA interface dispatch.");
        // PluginLoader imports the NON-generic MEF contract. Exporting only
        // IEquipmentProvider<ICamera> silently loads a manifest with no cameras.
        using (var catalog = new TypeCatalog(typeof(SonyIsoProvider)))
        using (var container = new CompositionContainer(catalog)) {
            var dependencies = new CompositionBatch();
            dependencies.AddExportedValue(DispatchProxy.Create<IProfileService, ProfileProxy>());
            dependencies.AddExportedValue(DispatchProxy.Create<IExposureDataFactory, UnusedDependencyProxy>());
            container.Compose(dependencies);
            var providers = container.GetExportedValues<IEquipmentProvider>().ToArray();
            Check(providers.Length == 1 && providers[0] is IEquipmentProvider<ICamera>, "NINA PluginLoader did not discover the camera provider");
            var cameras = ((IEquipmentProvider<ICamera>)providers[0]).GetEquipment();
            Check(cameras.Count == 1 && cameras[0].Id == SonyIsoCamera.EquipmentId && cameras[0].DisplayName == "Sony Mirrorless Camera", "Camera chooser entry missing or has the wrong identity");
            var converter = new NINA.Core.Utility.Converters.IntListToTextBlockListConverter();
            Check(cameras[0].Gains is List<int>, "NINA UI converter requires a concrete List<int>");
            converter.Convert(cameras[0].Gains, typeof(object), null, System.Globalization.CultureInfo.InvariantCulture);
            ((IDisposable)cameras[0]).Dispose();
        }
        Console.WriteLine("PASS: NINA's non-generic MEF import discovers the Sony ISO camera chooser entry.");
        var formatFStop = typeof(SonyIsoCamera).GetMethod("TryFormatFStop", BindingFlags.NonPublic | BindingFlags.Static)!;
        object?[] fstopArgs = { "2.8", "" };
        Check((bool)formatFStop.Invoke(null, fstopArgs)! && (string)fstopArgs[1]! == "F2.8", "Sony aperture formatting failed");
        foreach (string unknown in new[] { "", "0", "655.35", "manual" }) {
            fstopArgs = new object?[] { unknown, "" };
            Check(!(bool)formatFStop.Invoke(null, fstopArgs)!, "Unknown aperture was accepted: " + unknown);
        }
        var sample = JObject.Parse("{\"Sony:RAWFileType\":\"Lossless Compressed RAW\",\"SubIFD:BitsPerSample\":14,\"ExifIFD:FocalLength\":\"150.0 mm\",\"ExifIFD:FNumber\":2.8,\"ExifIFD:ISO\":2500,\"Sony:VignettingCorrection\":\"Off\",\"SubIFD:DistortionCorrection\":\"Off\",\"SubIFD:ChromaticAberrationCorrection\":\"Auto\",\"Sony:Custom\":[\"Δ\",\"O'Neil\",42]}");
        var tags = SonyArwMetadata.Parse(sample);
        Check(tags["$$SONY_RAW_TYPE$$"] == "LosslessCompressed" && tags["$$SONY_RAW_BITS$$"] == "14"
            && tags["$$SONY_FOCAL_LENGTH$$"] == "150mm" && tags["$$SONY_FSTOP$$"] == "F2.8"
            && tags["$$SONY_SHADING_CORRECTION$$"] == "Off" && tags["$$SONY_CA_CORRECTION$$"] == "Auto"
            && tags["$$SONY_DISTORTION_CORRECTION$$"] == "Off", "Sony ARW metadata mapping failed");
        SonyArwMetadata.AddRawPeak(tags, "8192/12000");
        Check(tags["$$SONY_HISTOGRAM_PEAK_ADU$$"] == "8192" && tags["$$SONY_HISTOGRAM_PEAK_PCT$$"] == "50.0", "RAW histogram peak mapping failed");
        var fitsMetadata = new ImageMetaData();
        SonyFitsMetadata.Add(fitsMetadata, "DSC01234.ARW", "F2.8", tags, sample);
        TestSonyFits(fitsMetadata, sample);
        if (cfitsio) {
            string path = Path.Combine(Path.GetTempPath(), "sony-fits-" + Guid.NewGuid().ToString("N") + ".fits");
            try {
                var native = new NINA.Image.FileFormat.FITS.CFitsioFITS(path, new ushort[] { 1, 2, 3, 4 }, 2, 2,
                    NINA.Image.FileFormat.FITS.CfitsioNative.COMPRESSION.NOCOMPRESS);
                try { native.PopulateHeaderCards(fitsMetadata); } finally { native.Close(); }
                CheckSonyFitsCards(File.ReadAllBytes(path), sample);
                Console.WriteLine("PASS: CFITSIO round-tripped the Sony metadata archive.");
            } finally { File.Delete(path); }
        }
        if (arwFile != null) {
            byte[] header = new byte[262144];
            using (var stream = File.OpenRead(arwFile)) stream.ReadExactly(header);
            var actualTags = await SonyArwMetadata.FromHeaderAsync(header, CancellationToken.None);
            var actual = SonyArwMetadata.Parse(actualTags);
            Check(actual.ContainsKey("$$SONY_RAW_TYPE$$") && actual.ContainsKey("$$SONY_RAW_BITS$$"),
                "Actual ARW header metadata missing");
            Console.WriteLine("PASS: actual Sony ARW header " + string.Join(", ", actual.Select(x => x.Key + "=" + x.Value)));
            Console.WriteLine($"PASS: extracted {actualTags.Count} EXIF and MakerNotes tags from ARW.");
        }
        await TestJpegSave();
        await TestSonyIsoPattern();
        if (!cameraTest) return;

        IProfileService profiles = DispatchProxy.Create<IProfileService, ProfileProxy>();
        var profile = new NINA.Profile.Profile();
        profile.CameraSettings.BitDepth = 14;
        ((ProfileProxy)(object)profiles).Profile = profile;
        ICamera camera = new SonyIsoCamera(profiles, DispatchProxy.Create<IExposureDataFactory, ExposureFactoryProxy>());
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try {
            Check(await camera.Connect(timeout.Token), "Sony ISO connection failed");
            Console.WriteLine("NINA camera=" + camera.Name + " id=" + camera.Id + " ISO list=" + string.Join(",", camera.Gains));
            Check(camera.Gains.Contains(2500) && camera.Gains.Contains(3200), "Actual camera ISO list missing expected values");
            new NINA.Core.Utility.Converters.IntListToTextBlockListConverter().Convert(camera.Gains, typeof(object), null, System.Globalization.CultureInfo.InvariantCulture);
            camera.ReadoutModeForNormalImages = 0;
            foreach (var test in new[] { (Type: "LIGHT", Iso: 2500, Width: 8660, Bayered: true) }) {
                camera.Gain = test.Iso;
                var sequence = new CaptureSequence { ExposureTime = 1, ImageType = test.Type, Gain = test.Iso };
                var timer = Stopwatch.StartNew();
                camera.StartExposure(sequence);
                await ((AscomCamera)camera).WaitUntilExposureIsReady(timeout.Token);
                var image = (Array)((AscomCamera)camera).ImageArray;
                Check(image.Rank == 2 && image.GetLength(0) == test.Width, "NINA adapter returned wrong image layout");
                Check(camera.Gain == test.Iso, $"Camera ISO readback differs: actual={camera.Gain} requested={test.Iso}");
                Check((camera.SensorType != NINA.Core.Enum.SensorType.Monochrome) == test.Bayered, "Wrong Bayer metadata");
                var exposure = await camera.DownloadExposure(timeout.Token);
                Check(SonyIsoPlugin.OriginalFilenames.TryGetValue(exposure.MetaData, out string? original) && original!.Length > 0,
                    "NINA adapter did not receive Sony filename");
                if (test.Bayered) {
                    Check(SonyIsoPlugin.RawMetadata.TryGetValue(exposure.MetaData, out var rawTags)
                        && rawTags!.ContainsKey("$$SONY_RAW_TYPE$$") && rawTags.ContainsKey("$$SONY_RAW_BITS$$"),
                        "NINA adapter did not receive RAW metadata");
                    var fitsKeys = exposure.MetaData.GenericHeaders.Select(header => header.Key).ToHashSet();
                    Check(fitsKeys.IsSupersetOf(new[] { "SONYFILE", "SONYISO", "SONYBITS", "SONYRAWT", "SONY0001" }),
                        "Live exposure is missing Sony FITS metadata");
                    Console.WriteLine("NINA RAW metadata: " + string.Join(", ", rawTags!.Select(x => x.Key + "=" + x.Value)));
                    var rawImage = DispatchProxy.Create<IImageData, MetaDataProxy>();
                    var rawProxy = (MetaDataProxy)(object)rawImage;
                    rawProxy.Data = exposure.MetaData;
                    rawProxy.Patterns = new ImagePatterns();
                    rawProxy.Patterns.Set("$$GAIN$$", test.Iso);
                    var rendered = DispatchProxy.Create<IRenderedImage, RenderedImageProxy>();
                    ((RenderedImageProxy)(object)rendered).Raw = rawImage;
                    var saveArgs = new BeforeFinalizeImageSavedEventArgs(rendered);
                    var saveHook = typeof(SonyIsoPlugin).GetMethod("SetFilenamePattern", BindingFlags.NonPublic | BindingFlags.Static)!;
                    await (Task)saveHook.Invoke(null, new object?[] { null, saveArgs })!;
                    var patterns = saveArgs.Patterns.ToDictionary(x => x.Key, x => x.Value);
                    Check(patterns["$$SONY_FSTOP$$"] == (rawTags!.TryGetValue("$$SONY_FSTOP$$", out string? capturedStop) ? capturedStop : "")
                        && patterns["$$SONY_FOCAL_LENGTH$$"] == (rawTags.TryGetValue("$$SONY_FOCAL_LENGTH$$", out string? capturedFocal) ? capturedFocal : "")
                        && patterns["$$SONY_RAW_BITS$$"] == "14"
                        && patterns["$$SONY_ISO$$"] == test.Iso.ToString(), "NINA save event lost Sony capture variables");
                    Console.WriteLine("PASS: NINA save event received F-stop, focal length and RAW bit depth.");
                }
                Console.WriteLine($"PASS NINA adapter: {test.Type} ISO={camera.Gain} ASCOM readout={camera.ReadoutMode} image={image.GetLength(0)}x{image.GetLength(1)} seconds={timer.Elapsed.TotalSeconds:F3}");
                image = null!;
                GC.Collect();
            }
        } finally { camera.Disconnect(); ((IDisposable)camera).Dispose(); }
    }

    static void TestSonyFits(ImageMetaData metadata, JObject expected) {
        var fits = new NINA.Image.FileFormat.FITS.FITS(new ushort[] { 1, 2, 3, 4 }, 2, 2);
        using var stream = new MemoryStream();
        fits.PopulateHeaderCards(metadata);
        fits.Write(stream);
        CheckSonyFitsCards(stream.ToArray(), expected);
        Console.WriteLine("PASS: Sony fields and the full metadata export survived writing a FITS file.");
    }

    static void CheckSonyFitsCards(byte[] file, JObject expected) {
        string bytes = System.Text.Encoding.ASCII.GetString(file);
        var cards = Enumerable.Range(0, bytes.Length / 80).Select(i => bytes.Substring(i * 80, 80))
            .TakeWhile(card => !card.StartsWith("END     ")).Where(card => card.StartsWith("SONY", StringComparison.Ordinal))
            .ToDictionary(card => card[..8].TrimEnd());
        Check(cards["SONYISO"].Contains("2500") && cards["SONYFILE"].Contains("DSC01234.ARW"), "FITS lost Sony capture fields");
        string encoded = string.Concat(cards.Where(card => card.Key.StartsWith("SONY") && int.TryParse(card.Key[4..], out _))
            .OrderBy(card => card.Key).Select(card => card.Value.Split('\'')[1].TrimEnd()));
        var recovered = JObject.Parse(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(encoded)));
        Check(JToken.DeepEquals(expected, recovered), "FITS truncated the Sony metadata archive");
    }

    static async Task TestSonyIsoPattern() {
        var image = DispatchProxy.Create<IImageData, MetaDataProxy>();
        var proxy = (MetaDataProxy)(object)image;
        proxy.Data = new ImageMetaData();
        var rendered = DispatchProxy.Create<IRenderedImage, RenderedImageProxy>();
        ((RenderedImageProxy)(object)rendered).Raw = image;
        var saveHook = typeof(SonyIsoPlugin).GetMethod("SetFilenamePattern", BindingFlags.NonPublic | BindingFlags.Static)!;
        foreach (var (gain, sony, expected) in new[] { ("2500", false, ""), ("2500", true, "2500"), ("0", true, "0") }) {
            proxy.Data = new ImageMetaData();
            proxy.Patterns = new ImagePatterns();
            proxy.Patterns.Set("$$GAIN$$", gain);
            if (sony) SonyIsoPlugin.SonyExposures.GetOrCreateValue(proxy.Data);
            var args = new BeforeFinalizeImageSavedEventArgs(rendered);
            await (Task)saveHook.Invoke(null, new object?[] { null, args })!;
            Check(args.Patterns.Single(pattern => pattern.Key == "$$SONY_ISO$$").Value == expected,
                "SONY_ISO did not mirror the Sony frame's GAIN pattern");
        }
        Console.WriteLine("PASS: SONY_ISO mirrors GAIN for Sony frames, including AUTO, and stays empty for other cameras.");
    }

    static async Task TestJpegSave() {
        string directory = Path.Combine(Path.GetTempPath(), "SonyIso-save-test-" + Guid.NewGuid().ToString("N"));
        byte[] bytes = {0xff,0xd8,1,2,3,4,0xff,0xd9};
        IImageData inner = DispatchProxy.Create<IImageData, SaveProxy>();
        var jpeg = new SnapshotImageData(inner, bytes, false);
        var info = new FileSaveInfo { FilePath = directory, FilePattern = "Snapshot/test", FileType = NINA.Core.Enum.FileTypeEnum.FITS };
        string first = await jpeg.SaveToDisk(info, CancellationToken.None, false);
        info.FilePattern = "Snapshot/$$SONY_FILENAME$$";
        string named = await jpeg.SaveToDisk(info, CancellationToken.None, false,
            new[] { new ImagePattern("$$SONY_FILENAME$$", "Sony filename") { Value = "DSC01234" } });
        Check(Path.GetFileName(named) == "DSC01234.jpg", "JPEG snapshot save dropped the filename pattern");
        info.FilePattern = "Snapshot/$$SONY_FSTOP$$";
        string apertureNamed = await jpeg.SaveToDisk(info, CancellationToken.None, false,
            new[] { new ImagePattern("$$SONY_FSTOP$$", "Sony aperture") { Value = "F2.8" } });
        Check(Path.GetFileName(apertureNamed) == "F2.8.jpg", "JPEG snapshot save dropped the aperture pattern");
        info.FilePattern = "Snapshot/test";
        string second = await jpeg.SaveToDisk(info, CancellationToken.None, false);
        Check(first.EndsWith(".jpg") && first != second, "JPEG naming or collision handling failed");
        Check(File.ReadAllBytes(first).SequenceEqual(bytes) && File.ReadAllBytes(second).SequenceEqual(bytes), "Original JPEG bytes changed");
        Check(!Directory.GetFiles(directory, "*.fits", SearchOption.AllDirectories).Any(), "Snapshot produced a FITS");
        Check(info.FileType == NINA.Core.Enum.FileTypeEnum.FITS, "JPEG snapshot changed the normal file format");
        string forced = await jpeg.SaveToDisk(info, CancellationToken.None, true);
        Check(forced == "explicit-format-export" && ((SaveProxy)(object)inner).ExplicitExports == 1, "Explicit export was intercepted");
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        bool rejected = false;
        try { await jpeg.SaveToDisk(info, cancelled.Token, false); } catch (OperationCanceledException) { rejected = true; }
        Check(rejected && !Directory.GetFiles(directory,"*.tmp",SearchOption.AllDirectories).Any(), "Cancelled save left a partial file");
        IExposureData exposure = DispatchProxy.Create<IExposureData, ExposureProxy>();
        ((ExposureProxy)(object)exposure).Image = inner;
        var wrapped = new SnapshotExposureData(exposure, bytes, false);
        Check(await wrapped.ToImageData(null!, CancellationToken.None) is SnapshotImageData, "Exposure conversion lost JPEG saving");
        byte[] heif = { 0, 0, 0, 16, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'h', (byte)'e', (byte)'i', (byte)'x', 0, 0, 0, 0 };
        var heifExposure = SnapshotExposureData.FromDataUri(exposure, "data:image/heif;base64," + Convert.ToBase64String(heif));
        var heifImage = await heifExposure.ToImageData(null!, CancellationToken.None);
        string heifPath = await heifImage.SaveToDisk(info, CancellationToken.None, false);
        string heifCollision = await heifImage.SaveToDisk(info, CancellationToken.None, false);
        Check(heifPath.EndsWith(".HIF") && heifCollision.EndsWith("_1.HIF") && File.ReadAllBytes(heifPath).SequenceEqual(heif), "Original HEIF save or collision handling failed");
        Console.WriteLine("PASS: HEIF snapshot preserves its original bytes and .HIF extension.");
        Console.WriteLine("PASS: original JPEG bytes, .jpg paths, collisions, cancellation, no FITS, unchanged global format and explicit export.");
    }
}

public class ProfileProxy : DispatchProxy {
    public IProfile? Profile { get; set; }
    protected override object? Invoke(MethodInfo? method, object?[]? args) {
        if (method?.Name == "get_ActiveProfile") return Profile;
        if (method?.Name.StartsWith("add_") == true || method?.Name.StartsWith("remove_") == true) return null;
        throw new NotSupportedException("Unexpected profile call: " + method?.Name);
    }
}

public class UnusedDependencyProxy : DispatchProxy {
    protected override object? Invoke(MethodInfo? method, object?[]? args) =>
        throw new NotSupportedException("Equipment discovery must not call exposure factory: " + method?.Name);
}

public class ExposureFactoryProxy : DispatchProxy {
    protected override object? Invoke(MethodInfo? method, object?[]? args) {
        if (method?.Name == "CreateFlipped2DExposureData")
            return new Flipped2DExposureData((Array)args![0]!, (int)args[1]!, (bool)args[2]!, (ImageMetaData)args[3]!, null!, false);
        throw new NotSupportedException("Unexpected exposure factory call: " + method?.Name);
    }
}

public class MetaDataProxy : DispatchProxy {
    public ImageMetaData? Data;
    public ImagePatterns? Patterns;
    protected override object? Invoke(MethodInfo? method, object?[]? args) {
        if (method?.Name == "get_MetaData") return Data;
        if (method?.Name == "GetImagePatterns") return Patterns;
        throw new NotSupportedException("Unexpected raw image call: " + method?.Name);
    }
}

public class RenderedImageProxy : DispatchProxy {
    public IImageData? Raw;
    protected override object? Invoke(MethodInfo? method, object?[]? args) {
        if (method?.Name == "get_RawImageData") return Raw;
        throw new NotSupportedException("Unexpected rendered image call: " + method?.Name);
    }
}

public class SaveProxy : DispatchProxy {
    public int ExplicitExports;
    protected override object? Invoke(MethodInfo? method, object?[]? args) {
        if (method?.Name == "GetImagePatterns") return new ImagePatterns();
        if (method?.Name == "SaveToDisk") { ExplicitExports++; return Task.FromResult("explicit-format-export"); }
        throw new NotSupportedException("Unexpected image call: " + method?.Name);
    }
}
public class ExposureProxy : DispatchProxy {
    public IImageData? Image;
    protected override object? Invoke(MethodInfo? method, object?[]? args) {
        if (method?.Name == "ToImageData") return Task.FromResult(Image!);
        throw new NotSupportedException("Unexpected exposure call: " + method?.Name);
    }
}
