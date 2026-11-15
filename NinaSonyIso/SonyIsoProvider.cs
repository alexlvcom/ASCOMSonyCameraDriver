using System.ComponentModel.Composition;
using NINA.Equipment.Interfaces;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Image.Interfaces;
using NINA.Profile.Interfaces;
using NINA.Core.Utility;

namespace NinaSonyIso;

[Export(typeof(IEquipmentProvider))]
public sealed class SonyIsoProvider : IEquipmentProvider<ICamera> {
    private readonly IProfileService profiles;
    private readonly IExposureDataFactory exposures;
    [ImportingConstructor]
    public SonyIsoProvider(IProfileService profiles, IExposureDataFactory exposures) {
        this.profiles = profiles;
        this.exposures = exposures;
    }
    public string Name => "Sony ISO";
    public IList<ICamera> GetEquipment() {
        ICamera camera = new SonyIsoCamera(profiles, exposures);
        Logger.Info($"Sony ISO camera chooser entry: {camera.DisplayName} id={camera.Id}");
        return new[] { camera };
    }
}
