using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace ZzzScanner.Vision;

public static class DiscFrameHasher
{
    private const byte TopQuarterFlickerMask = 0b1100_0000;

    public static bool HasFadeCompleted(Bitmap cardImage)
    {
        ArgumentNullException.ThrowIfNull(cardImage);

        int width = cardImage.Width;
        int height = cardImage.Height;
        if (width <= 0 || height <= 0)
        {
            return false;
        }

        int inspectRows = Math.Max(1, height / 6);
        var rect = new Rectangle(0, 0, width, inspectRows);
        BitmapData data = cardImage.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int stride = Math.Abs(data.Stride);
            byte[] pixels = CopyBitmapRows(data, inspectRows, stride);

            for (int y = 0; y < inspectRows; y++)
            {
                int rowOffset = y * stride;
                for (int x = 0; x < width; x++)
                {
                    ReadOnlySpan<byte> px = pixels.AsSpan(rowOffset + (x * 4), 4);
                    if (PixelColorRules.IsPerfectWhite(px))
                    {
                        return true;
                    }
                }
            }

            return false;
        }
        finally
        {
            cardImage.UnlockBits(data);
        }
    }

    public static string ComputeNormalizedHash(Bitmap cardImage)
    {
        ArgumentNullException.ThrowIfNull(cardImage);

        int width = cardImage.Width;
        int height = cardImage.Height;
        if (width <= 0 || height <= 0)
        {
            return string.Empty;
        }

        var rect = new Rectangle(0, 0, width, height);
        BitmapData data = cardImage.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int stride = Math.Abs(data.Stride);
            byte[] buffer = CopyBitmapRows(data, height, stride);

            int maskedRows = height / 4;
            int maskedByteCount = Math.Min(buffer.Length, maskedRows * stride);
            for (int i = 0; i < maskedByteCount; i++)
            {
                buffer[i] &= TopQuarterFlickerMask;
            }

            byte[] hash = SHA256.HashData(buffer);
            return Convert.ToHexString(hash);
        }
        finally
        {
            cardImage.UnlockBits(data);
        }
    }

    private static byte[] CopyBitmapRows(BitmapData data, int rowCount, int absStride)
    {
        byte[] buffer = new byte[absStride * rowCount];
        if (data.Stride >= 0)
        {
            Marshal.Copy(data.Scan0, buffer, 0, buffer.Length);
        }
        else
        {
            for (int y = 0; y < rowCount; y++)
            {
                IntPtr rowPtr = IntPtr.Add(data.Scan0, y * data.Stride);
                Marshal.Copy(rowPtr, buffer, y * absStride, absStride);
            }
        }

        return buffer;
    }
}
