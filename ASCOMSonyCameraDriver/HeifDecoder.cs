using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ASCOM.SonyMirrorless
{
    internal static class HeifDecoder
    {
        internal static bool IsHeif(byte[] data)
        {
            return data.Length >= 16 && data[4] == 'f' && data[5] == 't' && data[6] == 'y' && data[7] == 'p';
        }

        internal static int[,] Decode(byte[] data, int expectedWidth, int expectedHeight, int pixelMax)
        {
            using (var stream = new MemoryStream(data, false))
            {
                BitmapFrame frame;
                try
                {
                    var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    frame = decoder.Frames[0];
                }
                catch (NotSupportedException error)
                {
                    throw new InvalidDataException("Windows could not decode the HEIF preview. Install the HEIF Image Extensions and HEVC Video Extensions for this Windows account.", error);
                }

                int width = frame.PixelWidth;
                int height = frame.PixelHeight;
                if (width != expectedWidth || height != expectedHeight)
                    throw new InvalidDataException(String.Format("HEIF size is {0} x {1}; expected full size {2} x {3}. On the camera, set Remote Shoot Setting > Save Image Size to Original and HEIF Image Size to L.", width, height, expectedWidth, expectedHeight));
                if ((long)width * height > Int32.MaxValue / sizeof(int))
                    throw new InvalidDataException("HEIF dimensions exceed the supported array size.");

                var source = new FormatConvertedBitmap(frame, PixelFormats.Gray16, null, 0);
                var pixels = new int[width, height];
                const int bandSize = 32;
                int rowBytes = checked(width * sizeof(ushort));
                var band = new ushort[checked(width * bandSize)];
                for (int top = 0; top < height; top += bandSize)
                {
                    int count = Math.Min(bandSize, height - top);
                    source.CopyPixels(new Int32Rect(0, top, width, count), band, rowBytes, 0);
                    for (int x = 0; x < width; x++)
                        for (int y = 0; y < count; y++)
                            pixels[x, top + y] = (int)(((long)band[y * width + x] * pixelMax + 32767) / 65535);
                }
                return pixels;
            }
        }
    }
}
