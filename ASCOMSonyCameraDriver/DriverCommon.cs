using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Globalization;

using ASCOM.Utilities;
using Microsoft.Win32;

namespace ASCOM.SonyMirrorless
{
    public class SonyProfile
    {
        public bool UsingCameraLens = false;
        public string LensId = "";
        public bool HandsOffFocus = false;
    }

    class DriverCommon
    {
        private static Version version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
        public static string DriverVersion = string.Format(CultureInfo.InvariantCulture, "{0}.{1}.{2}.{3}", version.Major, version.Minor, version.Build, version.Revision);

        public static string FocuserDriverName = "Sony Lens Focuser";
        public static string FocuserDriverId = "ASCOM.SonyMirrorless.Focuser";
        public static string FocuserDriverDescription = FocuserDriverName;
        public static string FocuserDriverInfo = $"Focuser  that allows connection to a camera-controlled autofocus lens. Help/Support: <retrodotkiwi@gmail.com>. Version: {DriverVersion}";

        public static SonyProfile Settings = new SonyProfile();
        private static TraceLogger Logger = new TraceLogger("", "SonyMirrorless");

        internal static SonyCamera Camera => ASCOM.SonyMirrorless.Camera.camera;
        internal static bool CameraConnected => Camera != null && Camera.Connected;

        public static void LogFocuserMessage(string identifier, string message, params object[] args)
        {
            var msg = string.Format(message, args);
            Logger.LogMessage($"[focuser] {identifier}", msg);
        }

        private const string LensIdKey = "Lens ID";
        private const string EnabledKey = "Using Camera Lens";

        internal const string Sony50150NearInfinity = "Sony\\SEL50150GM-150mm-NearInfinity";
        internal const string Sony400NearInfinity = "Sony\\SEL400F45GM-NearInfinity";

        internal static bool IsNearInfinityLens(string id) =>
            id == Sony50150NearInfinity || id == Sony400NearInfinity;

        private static string LensRegistryPath(string id) =>
            @"HKEY_CURRENT_USER\Software\retro.kiwi\SonyMTPCamera.dll\Lenses" + "\\" + id;

        public static void ReadProfile()
        {
            using (var profile = new Profile { DeviceType = "Focuser" })
            {
                if (!profile.IsRegistered(FocuserDriverId)) return;
                Settings.LensId = profile.GetValue(FocuserDriverId, LensIdKey, "", "");
                Settings.UsingCameraLens = Convert.ToBoolean(profile.GetValue(FocuserDriverId, EnabledKey, "", "false"));
                Settings.HandsOffFocus = Settings.LensId.Length != 0 && !IsNearInfinityLens(Settings.LensId) &&
                    Convert.ToInt32(Registry.GetValue(LensRegistryPath(Settings.LensId), "Hands Off", 0)) != 0;
            }
        }

        public static void WriteProfile()
        {
            using (var profile = new Profile { DeviceType = "Focuser" })
            {
                if (!profile.IsRegistered(FocuserDriverId)) return;
                profile.WriteValue(FocuserDriverId, LensIdKey, Settings.LensId);
                profile.WriteValue(FocuserDriverId, EnabledKey, Settings.UsingCameraLens.ToString());
                if (Settings.LensId.Length != 0 && !IsNearInfinityLens(Settings.LensId))
                    Registry.SetValue(LensRegistryPath(Settings.LensId), "Hands Off", Settings.HandsOffFocus ? 1 : 0);
            }
        }
    }
}
