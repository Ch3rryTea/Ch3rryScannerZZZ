using System.Buffers;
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
            int byteCount = stride * inspectRows;
            byte[] pixels = ArrayPool<byte>.Shared.Rent(byteCount);
            try
            {
                CopyBitmapRows(data, inspectRows, stride, pixels, byteCount);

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
                ArrayPool<byte>.Shared.Return(pixels);
            }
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
            int byteCount = stride * height;
            byte[] buffer = ArrayPool<byte>.Shared.Rent(byteCount);
            try
            {
                CopyBitmapRows(data, height, stride, buffer, byteCount);

                int maskedRows = height / 4;
                int maskedByteCount = Math.Min(byteCount, maskedRows * stride);
                for (int i = 0; i < maskedByteCount; i++)
                {
                    buffer[i] &= TopQuarterFlickerMask;
                }

                byte[] hash = SHA256.HashData(buffer.AsSpan(0, byteCount));
                return Convert.ToHexString(hash);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }
        finally
        {
            cardImage.UnlockBits(data);
        }
    }

    private static void CopyBitmapRows(BitmapData data, int rowCount, int absStride, byte[] buffer, int byteCount)
    {
        if (data.Stride >= 0)
        {
            Marshal.Copy(data.Scan0, buffer, 0, byteCount);
        }
        else
        {
            for (int y = 0; y < rowCount; y++)
            {
                IntPtr rowPtr = IntPtr.Add(data.Scan0, y * data.Stride);
                Marshal.Copy(rowPtr, buffer, y * absStride, absStride);
            }
        }
    }
}
