using System.Globalization;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NINA.Image.ImageData;

namespace NinaSonyIso;

internal static class SonyFitsMetadata {
    internal static void Add(ImageMetaData metadata, string? filename, string? fstop,
        IReadOnlyDictionary<string, string> patterns, JObject tags) {
        var headers = metadata.GenericHeaders;
        string? Pattern(string name) => patterns.TryGetValue("$$SONY_" + name + "$$", out string? value) ? value : null;

        void WriteText(string key, string? value, string comment) {
            if (string.IsNullOrWhiteSpace(value)) return;
            // FITS cards are ASCII. The complete original values are in the archive.
            string ascii = new(value.Select(c => c is >= ' ' and <= '~' && c != '\'' ? c : '?').Take(60).ToArray());
            headers.Add(new StringMetaDataHeader(key, ascii, comment));
        }
        void WriteInt(string key, string? value, string comment) {
            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number))
                headers.Add(new IntMetaDataHeader(key, number, comment));
        }
        void WriteNumber(string key, string? value, string comment) {
            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number))
                headers.Add(new DoubleMetaDataHeader(key, number, comment));
        }

        WriteText("SONYFILE", filename, "Original camera filename");
        WriteInt("SONYISO", SonyArwMetadata.GetTag(tags, "ExifIFD:ISO"), "ISO reported in camera EXIF");
        WriteNumber("SONYFNUM", (Pattern("FSTOP") ?? fstop)?.TrimStart('F'), "Lens f-number");
        WriteNumber("SONYFOCL", Pattern("FOCAL_LENGTH")?.Replace("mm", ""), "Actual focal length in mm");
        WriteText("SONYRAWT", Pattern("RAW_TYPE"), "Sony RAW compression type");
        WriteInt("SONYBITS", Pattern("RAW_BITS"), "ARW bits per sample");
        WriteText("SONYSHAD", Pattern("SHADING_CORRECTION"), "Lens shading correction");
        WriteText("SONYCHRM", Pattern("CA_CORRECTION"), "Chromatic aberration correction");
        WriteText("SONYDIST", Pattern("DISTORTION_CORRECTION"), "Lens distortion correction");
        WriteInt("SONYPKAD", Pattern("HISTOGRAM_PEAK_ADU"), "RAW histogram peak in ADU");
        WriteNumber("SONYPKPC", Pattern("HISTOGRAM_PEAK_PCT"), "RAW histogram peak in percent");

        foreach (var (key, tag, comment) in new[] {
            ("SONYMODL", "IFD0:Model", "Camera model"),
            ("SONYLENS", "ExifIFD:LensModel", "Lens model"),
            ("SONYEXPM", "Sony:ExposureMode", "Exposure mode"),
            ("SONYWBAL", "Sony:WhiteBalance", "White balance"),
            ("SONYFOCM", "Sony:FocusMode", "Focus mode"),
            ("SONYIBIS", "Sony:ImageStabilization", "Image stabilization"),
            ("SONYLNR", "Sony:LongExposureNoiseReduction", "Long exposure noise reduction"),
            ("SONYHNR", "Sony:HighISONoiseReduction", "High ISO noise reduction"),
            ("SONYLFMW", "Sony:LensFirmwareVersion", "Lens firmware version")
        }) WriteText(key, SonyArwMetadata.GetTag(tags, tag), comment);

        if (!tags.HasValues) return;
        // Encode without truncating tag names, long values, non-ASCII text, or arrays.
        string encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(tags.ToString(Formatting.None)));
        const int charsPerCard = 64;
        int chunks = (encoded.Length + charsPerCard - 1) / charsPerCard;
        if (chunks > 9999) return;
        headers.Add(new StringMetaDataHeader("SONYENC", "BASE64-UTF8-JSON", "Sony EXIF and MakerNotes export"));
        headers.Add(new IntMetaDataHeader("SONYCNT", chunks, "Number of Sony metadata cards"));
        for (int i = 0; i < chunks; i++) {
            int offset = i * charsPerCard;
            string key = "SONY" + (i + 1).ToString("D4", CultureInfo.InvariantCulture);
            headers.Add(new StringMetaDataHeader(key, encoded.Substring(offset, Math.Min(charsPerCard, encoded.Length - offset)), ""));
        }
    }
}
