using System;
using System.Collections.Generic;
using System.Collections;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using ASCOM.DeviceInterface;
using ASCOM.Utilities;
using System.IO;

namespace ASCOM.SonyMirrorless
{
    public class SonyCamera : SonyCommon
    {
        private DeviceInfo m_info;
        private UInt32 m_handle = INVALID_HANDLE_VALUE;
        internal SonyImage m_lastImage = null;
        internal CaptureMode m_mode;
        internal ImageMode m_outputMode = ImageMode.RGB;
        internal CameraInfo m_resolutions;
        internal Dictionary<UInt32, CameraProperty> m_properties = new Dictionary<UInt32, CameraProperty>();
        internal TraceLogger m_logger = null;
        internal Boolean m_bulbMode = false;
        internal short m_bulbModeTime = 1;
        internal short m_desiredGain = -1;
        private ArrayList m_gains = new ArrayList();
        private uint? m_restoreFormat;
        internal int PixelMaxADU { get { return (1 << (int)m_info.BitsPerPixel) - 1; } }

        private uint ReadFileFormat()
        {
            PropertyValue value = new PropertyValue();
            uint result = GetSinglePropertyValue(m_handle, 0xd253, ref value);
            if (result != ERROR_SUCCESS)
                throw new ASCOM.DriverException("Automatic RAW/JPEG switching requires the updated SonyMTPCamera native library and a supported Sony camera.");
            return value.Value;
        }

        private void SetFileFormat(uint format)
        {
            if (ReadFileFormat() == format) return;
            uint result = SetPropertyValue(m_handle, 0xd253, format);
            if (result != ERROR_SUCCESS)
                throw new ASCOM.DriverException(String.Format("Unable to set camera file format: 0x{0:X8}", result));
            for (int attempt = 0; attempt < 20; attempt++)
            {
                System.Threading.Thread.Sleep(100);
                if (ReadFileFormat() == format)
                {
                    DiagnosticLog.Write("Camera file format verified=" + format);
                    return;
                }
            }
            throw new ASCOM.DriverException("The camera did not accept the requested RAW/JPEG format. Exposure was not started.");
        }

        private void RestoreFileFormat()
        {
            if (!m_restoreFormat.HasValue) return;
            SetFileFormat(m_restoreFormat.Value);
            m_restoreFormat = null;
        }

        public enum ImageMode
        {
            RGB = (int)IMAGEMODE_RGB,
            RGGB = (int)IMAGEMODE_RAW,
            JPEG = (int)IMAGEMODE_JPEG,
        }

        public class CaptureMode
        {
            public Boolean Preview = false;
            public UInt32 ImageWidthPixels = 1;
            public UInt32 ImageHeightPixels = 1;
        }

        public SonyCamera(DeviceInfo info)
        {
            m_info = info;
            m_mode = new CaptureMode();
            m_resolutions = new CameraInfo();

            m_mode.ImageWidthPixels = m_info.CropMode == 0 ? m_info.ImageWidthPixels : m_info.ImageWidthCroppedPixels;
            m_mode.ImageHeightPixels = m_info.CropMode == 0 ? m_info.ImageHeightPixels : m_info.ImageHeightCroppedPixels;
        }

        internal SonyCamera(DeviceInfo info, UInt32 openHandle) : this(info)
        {
            m_handle = openHandle;
            try
            {
                Stopwatch sw = Stopwatch.StartNew();
                UInt32 hr = GetCameraInfo(m_handle, ref m_resolutions, 0);
                DiagnosticLog.Write(String.Format("SonyCamera attach handle={0} GetCameraInfo hr=0x{1:X8} elapsedMs={2}", m_handle, hr, sw.ElapsedMilliseconds));
            }
            catch
            {
                if (m_handle != INVALID_HANDLE_VALUE)
                {
                    CloseDevice(m_handle);
                    m_handle = INVALID_HANDLE_VALUE;
                }
                throw;
            }
        }

        public TraceLogger Logger
        {
            set
            {
                m_logger = value;
            }
        }

        public bool Connected
        {
            get
            {
                return m_handle != INVALID_HANDLE_VALUE;
            }

            set
            {
                if (value)
                {
                    if (m_handle == INVALID_HANDLE_VALUE)
                    {
                        Stopwatch openSw = Stopwatch.StartNew();
                        m_handle = OpenDevice(m_info.DeviceName);
                        DiagnosticLog.Write(String.Format("SonyCamera.Connected OpenDevice handle={0} valid={1} elapsedMs={2}", m_handle, m_handle != INVALID_HANDLE_VALUE, openSw.ElapsedMilliseconds));
                        if (m_handle != INVALID_HANDLE_VALUE)
                        {
                            Stopwatch infoSw = Stopwatch.StartNew();
                            UInt32 hr = GetCameraInfo(m_handle, ref m_resolutions, 0);
                            DiagnosticLog.Write(String.Format("SonyCamera.Connected GetCameraInfo hr=0x{0:X8} elapsedMs={1}", hr, infoSw.ElapsedMilliseconds));
                        }
                    }
                }
                else
                {
                    if (m_handle != INVALID_HANDLE_VALUE)
                    {
                        try
                        {
                            StopCapture();
                            RestoreFileFormat();
                        }
                        finally { CloseDevice(m_handle); m_handle = INVALID_HANDLE_VALUE; }
                    }

                    m_handle = INVALID_HANDLE_VALUE;
                }
            }
        }

        public Boolean BulbMode
        {
            get
            {
                return m_bulbMode;
            }

            set
            {
                m_bulbMode = value;
            }
        }

        public short BulbModeTime
        {
            get
            {
                return m_bulbModeTime;
            }

            set
            {
                m_bulbModeTime = value;
            }
        }

        public DeviceInfo Info
        {
            get
            {
                return m_info;
            }
        }

        public CaptureMode Mode
        {
            get
            {
                return m_mode;
            }
        }

        public CameraStates State
        {
            get
            {
                if (m_lastImage != null)
                {
                    switch (m_lastImage.Status)
                    {
                        case SonyImage.ImageStatus.Capturing:
                            return CameraStates.cameraExposing;

                        case SonyImage.ImageStatus.Reading:
                            return CameraStates.cameraReading;

                        case SonyImage.ImageStatus.Failed:
                            return CameraStates.cameraError;

                        default:
                            return CameraStates.cameraIdle;
                    }
                }
                else
                {
                    return CameraStates.cameraIdle;
                }
            }
        }

        public SonyImage StartCapture(double duration, int personality, short readoutMode)
        {
            DiagnosticLog.Write(String.Format("StartCapture model={0} handle={1} seconds={2} preview={3} mode={4} gainIndex={5} bulb={6}", Model, m_handle, duration, Mode.Preview, m_outputMode, m_desiredGain, m_bulbMode));
            ImageInfo info = new ImageInfo();

            if (m_lastImage != null)
            {
                m_lastImage.Cleanup();
                m_lastImage = null;
            }

            // 32-bit apps tend to run close to the line of memory
            // The auto garbage collection tends to fail when we're talking the large files
            // a 60MP camera can deliver, and an attempt to allocate more than is available doesn't
            // seem to trigger a collection - so we'll just do it here.
            // TODO: Make this conditional on 32-bit execution
            if (!Environment.Is64BitProcess)
            {
                GC.Collect();
            }

            info.Status = STATUS_EXPOSING;
            info.ImageMode = (uint)m_outputMode;
            info.ExposureTime = duration;

            if (Mode.Preview)
            {
                info.ImageMode = IMAGEMODE_RGB;
                DiagnosticLog.Write("GetPreviewImage native call entering");
                UInt32 result = GetPreviewImage(m_handle, ref info);
                DiagnosticLog.Write(String.Format("GetPreviewImage returned 0x{0:X8}, status={1}", result, info.Status));
                m_lastImage = new SonyImage(m_handle, info, personality, readoutMode, m_logger, (int)Mode.ImageWidthPixels, (int)Mode.ImageHeightPixels);
            }
            else
            {
                RestoreFileFormat();
                try
                {
                    PropertyValue format = new PropertyValue();
                    uint formatResult = GetSinglePropertyValue(m_handle, 0xd253, ref format);
                    if (formatResult == ERROR_SUCCESS)
                    {
                        uint desired = m_outputMode == ImageMode.JPEG ? 3u : 1u;
                        if (format.Value != desired)
                        {
                            m_restoreFormat = format.Value;
                            SetFileFormat(desired);
                        }
                    }
                    else if (m_outputMode == ImageMode.JPEG)
                        throw new ASCOM.DriverException("Automatic JPEG capture requires the updated SonyMTPCamera native library and a supported Sony camera.");
                    // Older cameras without the separate format property retain
                    // their existing RAW capture behavior.
                }
                catch { RestoreFileFormat(); throw; }
                try
                {
                    if (m_bulbMode)
                    {
                        PropertyValue pv = new PropertyValue();
                        bool requireBulb = duration > m_bulbModeTime;
                        UInt32 setResult = SetExposureTime(m_handle, (float)(requireBulb ? 0 : duration), ref pv);
                        PropertyValue actual = new PropertyValue();
                        UInt32 readResult = GetSinglePropertyValue(m_handle, 0xd20d, ref actual);
                        DiagnosticLog.Write(String.Format("SetExposureTime result=0x{0:X8} readResult=0x{1:X8} shutter=0x{2:X8} requireBulb={3}", setResult, readResult, actual.Value, requireBulb));
                        if (setResult != ERROR_SUCCESS || readResult != ERROR_SUCCESS || (requireBulb && actual.Value != 0))
                            throw new ASCOM.DriverException("Unable to set the requested exposure. Check that the camera supports BULB in its current shutter mode.");
                    }

                    if (m_desiredGain != -1 && Gains.Count > 0)
                    {
                        uint desiredIso = UInt32.Parse((string)Gains[m_desiredGain]);
                        uint nativeIso = desiredIso;
                        CameraProperty isoProperty = GetProperty(SonyCommon.PROPERTY_ISO);
                        foreach (PropertyValueOption option in isoProperty.Options)
                            if ((option.Value & 0x00ffffff) == desiredIso) { nativeIso = option.Value; break; }
                        uint setIsoResult = SetPropertyValue(m_handle, SonyCommon.PROPERTY_ISO, nativeIso);
                        bool verified = false;
                        PropertyValue actualIso = new PropertyValue();
                        for (int attempt = 0; setIsoResult == ERROR_SUCCESS && attempt < 20; attempt++)
                        {
                            uint readIsoResult = GetSinglePropertyValue(m_handle, SonyCommon.PROPERTY_ISO, ref actualIso);
                            if (readIsoResult == ERROR_SUCCESS && (actualIso.Value & 0x00ffffff) == desiredIso) { verified = true; break; }
                            System.Threading.Thread.Sleep(100);
                        }
                        DiagnosticLog.Write(String.Format("ISO requested={0} nativeValue=0x{1:X8} result=0x{2:X8} actual=0x{3:X8} verified={4}", desiredIso, nativeIso, setIsoResult, actualIso.Value, verified));
                        if (!verified) throw new ASCOM.DriverException("The camera did not accept the requested ISO. Exposure was not started.");
                    }

                    DiagnosticLog.Write("StartCapture native call entering");
                    UInt32 result = StartCapture(m_handle, ref info);
                    DiagnosticLog.Write(String.Format("StartCapture returned 0x{0:X8}, status={1}", result, info.Status));
                    if (result != ERROR_SUCCESS)
                        throw new ASCOM.DriverException(String.Format("Native StartCapture failed: 0x{0:X8}", result));
                    m_lastImage = new SonyImage(m_handle, info, personality, readoutMode, m_logger, (int)Mode.ImageWidthPixels, (int)Mode.ImageHeightPixels, PixelMaxADU);
                }
                catch
                {
                    try { RestoreFileFormat(); }
                    catch (Exception restoreError) { DiagnosticLog.Write("Format restoration failed after capture error: " + restoreError); }
                    throw;
                }
            }

            return m_lastImage;
        }

        public void StopCapture()
        {
            if (m_lastImage != null && m_lastImage.Status == SonyImage.ImageStatus.Capturing)
            {
                uint result = CancelCapture(m_handle, ref m_lastImage.m_info);
                if (result != ERROR_SUCCESS)
                    throw new ASCOM.DriverException(String.Format("Native CancelCapture failed: 0x{0:X8}", result));
                m_lastImage.Status = SonyImage.ImageStatus.Cancelled;
            }
            RestoreFileFormat();
        }

        public CameraInfo Resolutions
        {
            get
            {
                GetCameraInfo(m_handle, ref m_resolutions, INFOFLAG_ACTIVE);

                return m_resolutions;
            }
        }

        public SonyImage LastImage
        {
            get
            {
                return m_lastImage;
            }
        }

        public Boolean ImageReady
        {
            get
            {
                if (m_lastImage == null) return false;
                SonyImage.ImageStatus status;
                try { status = m_lastImage.Status; }
                catch { RestoreFileFormat(); throw; }
                if (status == SonyImage.ImageStatus.Ready || status == SonyImage.ImageStatus.Failed || status == SonyImage.ImageStatus.Cancelled)
                    RestoreFileFormat();
                if (status == SonyImage.ImageStatus.Failed)
                    throw new ASCOM.DriverException("Camera capture failed. Check that the camera file format matches the driver's RAW or JPEG Preview setting.");
                return status == SonyImage.ImageStatus.Ready;
            }
        }

        public String Model
        {
            get
            {
                return m_info.Model;
            }
        }

        public String SerialNumber
        {
            get
            {
                return m_info.SerialNumber.TrimStart(new char[] { '0' });
            }
        }

        internal static string FormatDisplayName(DeviceInfo info)
        {
            string serial = (info.SerialNumber ?? "").TrimStart(new char[] { '0' });
            return String.Format("{0} (s/n: {1})", info.Model, serial);
        }

        public String DisplayName
        {
            get
            {
                return FormatDisplayName(m_info);
            }
        }

        public Boolean HasLiveView
        {
            get
            {
                return (m_resolutions.CameraFlags & CAMERA_SUPPORTS_LIVEVIEW) != 0;
            }
        }

        public Boolean PreviewMode
        {
            get
            {
                return Mode.Preview;
            }

            set
            {
                if (value != Mode.Preview)
                {
                    Mode.Preview = value && ((m_resolutions.CameraFlags & CAMERA_SUPPORTS_LIVEVIEW) != 0);

                    if (!Mode.Preview)
                    {
                        OutputMode = m_outputMode;
                    }
                    else
                    {
                        Mode.ImageWidthPixels = m_resolutions.PreviewWidthPixels;
                        Mode.ImageHeightPixels = m_resolutions.PreviewHeightPixels;
                    }

                    // This allows the driver to return assumed image size not the size of the last image
                    // which will probably now be different
                    if (m_lastImage != null)
                    {
                        m_lastImage.Cleanup();
                        m_lastImage = null;
                    }
                }
            }
        }

        public ImageMode OutputMode
        {
            get
            {
                return m_outputMode;
            }

            set
            {
                if (m_outputMode != value && m_lastImage != null)
                {
                    m_lastImage.Cleanup();
                    m_lastImage = null;
                }
                m_outputMode = value;
                if (!Mode.Preview)
                {
                    Mode.ImageWidthPixels = value == ImageMode.JPEG && m_info.ImageWidthCroppedPixels > 0 ? m_info.ImageWidthCroppedPixels : m_info.CropMode == 0 ? m_info.ImageWidthPixels : m_info.ImageWidthCroppedPixels;
                    Mode.ImageHeightPixels = value == ImageMode.JPEG && m_info.ImageHeightCroppedPixels > 0 ? m_info.ImageHeightCroppedPixels : m_info.CropMode == 0 ? m_info.ImageHeightPixels : m_info.ImageHeightCroppedPixels;
                }
            }
        }

        public ArrayList Gains
        {
            get
            {
                if (m_gains.Count == 0)
                {
                    CameraProperty iso = GetProperty(SonyCommon.PROPERTY_ISO_OPTIONS);

                    SonyCommon.PropertyValueOption[] options = iso.Options;

                    foreach (SonyCommon.PropertyValueOption option in options)
                    {
                        // Unsure what the top-byte-set values are for, so filter them out
                        // 0x00ffffff = auto
                        if ((option.Value & 0xff000000) == 0)
                        {
                            m_gains.Add(option.Value.ToString());
                        }
                    }

                }

                return m_gains;
            }
        }

        public short GainIndex
        {
            get
            {
                CameraProperty iso = GetProperty(SonyCommon.PROPERTY_ISO);

                UInt32 value = iso.CurrentValue(m_handle).Value & 0x00ffffff;
                short index = (short)Gains.IndexOf(value.ToString());

                Log(String.Format("get GainIndex: camera reports '{0}', which maps to index {1}", value, index));

                return index;
            }

            set
            {
                if (value >= 0 && value < Gains.Count)
                {
                    m_desiredGain = value;
                }
                else if (value >= Gains.Count)
                {
                    Log(String.Format("Attempting to find gain {0} match", value));
                    int desiredIndex = Gains.IndexOf(value.ToString());

                    if (desiredIndex >= 0)
                    {
                        Log(String.Format("Setting gain to index {0} which matches {1}", desiredIndex, value));
                        m_desiredGain = (short)desiredIndex;
                    }
                }
            }
        }

        private void PopulatePropertyInfo()
        {
            if (m_properties.Count == 0)
            {
                // Need to actually fetch properties
                // Start with getting a list of all the properties
                UInt32 count = 0;

                // Get # of properties
                UInt32 hr = GetPropertyList(m_handle, IntPtr.Zero, ref count);
                int[] ids = new int[count];
                IntPtr pIds = Marshal.AllocCoTaskMem((int)count * sizeof(UInt32));

                hr = GetPropertyList(m_handle, pIds, ref count);

                Marshal.Copy(pIds, ids, 0, (int)count);
                Marshal.FreeCoTaskMem(pIds);

                // Now I want the property descriptors
                for (int i = 0; i < count; i++)
                {
                    PropertyDescriptor descriptor = new PropertyDescriptor();

                    hr = GetPropertyDescriptor(m_handle, (uint)ids[i], ref descriptor);

                    PropertyValueOption[] options = new PropertyValueOption[descriptor.ValueCount];

                    for (uint index = 0; index < descriptor.ValueCount; index++)
                    {
                        GetPropertyValueOption(m_handle, descriptor.Id, ref options[index], index);
//                        UInt32 countReturned = descriptor.ValueCount;
//                        GetPropertyValueOptions(m_handle, descriptor.Id, ref options, ref countReturned);
                    }

                    m_properties[descriptor.Id] = new CameraProperty(descriptor, options);
                }
            }
        }

        public Dictionary<UInt32, CameraProperty> Properties
        {
            get
            {
                PopulatePropertyInfo();

                return m_properties;
            }
        }

        public CameraProperty GetProperty(UInt32 id)
        {
            PopulatePropertyInfo();
            return m_properties.ContainsKey(id) ? m_properties[id] : null;
        }

        public PropertyValue GetPropertyValue(UInt32 id)
        {
            PopulatePropertyInfo();
            return m_properties.ContainsKey(id) ? m_properties[id].CurrentValue(m_handle) : new PropertyValue();
        }

        public string GetFStop()
        {
            // PTP FNumber is exposed by the native library as the formatted
            // value (the wire value is f-number multiplied by 100).
            PropertyValue value = new PropertyValue();
            uint result = GetSinglePropertyValue(m_handle, 0x5007, ref value);
            if (result != 0 || value.Value < 50 || value.Value > 12800)
                return String.Empty;
            return value.Text ?? String.Empty;
        }

        public void RefreshProperties()
        {
            // Native 1.0.1.x refreshes settings on its worker thread. Individual
            // values come from GetSinglePropertyValue; only our descriptor cache
            // needs invalidating when the settings dialog requests a refresh.
            m_properties.Clear();
        }

        private void Log(String message)
        {
            if (m_logger != null)
            {
                m_logger.LogMessage("SonyCamera", message);
            }
        }
    }
}
