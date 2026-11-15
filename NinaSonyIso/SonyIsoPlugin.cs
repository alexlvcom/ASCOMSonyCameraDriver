using System.ComponentModel.Composition;
using NINA.Plugin.Interfaces;
using NINA.Plugin.ManifestDefinition;

namespace NinaSonyIso;

[Export(typeof(IPluginManifest))]
public sealed class SonyIsoPlugin : PluginManifest {
    public SonyIsoPlugin() {
        Name = "Sony ISO";
        Identifier = "a6c54b70-5a46-4496-a185-a843a84ee261";
        Version = new PluginVersion("1.1.0.0");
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
    }
}
