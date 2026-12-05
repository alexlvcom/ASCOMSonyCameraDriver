using System.ComponentModel.Composition;
using NINA.Core.Model;
using NINA.Image.ImageData;
using NINA.Plugin.Interfaces;
using NINA.WPF.Base.Interfaces.Mediator;
using NINA.WPF.Base.Interfaces.ViewModel;
using System.Runtime.CompilerServices;
using NINA.Plugin.ManifestDefinition;

namespace NinaSonyIso;

[Export(typeof(IPluginManifest))]
public sealed class SonyIsoPlugin : PluginManifest, IPluginManifest {
    private const string FilenameKey = "$$SONY_FILENAME$$";
    private const string FilenameDescription = "Original Sony capture filename without the extension";
    internal static readonly ConditionalWeakTable<ImageMetaData, string> OriginalFilenames = new();
    private readonly IImageSaveMediator imageSave;

    [ImportingConstructor]
    public SonyIsoPlugin(IOptionsVM options, IImageSaveMediator imageSave) {
        this.imageSave = imageSave;
        Name = "Sony ISO";
        Identifier = "a6c54b70-5a46-4496-a185-a843a84ee261";
        Version = new PluginVersion("1.2.1.0");
        MinimumApplicationVersion = new PluginVersion("3.2.0.9001");
        Author = "alexlvcom";
        Homepage = Repository = "https://github.com/alexlvcom/ASCOMSonyCameraDriver";
        License = "MPL-2.0";
        LicenseURL = "https://www.mozilla.org/MPL/2.0/";
        Tags = new[] { "Camera", "Sony", "ISO", "ASCOM" };
        Descriptions = new PluginDescription {
            ShortDescription = "Select real Sony ISO numbers in N.I.N.A.'s Gain fields.",
            LongDescription = "Adds Sony Mirrorless (ISO) to the camera list. Gain values are actual ISO numbers; 0 means AUTO. Uses the installed Sony ASCOM driver. Existing saved sequences must be changed from ASCOM gain indexes to ISO numbers. RAW/JPEG readout modes remain available."
        };
        options.AddImagePattern(FilenamePattern("DSC01234"));
        imageSave.BeforeFinalizeImageSaved += SetFilenamePattern;
    }

    private static ImagePattern FilenamePattern(string value) =>
        new(FilenameKey, FilenameDescription, "Camera") { Value = value };

    private static Task SetFilenamePattern(object sender, BeforeFinalizeImageSavedEventArgs args) {
        OriginalFilenames.TryGetValue(args.Image.RawImageData.MetaData, out string? filename);
        args.AddImagePattern(FilenamePattern(filename ?? ""));
        return Task.CompletedTask;
    }

    Task IPluginManifest.Teardown() {
        imageSave.BeforeFinalizeImageSaved -= SetFilenamePattern;
        return base.Teardown();
    }
}
