using HyperionScreenCap.Config;
using log4net;
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace HyperionScreenCap
{
    static class MiscUtils
    {
        private static readonly ILog LOG = LogManager.GetLogger(typeof(MiscUtils));

        /// <summary>
        /// Converts a packed RGB array into a bitmap.
        /// </summary>
        public static Bitmap RgbArrayToBitmap(byte[] rgbData, int width, int height)
        {
            var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb);
            BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
            try
            {
                byte[] row = new byte[width * 3];
                for ( int y = 0; y < height; y++ )
                {
                    int source = y * width * 3;
                    // GDI+ stores 24 bpp pixels as BGR
                    for ( int x = 0; x < width * 3; x += 3 )
                    {
                        row[x] = rgbData[source + x + 2];
                        row[x + 1] = rgbData[source + x + 1];
                        row[x + 2] = rgbData[source + x];
                    }
                    Marshal.Copy(row, 0, IntPtr.Add(data.Scan0, y * data.Stride), row.Length);
                }
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
            return bitmap;
        }

        /// <summary>
        /// Saves a packed RGB array as a PNG image. Used to check what is sent to Hyperion.
        /// </summary>
        public static void SaveRGBArrayToImageFile(byte[] rgbData, int imageWidth, int imageHeight, string filename)
        {
            using ( Bitmap bitmap = RgbArrayToBitmap(rgbData, imageWidth, imageHeight) )
            {
                bitmap.Save(filename, ImageFormat.Png);
            }
        }

        /// <summary>
        /// Returns the path to the directory where the log file is saved.
        /// </summary>
        public static string GetLogDirectory()
        {
            return SettingsManager.LogDirectory;
        }

        public static void OpenUrl(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch ( Exception ex )
            {
                LOG.Warn($"Unable to open {url}", ex);
            }
        }

        public static void OpenFolder(string path)
        {
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
            }
            catch ( Exception ex )
            {
                LOG.Warn($"Unable to open {path}", ex);
            }
        }
    }
}
