using System.Collections.ObjectModel;
using System.Globalization;

namespace NinaSonyIso;

public sealed class IsoMap {
    public ReadOnlyCollection<int> Values { get; }

    public IsoMap(IEnumerable<string> ascomLabels) {
        var values = ascomLabels.Select(Parse).ToArray();
        if (values.Length == 0 || values.Length > short.MaxValue || values.Distinct().Count() != values.Length)
            throw new InvalidOperationException("The Sony driver did not provide a unique ISO list.");
        Values = Array.AsReadOnly(values);
    }

    public short ToIndex(int iso) {
        int index = Values.IndexOf(iso);
        if (index < 0)
            throw new ArgumentOutOfRangeException(nameof(iso), iso, "Select an ISO number from the Sony ISO list. Old ASCOM gain indexes must be changed to ISO values in saved sequences.");
        return checked((short)index);
    }

    public int ToIso(int index) => index >= 0 && index < Values.Count ? Values[index] : -1;

    private static int Parse(string label) {
        string value = label.Trim();
        if (value.StartsWith("ISO", StringComparison.OrdinalIgnoreCase)) value = value[3..].Trim();
        if (value.Equals("AUTO", StringComparison.OrdinalIgnoreCase)) return 0;
        if (!uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out uint raw))
            throw new InvalidOperationException("Unrecognized Sony ISO label: " + label);
        if (raw == 0x00ffffff) return 0;
        return checked((int)raw);
    }
}
