using System.Diagnostics;
using System.Globalization;
using System.IO;
using Newtonsoft.Json.Linq;

namespace NinaSonyIso;

internal static class SonyArwMetadata {
    internal static async Task<JObject> FromHeaderAsync(byte[] header, CancellationToken token) {
        var empty = new JObject();
        if (header.Length < 1024 || header.Length > 262144) return empty;
        string? executable = FindExifTool();
        if (executable == null) return empty;
        string file = Path.Combine(Path.GetTempPath(), "sony-metadata-" + Guid.NewGuid().ToString("N") + ".arw");
        try {
            await File.WriteAllBytesAsync(file, header, token);
            using var process = new Process();
            process.StartInfo = new ProcessStartInfo(executable) {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (string arg in new[] { "-q", "-q", "-j", "-G1:4", "-a", "-s",
                "-EXIF:all", "-MakerNotes:all", file })
                process.StartInfo.ArgumentList.Add(arg);
            process.Start();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            try {
                string json = await process.StandardOutput.ReadToEndAsync(timeout.Token);
                await process.WaitForExitAsync(timeout.Token);
                if (process.ExitCode != 0) return empty;
                var image = JArray.Parse(json).FirstOrDefault() as JObject ?? empty;
                image.Remove("SourceFile");
                return image;
            } catch (OperationCanceledException) when (!token.IsCancellationRequested) {
                if (!process.HasExited) process.Kill(true);
                return empty;
            } catch {
                if (!process.HasExited) process.Kill(true);
                throw;
            }
        } finally {
            try { File.Delete(file); } catch (IOException) { }
        }
    }

    internal static Dictionary<string, string> Parse(JObject image) {
        var result = new Dictionary<string, string>();
        string? Get(string name) => GetTag(image, name);

        string? rawType = Get("Sony:RAWFileType");
        if (!string.IsNullOrWhiteSpace(rawType)) {
            string value = rawType.Replace(" RAW", "", StringComparison.OrdinalIgnoreCase).Replace(" ", "");
            if (value is "Uncompressed" or "Compressed" or "LosslessCompressed")
                result["$$SONY_RAW_TYPE$$"] = value;
        }
        if (int.TryParse(Get("SubIFD:BitsPerSample"), NumberStyles.None, CultureInfo.InvariantCulture, out int bits)
            && bits is 8 or 12 or 14 or 16)
            result["$$SONY_RAW_BITS$$"] = bits.ToString(CultureInfo.InvariantCulture);

        string? focal = Get("ExifIFD:FocalLength") ?? Get("Sony:FocalLength");
        if (focal != null) {
            string number = focal.Replace(" mm", "", StringComparison.OrdinalIgnoreCase).Trim();
            if (double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out double mm)
                && mm > 0 && mm <= 2000)
                result["$$SONY_FOCAL_LENGTH$$"] = mm.ToString("0.##", CultureInfo.InvariantCulture) + "mm";
        }
        if (SonyIsoCamera.TryFormatFStop(Get("ExifIFD:FNumber"), out string fstop))
            result["$$SONY_FSTOP$$"] = fstop;

        AddCorrection(result, "$$SONY_SHADING_CORRECTION$$", Get("Sony:VignettingCorrection") ?? Get("SubIFD:VignettingCorrection"));
        AddCorrection(result, "$$SONY_CA_CORRECTION$$", Get("SubIFD:ChromaticAberrationCorrection"));
        AddCorrection(result, "$$SONY_DISTORTION_CORRECTION$$", Get("SubIFD:DistortionCorrection"));
        return result;
    }

    internal static string? GetTag(JObject image, string name) {
        var tag = image[name];
        if (tag == null) {
            int colon = name.IndexOf(':');
            string prefix = name[..(colon + 1)] + "Copy";
            string suffix = name[colon..];
            tag = image.Properties().FirstOrDefault(property =>
                property.Name.StartsWith(prefix, StringComparison.Ordinal) &&
                property.Name.EndsWith(suffix, StringComparison.Ordinal))?.Value;
        }
        return tag is JValue value ? value.ToString(CultureInfo.InvariantCulture) : null;
    }

    internal static void AddRawPeak(Dictionary<string, string> values, string? reading) {
        string[] parts = (reading ?? "").Split('/');
        if (parts.Length != 2 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int peak)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int maximum)
            || peak <= 0 || maximum < peak || maximum > 65535) return;
        values["$$SONY_HISTOGRAM_PEAK_ADU$$"] = peak.ToString(CultureInfo.InvariantCulture);
        if (values.TryGetValue("$$SONY_RAW_BITS$$", out string? bitText)
            && int.TryParse(bitText, out int bits)) {
            int range = (1 << bits) - 1;
            if (maximum > range) range = 65535; // LibRaw can scale camera samples to 16 bits.
            values["$$SONY_HISTOGRAM_PEAK_PCT$$"] = (100.0 * peak / range).ToString("0.0", CultureInfo.InvariantCulture);
        }
    }

    private static void AddCorrection(Dictionary<string, string> result, string key, string? value) {
        if (value == null) return;
        if (value.StartsWith("Off", StringComparison.OrdinalIgnoreCase)) result[key] = "Off";
        else if (value.StartsWith("Auto", StringComparison.OrdinalIgnoreCase)) result[key] = "Auto";
        else if (value.StartsWith("On", StringComparison.OrdinalIgnoreCase)) result[key] = "On";
    }

    private static string? FindExifTool() {
        string local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", "ExifTool", "ExifTool.exe");
        if (File.Exists(local)) return local;
        foreach (string folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)) {
            if (string.IsNullOrWhiteSpace(folder)) continue;
            string candidate = Path.Combine(folder, "exiftool.exe");
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }
}
