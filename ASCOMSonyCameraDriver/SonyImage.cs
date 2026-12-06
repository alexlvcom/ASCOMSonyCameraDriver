using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.IO;
using System.Runtime.InteropServices;
using ASCOM.Utilities;

namespace ASCOM.SonyMirrorless
{
    public class SonyImage : SonyCommon
    {
        public enum ImageStatus
        {
            Created, Capturing, Reading, Ready, Failed, Cancelled
        }

        internal ImageInfo m_info;
        internal UInt32 m_cameraHandle;
        internal TraceLogger m_logger;
        public DateTime StartTime = DateTime.Now;
        private int m_personality;
        private short m_readoutMode;
        private readonly string captureId = Guid.NewGuid().ToString("N");
        private uint? lastNativeStatus;
        internal int ExpectedJpegWidth;
        internal int ExpectedJpegHeight;
        private int jpegMaxADU;

        internal ImageStatus m_status = ImageStatus.Created;
        internal string FailureMessage;

        public int Width = 0;
        public int Height = 0;
        public int[,,] RGB;
        public int[,] BAYER;
        internal byte[] OriginalPreview;
        internal bool OriginalPreviewIsHeif;
        internal string OriginalFilename;
        internal byte[] RawHeader;
        internal int RawPeakAdu;
        internal int RawMaximumAdu;
        private readonly byte[] rawHeaderBuffer = new byte[262144];
        private bool useLegacyHeader;
        private bool useLegacyCaptureStatus;
        private readonly StringBuilder filenameBuffer = new StringBuilder(256);

        private uint RefreshCaptureStatus()
        {
            if (!useLegacyCaptureStatus)
            {
                try
                {
                    uint result;
                    uint headerLength = 0;
                    if (!useLegacyHeader)
                    {
                        try
                        {
                            result = GetCaptureStatusWithFilenameAndHeader(m_cameraHandle, ref m_info, filenameBuffer,
                                (uint)filenameBuffer.Capacity, rawHeaderBuffer, (uint)rawHeaderBuffer.Length, out headerLength);
                        }
                        catch (EntryPointNotFoundException)
                        {
                            useLegacyHeader = true;
                            result = GetCaptureStatusWithFilename(m_cameraHandle, ref m_info, filenameBuffer, (uint)filenameBuffer.Capacity);
                        }
                    }
                    else result = GetCaptureStatusWithFilename(m_cameraHandle, ref m_info, filenameBuffer, (uint)filenameBuffer.Capacity);
                    if (result == ERROR_SUCCESS && m_info.Status == STATUS_COMPLETE)
                    {
                        OriginalFilename = filenameBuffer.ToString();
                        if (headerLength > 0)
                        {
                            RawHeader = new byte[headerLength];
                            Buffer.BlockCopy(rawHeaderBuffer, 0, RawHeader, 0, (int)headerLength);
                        }
                    }
                    return result;
                }
                catch (EntryPointNotFoundException)
                {
                    useLegacyCaptureStatus = true;
                }
            }
            return GetCaptureStatus(m_cameraHandle, ref m_info);
        }

        public SonyImage(UInt32 handle, ImageInfo info, int personality, short readoutMode, TraceLogger logger, int expectedJpegWidth = 0, int expectedJpegHeight = 0, int jpegPixelMax = 255)
        {
            m_cameraHandle = handle;
            m_logger = logger;
            m_info = info;
            m_personality = personality;
            m_readoutMode = readoutMode;
            ExpectedJpegWidth = expectedJpegWidth;
            ExpectedJpegHeight = expectedJpegHeight;
            jpegMaxADU = jpegPixelMax;
            Status = SonyImage.ImageStatus.Capturing;

            if (m_info.Status == STATUS_COMPLETE)
            {
                ProcessImageData();
                Status = SonyImage.ImageStatus.Ready;
            }
        }

        public ImageStatus Status
        {
            get
            {
                switch (m_status)
                {
                    case ImageStatus.Created:
                    case ImageStatus.Ready:
                    case ImageStatus.Failed:
                    case ImageStatus.Cancelled:
                        Log(String.Format("get_Status - returning {0}", m_status.ToString()));
                        break;

                    case ImageStatus.Capturing:
                        // Figure out if we've finished
                        Log("get_Status - capturing, refreshing");
                        DiagnosticLog.Write("capture=" + captureId + " GetCaptureStatus entering");
                        uint result = RefreshCaptureStatus();
                        DiagnosticLog.Write(String.Format("capture={0} GetCaptureStatus returned=0x{1:X8} status={2}", captureId, result, m_info.Status));
                        if (result != ERROR_SUCCESS)
                        {
                            m_status = ImageStatus.Failed;
                            throw new ASCOM.DriverException(String.Format("Native GetCaptureStatus failed: 0x{0:X8}", result));
                        }
                        if (lastNativeStatus != m_info.Status || result != 0)
                        {
                            DiagnosticLog.Write(String.Format("capture={0} GetCaptureStatus result=0x{1:X8} status={2} elapsedSeconds={3:F1}", captureId, result, m_info.Status, (DateTime.Now - StartTime).TotalSeconds));
                            lastNativeStatus = m_info.Status;
                        }

                        switch (m_info.Status)
                        {
                            case STATUS_CANCELLED:
                                m_status = ImageStatus.Cancelled;
                                Log("get_Status - latest = Cancelled");
                                break;

                            case STATUS_FAILED:
                                m_status = ImageStatus.Failed;
                                Log("get_Status - latest = Failed");
                                break;

                            case STATUS_STARTING: // Getting ready to press button
                            case STATUS_EXPOSING: // Button is down
                            case STATUS_READING:  // Reading from camera, not driver
                                m_status = ImageStatus.Capturing;
                                Log("get_Status - latest = Capturing");
                                break;

                            case STATUS_COMPLETE:
                                m_status = ImageStatus.Reading;
                                Log("get_Status - latest = Reading");
                                ProcessImageData();
                                m_status = ImageStatus.Ready;
                                Log("get_Status - latest = Reading");
                                break;

                            default:
                                Log(String.Format("get_Status - latest = unknown {0}", m_info.Status.ToString()));
                                break;
                        }
                        break;
                }

                return m_status;
            }

            set
            {
                m_status = value;
            }
        }

        public double Duration
        {
            get
            {
                return m_info.ExposureTime;
            }
        }

        public void ProcessImageData()
        {
            byte[] returndata = null;

            DiagnosticLog.Write(String.Format("capture={0} processing bytes={1} width={2} height={3} mode={4} pointer={5}", captureId, m_info.ImageSize, m_info.Width, m_info.Height, m_info.ImageMode, m_info.ImageData));
            Log("Processing Image Data - in");

            try
            {
                if (m_readoutMode == OUTPUTFORMAT_JPEG && (m_info.ImageMode == IMAGEMODE_JPEG || m_info.ImageMode == 0x100))
                {
                    if (m_info.ImageData == IntPtr.Zero || m_info.ImageSize < 4 || m_info.ImageSize > Int32.MaxValue)
                        throw new InvalidDataException("Native capture returned invalid preview data.");
                    returndata = new byte[(int)m_info.ImageSize];
                    Marshal.Copy(m_info.ImageData, returndata, 0, returndata.Length);
                    bool heif = HeifDecoder.IsHeif(returndata);
                    BAYER = heif ? HeifDecoder.Decode(returndata, ExpectedJpegWidth, ExpectedJpegHeight, jpegMaxADU)
                        : JpegDecoder.Decode(returndata, ExpectedJpegWidth, ExpectedJpegHeight, jpegMaxADU);
                    OriginalPreview = returndata;
                    OriginalPreviewIsHeif = heif;
                    Width = BAYER.GetLength(0);
                    Height = BAYER.GetLength(1);
                    m_info.Width = (uint)Width;
                    m_info.Height = (uint)Height;
                    m_info.ImageMode = IMAGEMODE_JPEG;
                    DiagnosticLog.Write(String.Format("capture={0} {1} decoded width={2} height={3} maxADU={4}", captureId, heif ? "HEIF" : "JPEG", Width, Height, jpegMaxADU));
                }
                else
                {
                Log(String.Format("m_info.ImageSize = {0}", m_info.ImageSize.ToString()));
                Log(String.Format("m_info.Width     = {0}", m_info.Width.ToString()));
                Log(String.Format("m_info.Height    = {0}", m_info.Height.ToString()));
                Log(String.Format("m_info.ImageMode = {0}", m_info.ImageMode.ToString()));

                if (m_info.ImageData == IntPtr.Zero || m_info.Width == 0 || m_info.Height == 0)
                    throw new InvalidDataException("Native capture returned an empty image.");
                int bytesPerPixel = m_info.ImageMode == IMAGEMODE_RAW ? 2 : m_info.ImageMode == IMAGEMODE_RGB ? 6 : 0;
                long expected = checked((long)m_info.Width * m_info.Height * bytesPerPixel);
                if (bytesPerPixel == 0 || expected > Int32.MaxValue || expected != m_info.ImageSize)
                    throw new InvalidDataException(String.Format("Invalid native image layout: size={0}, expected={1}, mode={2}", m_info.ImageSize, expected, m_info.ImageMode));

                int numValues = (Int32)m_info.ImageSize / sizeof(ushort);

                Log(String.Format("Allocating {0} bytes", numValues.ToString()));

                returndata = new byte[m_info.ImageSize];

                if (returndata == null)
                {
                    Log("Unable to allocate memory for image");
                }

                Width = (int)m_info.Width;
                Height = (int)m_info.Height;

                Marshal.Copy(m_info.ImageData, returndata, 0, (Int32)m_info.ImageSize);

                switch (m_info.ImageMode)
                {
                    case IMAGEMODE_RAW:
                        // Reuse previous array
                        if (BAYER == null || BAYER.GetLength(0) != Width || BAYER.GetLength(1) != Height)
                        {
                            BAYER = new int[Width, Height];
                        }

                        int mi = int.MaxValue, ma = int.MinValue;
                        int[] histogram = new int[65536];

                        for (int i = 0; i < m_info.ImageSize; i += 2)
                        {
                            int x = (i / 2) % Width;
                            int y = (i / 2) / Width;

                            int v = returndata[i] + (returndata[i + 1] << 8);

                            if (v < mi) { mi = v; }
                            if (v > ma) { ma = v; }
                            histogram[v]++;
                            BAYER[x, Height - y - 1] = v; // returndata[i] + (returndata[i + 1] << 8);
                            /* if (x < 20 && y < 20)
                            {
                                Log(String.Format("({0}, {1}): [{2},{3}] => {4}", x, Height - y - 1, returndata[i], returndata[i + 1], BAYER[x, Height - y - 1]));
                            } */
                        }

                        int peakCount = 0;
                        for (int value = 1; value < histogram.Length; value++)
                        {
                            if (histogram[value] > peakCount)
                            {
                                peakCount = histogram[value];
                                RawPeakAdu = value;
                            }
                        }
                        RawMaximumAdu = ma;

                        Log(String.Format("min pixel = {0}, max pixel = {1}", mi, ma));
                        break;

                    case IMAGEMODE_RGB:
                        // Reuse previous array
                        if (m_personality == PERSONALITY_NINA)
                        {
                            // NINA doesn't support multi-channel images, so convert the RGB To Mono
                            // Use BAYER obj since it is only x/y - avoids having another memory object
                            // Reuse previous array
                            if (BAYER == null || BAYER.GetLength(0) != Width || BAYER.GetLength(1) != Height)
                            {
                                BAYER = new int[Width, Height];
                            }

                            for (int i = 0; i < m_info.ImageSize; i += 6)
                            {
                                int x = (i / 6) % Width;
                                int y = Height - ((i / 6) / Width) - 1;
                                int r = returndata[i] + (returndata[i + 1] << 8);
                                int g = returndata[i + 2] + (returndata[i + 3] << 8);
                                int b = returndata[i + 4] + (returndata[i + 5] << 8);

                                BAYER[x, Height - y - 1] = (short)((0.2125 * r) + (0.7154 * g) + (0.0721 * b));
                            }
                        }
                        else
                        {
                            if (RGB == null || RGB.GetLength(0) != Width || RGB.GetLength(1) != Height)
                            {
                                RGB = new int[Width, Height, 3];
                            }

                            bool switchRB = m_readoutMode == OUTPUTFORMAT_BGR;
                            bool invert = m_personality == PERSONALITY_SHARPCAP;

                            for (int i = 0; i < m_info.ImageSize; i += 6)
                            {
                                int x = (i / 6) % Width;
                                int y = invert ? (i / 6) / Width : Height - ((i / 6) / Width) - 1;

                                RGB[x, y, switchRB ? 2 : 0] = returndata[i] + (returndata[i + 1] << 8);
                                RGB[x, y, 1] = returndata[i + 2] + (returndata[i + 3] << 8);
                                RGB[x, y, switchRB ? 0 : 2] = returndata[i + 4] + (returndata[i + 5] << 8);
                            }
                        }
                        break;
                }
                }
            }
            catch (Exception ex)
            {
                m_status = ImageStatus.Failed;
                FailureMessage = ex.Message;
                DiagnosticLog.Write("capture=" + captureId + " conversion failed: " + ex);
                throw new ASCOM.DriverException(FailureMessage, ex);
            }
            finally
            {
                returndata = null;

                Cleanup();
            }

            DiagnosticLog.Write("capture=" + captureId + " conversion complete");
            Log("Processing Image Data - out");
        }

        public void Cleanup()
        {
            if (m_info.MetaData != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(m_info.MetaData);
                m_info.MetaData = IntPtr.Zero;
                m_info.MetaDataSize = 0;
            }
            if (m_info.ImageData != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(m_info.ImageData);
                m_info.ImageData = IntPtr.Zero;
            }
        }

        private void Log(String message)
        {
            if (m_logger != null)
            {
                m_logger.LogMessage("SonyImage", message);
            }
        }
    }
}
