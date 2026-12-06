using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace ASCOM.SonyMirrorless
{
    internal static class JpegDecoder
    {
        internal static int[,] Decode(byte[] jpeg, int expectedWidth, int expectedHeight, int pixelMax = 255)
        {
            if (pixelMax < 255 || pixelMax > 65535) throw new ArgumentOutOfRangeException("pixelMax");
            if (jpeg.Length < 4 || jpeg[0] != 0xff || jpeg[1] != 0xd8)
                throw new InvalidDataException("Expected a JPEG image. Set the camera to JPEG Only and select JPEG Preview in the driver.");
            using (var stream = new MemoryStream(jpeg, false))
            using (var source = new Bitmap(stream))
            {
                if (source.Width != expectedWidth || source.Height != expectedHeight)
                    throw new InvalidDataException(String.Format("JPEG size is {0} x {1}; expected full size {2} x {3}. On the camera, set Remote Shoot Setting > Save Image Size to Original and JPEG Image Size to L.", source.Width, source.Height, expectedWidth, expectedHeight));
                if ((long)source.Width * source.Height > Int32.MaxValue / sizeof(int))
                    throw new InvalidDataException("JPEG dimensions exceed the supported array size.");
                // JPEG normally decodes directly to 24bpp. Avoid an extra full-frame render.
                if (source.PixelFormat == PixelFormat.Format24bppRgb)
                    return ReadPixels(source, pixelMax);
                using (var bitmap = source.Clone(new Rectangle(0, 0, source.Width, source.Height), PixelFormat.Format24bppRgb))
                    return ReadPixels(bitmap, pixelMax);
            }
        }

        private static int[,] ReadPixels(Bitmap bitmap, int pixelMax)
        {
            var pixels = new int[bitmap.Width, bitmap.Height];
            var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try
            {
                // Small horizontal bands keep both bitmap reads and ASCOM [x,y] writes local.
                const int bandSize = 32;
                int rowBytes = checked(bitmap.Width * 3);
                var band = new byte[checked(rowBytes * bandSize)];
                for (int top = 0; top < bitmap.Height; top += bandSize)
                {
                    int count = Math.Min(bandSize, bitmap.Height - top);
                    for (int y = 0; y < count; y++)
                        Marshal.Copy(IntPtr.Add(data.Scan0, checked((top + y) * data.Stride)), band, y * rowBytes, rowBytes);
                    for (int x = 0; x < bitmap.Width; x++)
                        for (int y = 0; y < count; y++)
                        {
                            int offset = y * rowBytes + x * 3;
                            int luminance = (54 * band[offset + 2] + 183 * band[offset + 1] + 19 * band[offset] + 128) >> 8;
                            // Preserve the RAW numeric range used by NINA's shared camera profile.
                            // This scales an 8-bit JPEG; it does not create additional source precision.
                            pixels[x, top + y] = (luminance * pixelMax + 127) / 255;
                        }
                }
            }
            finally { bitmap.UnlockBits(data); }
            return pixels;
        }
    }
}
