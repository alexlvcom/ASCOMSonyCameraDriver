using System.ComponentModel.Composition;
using System.Collections.Specialized;
using NINA.Core.Model;
using NINA.Image.ImageData;
using NINA.Plugin.Interfaces;
using NINA.WPF.Base.Interfaces.Mediator;
using NINA.WPF.Base.Interfaces.ViewModel;
using System.Runtime.CompilerServices;
using NINA.Plugin.ManifestDefinition;
using NINA.Equipment.Interfaces.Mediator;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using NINA.Core.Utility;
using NINA.Profile.Interfaces;

namespace NinaSonyIso;

[Export(typeof(IPluginManifest))]
public sealed class SonyIsoPlugin : PluginManifest, IPluginManifest {
    private const string FilenameKey = "$$SONY_FILENAME$$";
    private const string FStopKey = "$$SONY_FSTOP$$";
    private const string IsoKey = "$$SONY_ISO$$";
    private const string FilenameDescription = "Original Sony capture filename without the extension";
    internal static readonly ConditionalWeakTable<ImageMetaData, string> OriginalFilenames = new();
    internal static readonly ConditionalWeakTable<ImageMetaData, string> FStops = new();
    internal static readonly ConditionalWeakTable<ImageMetaData, object> SonyExposures = new();
    internal static readonly ConditionalWeakTable<ImageMetaData, Dictionary<string, string>> RawMetadata = new();
    internal static readonly (string Key, string Description, string Preview)[] RawPatterns = {
        ("$$SONY_FOCAL_LENGTH$$", "Actual Sony focal length at capture", "150mm"),
        ("$$SONY_RAW_TYPE$$", "Sony RAW compression type", "LosslessCompressed"),
        ("$$SONY_RAW_BITS$$", "Sony RAW bit depth", "14"),
        ("$$SONY_SHADING_CORRECTION$$", "Sony lens shading correction", "Off"),
        ("$$SONY_CA_CORRECTION$$", "Sony chromatic aberration correction", "Off"),
        ("$$SONY_DISTORTION_CORRECTION$$", "Sony lens distortion correction", "Off")
        ,("$$SONY_HISTOGRAM_PEAK_ADU$$", "Mode of the decoded RAW image histogram in ADU", "8192")
        ,("$$SONY_HISTOGRAM_PEAK_PCT$$", "RAW histogram peak as percent of the RAW value range", "50.0")
    };
    private readonly IImageSaveMediator imageSave;
    private readonly ICameraMediator cameraMediator;
    private readonly IProfileService profiles;

    [ImportingConstructor]
    public SonyIsoPlugin(IOptionsVM options, IImageSaveMediator imageSave, ICameraMediator cameraMediator, IProfileService profiles) {
        this.imageSave = imageSave;
        this.cameraMediator = cameraMediator;
        this.profiles = profiles;
        Name = "Sony Mirrorless Camera";
        Identifier = "a6c54b70-5a46-4496-a185-a843a84ee261";
        Version = new PluginVersion("1.3.1.0");
        MinimumApplicationVersion = new PluginVersion("3.2.0.9001");
        Author = "alexlvcom";
        Homepage = Repository = "https://github.com/alexlvcom/ASCOMSonyCameraDriver";
        License = "MPL-2.0";
        LicenseURL = "https://www.mozilla.org/MPL/2.0/";
        Tags = new[] { "Camera", "Sony", "ISO", "ASCOM" };
        Descriptions = new PluginDescription {
            ShortDescription = "Sony camera naming, capture metadata and real ISO values in N.I.N.A.",
            LongDescription = "Adds Sony Mirrorless to the camera list. Gain values are actual ISO numbers; 0 means AUTO. File patterns include original Sony filename, aperture and RAW capture metadata when available. Uses the installed Sony ASCOM driver."
        };
        options.AddImagePattern(FilenamePattern("DSC01234"));
        options.AddImagePattern(FStopPattern("F2.8"));
        options.AddImagePattern(IsoPattern("2500"));
        foreach (var pattern in RawPatterns)
            options.AddImagePattern(new ImagePattern(pattern.Key, pattern.Description, "Camera") { Value = pattern.Preview });
        imageSave.BeforeFinalizeImageSaved += SetFilenamePattern;
        cameraMediator.Connected += RefreshDefaultGain;
    }

    private static ImagePattern FilenamePattern(string value) =>
        new(FilenameKey, FilenameDescription, "Camera") { Value = value };

    private static ImagePattern FStopPattern(string value) =>
        new(FStopKey, "Sony lens aperture, if reported by the camera", "Camera") { Value = value };

    private static ImagePattern IsoPattern(string value) =>
        new(IsoKey, "Sony ISO for this exposure (same value as GAIN)", "Camera") { Value = value };

    private static Task SetFilenamePattern(object sender, BeforeFinalizeImageSavedEventArgs args) {
        var image = args.Image.RawImageData;
        string? iso = SonyExposures.TryGetValue(image.MetaData, out _)
            ? image.GetImagePatterns().Items.FirstOrDefault(pattern => pattern.Key == "$$GAIN$$")?.Value
            : null;
        args.AddImagePattern(IsoPattern(iso ?? ""));
        OriginalFilenames.TryGetValue(args.Image.RawImageData.MetaData, out string? filename);
        args.AddImagePattern(FilenamePattern(filename ?? ""));
        FStops.TryGetValue(args.Image.RawImageData.MetaData, out string? fstop);
        args.AddImagePattern(FStopPattern(fstop ?? ""));
        RawMetadata.TryGetValue(args.Image.RawImageData.MetaData, out Dictionary<string, string>? raw);
        foreach (var pattern in RawPatterns)
            args.AddImagePattern(new ImagePattern(pattern.Key, pattern.Description, "Camera") {
                Value = raw != null && raw.TryGetValue(pattern.Key, out string? value) ? value : ""
            });
        return Task.CompletedTask;
    }

    Task IPluginManifest.Teardown() {
        imageSave.BeforeFinalizeImageSaved -= SetFilenamePattern;
        cameraMediator.Connected -= RefreshDefaultGain;
        return base.Teardown();
    }

    private Task RefreshDefaultGain(object sender, EventArgs args) {
        var camera = cameraMediator.GetInfo();
        if (camera.DeviceId != SonyIsoCamera.EquipmentId || Application.Current == null)
            return Task.CompletedTask;

        // The ItemsSource changes on reconnect. Refresh the selection after WPF
        // has rebuilt the list, even when the profile's gain value did not change.
        _ = Application.Current.Dispatcher.InvokeAsync(() => {
            if (Application.Current.MainWindow is { } window)
                RefreshDefaultGainSelector(window);
        }, DispatcherPriority.ContextIdle);
        return Task.CompletedTask;
    }

    private void RefreshDefaultGainSelector(DependencyObject node) {
        if (node is ComboBox selector &&
            BindingOperations.GetBinding(selector, ComboBox.SelectedValueProperty)?.Path?.Path == "DefaultGain" &&
            BindingOperations.GetBinding(selector, ComboBox.ItemsSourceProperty)?.Path?.Path == "Cam.Gains") {
            selector.GetBindingExpression(ComboBox.ItemsSourceProperty)?.UpdateTarget();
            if (selector.HasItems) {
                RestoreDefaultGain(selector);
            } else {
                var items = (INotifyCollectionChanged)selector.Items;
                void StopWaiting() {
                    items.CollectionChanged -= GainsChanged;
                    selector.Unloaded -= ViewUnloaded;
                }
                void ViewUnloaded(object sender, RoutedEventArgs args) => StopWaiting();
                void GainsChanged(object? sender, NotifyCollectionChangedEventArgs args) {
                    if (!selector.HasItems) return;
                    StopWaiting();
                    _ = selector.Dispatcher.InvokeAsync(() => RestoreDefaultGain(selector), DispatcherPriority.ContextIdle);
                }
                items.CollectionChanged += GainsChanged;
                selector.Unloaded += ViewUnloaded;
            }
            return;
        }

        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            RefreshDefaultGainSelector(VisualTreeHelper.GetChild(node, i));
    }

    private void RestoreDefaultGain(ComboBox selector) {
        if (cameraMediator.GetInfo().DeviceId != SonyIsoCamera.EquipmentId ||
            profiles.ActiveProfile.CameraSettings.Gain is not int defaultGain) return;
        int index = selector.Items.IndexOf(defaultGain);
        var binding = selector.GetBindingExpression(ComboBox.SelectedValueProperty);
        if (index < 0 || selector.SelectedIndex == index || binding == null) return;
        Validation.ClearInvalid(binding);
        binding.UpdateTarget();
        if (selector.SelectedIndex != index)
            selector.SetCurrentValue(ComboBox.SelectedIndexProperty, index);
        Logger.Info($"Sony Default gain after reconnect: {selector.SelectedValue}");
    }
}
