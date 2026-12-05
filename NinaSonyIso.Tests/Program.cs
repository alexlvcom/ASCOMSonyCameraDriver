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
        try { Run(args.Contains("--camera")).GetAwaiter().GetResult(); return 0; }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    static async Task Run(bool cameraTest) {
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
        foreach (string member in new[] { "get_Gain", "set_Gain", "get_Gains", "get_GainMin", "get_GainMax", "StartExposure", "DownloadExposure" }) {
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
            Check(cameras.Count == 1 && cameras[0].Id == SonyIsoCamera.EquipmentId && cameras[0].DisplayName == "Sony Mirrorless (ISO)", "Camera chooser entry missing or has the wrong identity");
            var converter = new NINA.Core.Utility.Converters.IntListToTextBlockListConverter();
            Check(cameras[0].Gains is List<int>, "NINA UI converter requires a concrete List<int>");
            converter.Convert(cameras[0].Gains, typeof(object), null, System.Globalization.CultureInfo.InvariantCulture);
            ((IDisposable)cameras[0]).Dispose();
        }
        Console.WriteLine("PASS: NINA's non-generic MEF import discovers the Sony ISO camera chooser entry.");
        await TestJpegSave();
        if (!cameraTest) return;

        IProfileService profiles = DispatchProxy.Create<IProfileService, ProfileProxy>();
        var profile = new NINA.Profile.Profile();
        profile.CameraSettings.BitDepth = 14;
        ((ProfileProxy)(object)profiles).Profile = profile;
        ICamera camera = new SonyIsoCamera(profiles, null!);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try {
            Check(await camera.Connect(timeout.Token), "Sony ISO connection failed");
            Console.WriteLine("NINA camera=" + camera.Name + " id=" + camera.Id + " ISO list=" + string.Join(",", camera.Gains));
            Check(camera.Gains.Contains(2500) && camera.Gains.Contains(3200), "Actual camera ISO list missing expected values");
            new NINA.Core.Utility.Converters.IntListToTextBlockListConverter().Convert(camera.Gains, typeof(object), null, System.Globalization.CultureInfo.InvariantCulture);
            camera.ReadoutModeForSnapImages = 1;
            camera.ReadoutModeForNormalImages = 0;
            foreach (var test in new[] { (Type: "SNAPSHOT", Iso: 3200, Width: 8640, Bayered: false), (Type: "LIGHT", Iso: 2500, Width: 8660, Bayered: true) }) {
                camera.Gain = test.Iso;
                var sequence = new CaptureSequence { ExposureTime = 2, ImageType = test.Type, Gain = test.Iso };
                var timer = Stopwatch.StartNew();
                camera.StartExposure(sequence);
                await ((AscomCamera)camera).WaitUntilExposureIsReady(timeout.Token);
                var image = (Array)((AscomCamera)camera).ImageArray;
                Check(image.Rank == 2 && image.GetLength(0) == test.Width, "NINA adapter returned wrong image layout");
                Check(camera.Gain == test.Iso, $"Camera ISO readback differs: actual={camera.Gain} requested={test.Iso}");
                Check((camera.SensorType != NINA.Core.Enum.SensorType.Monochrome) == test.Bayered, "Wrong Bayer metadata");
                Console.WriteLine($"PASS NINA adapter: {test.Type} ISO={camera.Gain} ASCOM readout={camera.ReadoutMode} image={image.GetLength(0)}x{image.GetLength(1)} seconds={timer.Elapsed.TotalSeconds:F3}");
                image = null!;
                GC.Collect();
            }
        } finally { camera.Disconnect(); ((IDisposable)camera).Dispose(); }
    }

    static async Task TestJpegSave() {
        string directory = Path.Combine(Path.GetTempPath(), "SonyIso-save-test-" + Guid.NewGuid().ToString("N"));
        byte[] bytes = {0xff,0xd8,1,2,3,4,0xff,0xd9};
        IImageData inner = DispatchProxy.Create<IImageData, SaveProxy>();
        var jpeg = new JpegSnapshotData(inner, bytes);
        var info = new FileSaveInfo { FilePath = directory, FilePattern = "Snapshot/test", FileType = NINA.Core.Enum.FileTypeEnum.FITS };
        string first = await jpeg.SaveToDisk(info, CancellationToken.None, false);
        info.FilePattern = "Snapshot/$$SONY_FILENAME$$";
        string named = await jpeg.SaveToDisk(info, CancellationToken.None, false,
            new[] { new ImagePattern("$$SONY_FILENAME$$", "Sony filename") { Value = "DSC01234" } });
        Check(Path.GetFileName(named) == "DSC01234.jpg", "JPEG snapshot save dropped the filename pattern");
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
        var wrapped = new JpegExposureData(exposure, bytes);
        Check(await wrapped.ToImageData(null!, CancellationToken.None) is JpegSnapshotData, "Exposure conversion lost JPEG saving");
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
