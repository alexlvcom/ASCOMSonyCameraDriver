using System.IO;
using NINA.Core.Utility;
using NINA.Core.Utility.Notification;
using NINA.Equipment.Equipment.MyCamera;
using NINA.Equipment.Interfaces;
using NINA.Image.Interfaces;
using NINA.Profile.Interfaces;
using NINA.Equipment.Model;
using Newtonsoft.Json.Linq;

namespace NinaSonyIso;

// Reimplement ICamera's gain members. All capture, RAW and preview readout, geometry,
// bit depth and download behavior stays in N.I.N.A.'s installed ASCOM adapter.
public sealed class SonyIsoCamera : AscomCamera, ICamera {
    public const string EquipmentId = "SonyISO:ASCOM.SonyMirrorless.Camera";
    private IsoMap? isoMap;
    private List<int> isoValues = new();
    private readonly IProfileService profiles;
    private bool previewSnapshot;
    private const string ChooserName = "Sony Mirrorless Camera";
    private string cameraName = ChooserName;
    public SonyIsoCamera(IProfileService profiles, IExposureDataFactory exposures)
        : base("ASCOM.SonyMirrorless.Camera", "Sony Mirrorless Camera", profiles, exposures) { this.profiles = profiles; }

    string IDevice.Id => EquipmentId;
    string IDevice.Name => cameraName;
    public new string DisplayName => ChooserName;
    string IDevice.Category => "Sony ISO";
    // NINA's WPF converter casts IList<int> to List<int>.
    public new IList<int> Gains => isoValues;
    public new int GainMin => Gains.Count == 0 ? 0 : Gains.Min();
    public new int GainMax => Gains.Count == 0 ? 0 : Gains.Max();
    public new int Gain {
        get => Connected && isoMap != null ? isoMap.ToIso(device.Gain) : -1;
        set {
            if (!Connected || isoMap == null) throw new InvalidOperationException("Connect the Sony ISO camera first.");
            short index = isoMap.ToIndex(value);
            device.Gain = index;
            Logger.Info($"Sony ISO selected ISO={value} ASCOM gain index={index}");
            RaisePropertyChanged(nameof(Gain));
        }
    }

    public new async Task<bool> Connect(CancellationToken token) {
        isoMap = null;
        isoValues = new List<int>();
        if (!await base.Connect(token)) return false;
        try {
            try {
                string name = device.Action("Sony.GetCameraName", "");
                if (!string.IsNullOrWhiteSpace(name)) cameraName = name;
            } catch (ASCOM.ActionNotImplementedException) {
                // Older Sony drivers still support ISO selection.
            }
            RaisePropertyChanged(nameof(Name));
            isoMap = new IsoMap(device.Gains.Cast<object>().Select(x => x.ToString()!));
            isoValues = isoMap.Values.ToList();
            profiles.ActiveProfile.CameraSettings.Id = EquipmentId;
            Logger.Info("Sony ISO available values: " + string.Join(", ", isoMap.Values));
            RaisePropertyChanged(nameof(Gains));
            RaisePropertyChanged(nameof(GainMin));
            RaisePropertyChanged(nameof(GainMax));
            RaisePropertyChanged(nameof(Gain));
            return true;
        } catch (Exception ex) {
            base.Disconnect();
            Logger.Error(ex);
            Notification.ShowError("Sony ISO: " + ex.Message);
            return false;
        }
    }

    public new void StartExposure(CaptureSequence sequence) {
        previewSnapshot = false;
        base.StartExposure(sequence);
        previewSnapshot = sequence.ImageType == CaptureSequence.ImageTypes.SNAPSHOT && ReadoutMode == 1;
    }

    public new async Task WaitUntilExposureIsReady(CancellationToken token) {
        using (token.Register(AbortExposure)) {
            // N.I.N.A. caches false when an ASCOM ImageReady check throws. Read
            // the device directly so a failed capture ends with the actual error.
            while (true) {
                token.ThrowIfCancellationRequested();
                if (device.ImageReady) break;
                await Task.Delay(100, token).ConfigureAwait(false);
            }
        }
        await base.WaitUntilExposureIsReady(token).ConfigureAwait(false);
    }

    public new async Task<IExposureData> DownloadExposure(CancellationToken token) {
        IExposureData exposure = await base.DownloadExposure(token);
        if (exposure == null) return exposure!;
        token.ThrowIfCancellationRequested();
        SonyIsoPlugin.SonyExposures.GetOrCreateValue(exposure.MetaData);
        string? originalFilename = null;
        string? reportedFStop = null;
        var captureTags = new JObject();
        var raw = new Dictionary<string, string>();
        try {
            string filename = device.Action("Sony.GetLastFilename", "");
            string? stem = GetFilenameStem(filename);
            if (stem != null) {
                originalFilename = filename;
                SonyIsoPlugin.OriginalFilenames.AddOrUpdate(exposure.MetaData, stem);
                Logger.Info($"Sony original filename: {filename}");
            } else {
                Logger.Debug($"Sony capture returned no usable filename: '{filename}'");
            }
        } catch (ASCOM.ActionNotImplementedException) {
            // Older versions of the driver can still capture images.
        }
        try {
            string fstop = device.Action("Sony.GetFStop", "");
            if (TryFormatFStop(fstop, out string formatted)) {
                reportedFStop = formatted;
                SonyIsoPlugin.FStops.AddOrUpdate(exposure.MetaData, formatted);
                Logger.Info($"Sony lens aperture: {formatted}");
            }
        } catch (ASCOM.ActionNotImplementedException) {
            // Older drivers do not expose aperture.
        }
        try {
            string encodedHeader = device.Action("Sony.GetLastRawHeader", "");
            if (!string.IsNullOrEmpty(encodedHeader)) {
                captureTags = await SonyArwMetadata.FromHeaderAsync(Convert.FromBase64String(encodedHeader), token);
                raw = SonyArwMetadata.Parse(captureTags);
                try {
                    SonyArwMetadata.AddRawPeak(raw, device.Action("Sony.GetLastRawPeak", ""));
                } catch (ASCOM.ActionNotImplementedException) { }
                SonyIsoPlugin.RawMetadata.AddOrUpdate(exposure.MetaData, raw);
                if (raw.TryGetValue("$$SONY_FSTOP$$", out string? capturedFStop))
                    SonyIsoPlugin.FStops.AddOrUpdate(exposure.MetaData, capturedFStop);
            }
        } catch (ASCOM.ActionNotImplementedException) {
            // Older native libraries do not provide the capture's ARW header.
        } catch (Exception ex) when (ex is not OperationCanceledException) {
            Logger.Error(ex);
        }
        SonyFitsMetadata.Add(exposure.MetaData, originalFilename, reportedFStop, raw, captureTags);
        if (!previewSnapshot) return exposure;
        try {
            string data = device.Action("Sony.GetLastPreview", "");
            return SnapshotExposureData.FromDataUri(exposure, data);
        } catch (ASCOM.ActionNotImplementedException) {
            byte[] jpeg = Convert.FromBase64String(device.Action("Sony.GetLastJpeg", ""));
            return new SnapshotExposureData(exposure, jpeg, false);
        }
    }

    internal static string? GetFilenameStem(string? filename) {
        if (string.IsNullOrEmpty(filename) || filename.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return null;
        string stem = Path.GetFileNameWithoutExtension(filename);
        return string.IsNullOrWhiteSpace(stem) ? null : stem;
    }

    internal static bool TryFormatFStop(string? value, out string formatted) {
        formatted = "";
        if (!double.TryParse(value, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out double number) ||
            double.IsNaN(number) || double.IsInfinity(number) || number < 0.5 || number > 128)
            return false;
        formatted = "F" + number.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        return true;
    }

    public new void Disconnect() {
        base.Disconnect();
        isoMap = null;
        isoValues = new List<int>();
        cameraName = ChooserName;
        RaisePropertyChanged(nameof(Name));
    }
}
