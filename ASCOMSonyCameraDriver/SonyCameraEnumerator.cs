using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using System.Collections;

namespace ASCOM.SonyMirrorless
{
    public class SonyCameraEnumerator : SonyCommon
    {
        public ArrayList Cameras
        {
            get
            {
                ArrayList result = new ArrayList();
                Stopwatch countSw = Stopwatch.StartNew();
                UInt32 count = GetPortableDeviceCount();
                DiagnosticLog.Write(String.Format("Enumerate.Cameras GetPortableDeviceCount={0} elapsedMs={1}", count, countSw.ElapsedMilliseconds));
                UInt32 hr;
                PortableDeviceInfo portableDeviceInfo = new PortableDeviceInfo();

                for (UInt32 iter = 0; iter < count; iter++)
                {
                    hr = GetPortableDeviceInfo(iter, ref portableDeviceInfo);

                    if (hr == ERROR_SUCCESS)
                    {
                        Stopwatch openSw = Stopwatch.StartNew();
                        UInt32 handle = OpenDevice(portableDeviceInfo.id);
                        DiagnosticLog.Write(String.Format("Enumerate.Cameras[{0}] OpenDevice valid={1} elapsedMs={2}", iter, handle != INVALID_HANDLE_VALUE, openSw.ElapsedMilliseconds));

                        if (handle != INVALID_HANDLE_VALUE)
                        {
                            DeviceInfo info = new DeviceInfo()
                            {
                                Version = 1
                            };

                            Stopwatch infoSw = Stopwatch.StartNew();
                            hr = GetDeviceInfo(handle, ref info);
                            DiagnosticLog.Write(String.Format("Enumerate.Cameras[{0}] GetDeviceInfo hr=0x{1:X8} elapsedMs={2}", iter, hr, infoSw.ElapsedMilliseconds));

                            if (hr == ERROR_SUCCESS)
                            {
                                result.Add(new SonyCamera(info));
                            }

                            Stopwatch closeSw = Stopwatch.StartNew();
                            CloseDevice(handle);
                            DiagnosticLog.Write(String.Format("Enumerate.Cameras[{0}] CloseDevice elapsedMs={1}", iter, closeSw.ElapsedMilliseconds));
                        }
                    }
                }

                return result;
            }
        }

        internal SonyCamera OpenCameraByDisplayName(string displayName)
        {
            Stopwatch countSw = Stopwatch.StartNew();
            UInt32 count = GetPortableDeviceCount();
            DiagnosticLog.Write(String.Format("Connect.OpenByName GetPortableDeviceCount={0} elapsedMs={1}", count, countSw.ElapsedMilliseconds));
            PortableDeviceInfo portableDeviceInfo = new PortableDeviceInfo();

            for (UInt32 iter = 0; iter < count; iter++)
            {
                UInt32 hr = GetPortableDeviceInfo(iter, ref portableDeviceInfo);
                if (hr != ERROR_SUCCESS) continue;

                Stopwatch openSw = Stopwatch.StartNew();
                UInt32 handle = OpenDevice(portableDeviceInfo.id);
                DiagnosticLog.Write(String.Format("Connect.OpenByName[{0}] OpenDevice valid={1} elapsedMs={2}", iter, handle != INVALID_HANDLE_VALUE, openSw.ElapsedMilliseconds));
                if (handle == INVALID_HANDLE_VALUE) continue;

                DeviceInfo info = new DeviceInfo() { Version = 1 };
                Stopwatch infoSw = Stopwatch.StartNew();
                hr = GetDeviceInfo(handle, ref info);
                DiagnosticLog.Write(String.Format("Connect.OpenByName[{0}] GetDeviceInfo hr=0x{1:X8} elapsedMs={2}", iter, hr, infoSw.ElapsedMilliseconds));

                if (hr == ERROR_SUCCESS && SonyCamera.FormatDisplayName(info) == displayName)
                {
                    DiagnosticLog.Write(String.Format("Connect.OpenByName[{0}] matched='{1}' keepingOpenHandle={2}", iter, displayName, handle));
                    return new SonyCamera(info, handle);
                }

                Stopwatch closeSw = Stopwatch.StartNew();
                CloseDevice(handle);
                DiagnosticLog.Write(String.Format("Connect.OpenByName[{0}] CloseDevice elapsedMs={1}", iter, closeSw.ElapsedMilliseconds));
            }

            return null;
        }
    }
}
