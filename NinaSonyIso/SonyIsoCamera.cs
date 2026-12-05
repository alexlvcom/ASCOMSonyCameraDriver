using System.IO;
using NINA.Core.Utility;
using NINA.Core.Utility.Notification;
using NINA.Equipment.Equipment.MyCamera;
using NINA.Equipment.Interfaces;
using NINA.Image.Interfaces;
using NINA.Profile.Interfaces;
using NINA.Equipment.Model;

namespace NinaSonyIso;

// Reimplement ICamera's gain members. All capture, RAW/JPEG readout, geometry,
// bit depth and download behavior stays in N.I.N.A.'s installed ASCOM adapter.
public sealed class SonyIsoCamera : AscomCamera, ICamera {
    public const string EquipmentId = "SonyISO:ASCOM.SonyMirrorless.Camera";
    private IsoMap? isoMap;
    private List<int> isoValues = new();
    private readonly IProfileService profiles;
    private bool jpegSnapshot;
    public SonyIsoCamera(IProfileService profiles, IExposureDataFactory exposures)
        : base("ASCOM.SonyMirrorless.Camera", "Sony Mirrorless (ISO)", profiles, exposures) { this.profiles = profiles; }

    string IDevice.Id => EquipmentId;
    string IDevice.Name => "Sony Mirrorless (ISO)";
    string IDevice.DisplayName => "Sony Mirrorless (ISO)";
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
        jpegSnapshot = false;
        base.StartExposure(sequence);
        jpegSnapshot = sequence.ImageType == CaptureSequence.ImageTypes.SNAPSHOT && ReadoutMode == 1;
    }

    public new async Task<IExposureData> DownloadExposure(CancellationToken token) {
        IExposureData exposure = await base.DownloadExposure(token);
        if (exposure == null) return exposure!;
        token.ThrowIfCancellationRequested();
        try {
            string filename = device.Action("Sony.GetLastFilename", "");
            string? stem = GetFilenameStem(filename);
            if (stem != null) {
                SonyIsoPlugin.OriginalFilenames.AddOrUpdate(exposure.MetaData, stem);
                Logger.Info($"Sony original filename: {filename}");
            } else {
                Logger.Debug($"Sony capture returned no usable filename: '{filename}'");
            }
        } catch (ASCOM.ActionNotImplementedException) {
            // Older versions of the driver can still capture images.
        }
        if (!jpegSnapshot) return exposure;
        byte[] jpeg = Convert.FromBase64String(device.Action("Sony.GetLastJpeg", ""));
        Logger.Info($"Sony ISO snapshot retains original JPEG: {jpeg.Length} bytes");
        return new JpegExposureData(exposure, jpeg);
    }

    internal static string? GetFilenameStem(string? filename) {
        if (string.IsNullOrEmpty(filename) || filename.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return null;
        string stem = Path.GetFileNameWithoutExtension(filename);
        return string.IsNullOrWhiteSpace(stem) ? null : stem;
    }

    public new void Disconnect() { base.Disconnect(); isoMap = null; isoValues = new List<int>(); }
}
