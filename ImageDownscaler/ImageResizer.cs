using System.Drawing.Imaging;

namespace ImageDownscaler;

public static class ImageResizer
{
    public enum DownscaleAlgo
    {
        WeightedAverageBox,
        Bicubic
    }
    public static Bitmap? Downscale(
    Bitmap src,
    double factorPercent,
    DownscaleAlgo algo,
    bool parallel,
    IProgress<int>? progress,
    CancellationToken ct)
    {
        return algo switch
        {
            DownscaleAlgo.WeightedAverageBox => DownscaleWeightedAverageBox(src, factorPercent, parallel, progress, ct),
            DownscaleAlgo.Bicubic => DownscaleBicubic(src, factorPercent, parallel, progress, ct),
            _ => throw new NotSupportedException($"Unsupported algo: {algo}")
        };
    }

    public static unsafe Bitmap? DownscaleWeightedAverageBox(
      Bitmap src,
      double factorPercent,
      bool parallel,
      IProgress<int>? progress,
      CancellationToken ct)
    {
        if (src == null) throw new ArgumentNullException(nameof(src));
        if (factorPercent <= 0 || factorPercent > 100) throw new ArgumentOutOfRangeException(nameof(factorPercent));

        using Bitmap src32 = Ensure32bppArgb_NoGdi(src);

        int srcW = src32.Width;
        int srcH = src32.Height;

        int dstW = Math.Max(1, (int)Math.Round(srcW * factorPercent / 100.0));
        int dstH = Math.Max(1, (int)Math.Round(srcH * factorPercent / 100.0));

        Bitmap dst = new Bitmap(dstW, dstH, PixelFormat.Format32bppArgb);

        BitmapData? sData = null;
        BitmapData? dData = null;
        bool needDisposeDst = false;

        try
        {
            sData = src32.LockBits(new Rectangle(0, 0, srcW, srcH),
                                   ImageLockMode.ReadOnly,
                                   PixelFormat.Format32bppArgb);

            dData = dst.LockBits(new Rectangle(0, 0, dstW, dstH),
                                 ImageLockMode.WriteOnly,
                                 PixelFormat.Format32bppArgb);

            byte* sBase = (byte*)sData.Scan0;
            byte* dBase = (byte*)dData.Scan0;

            int sStride = sData.Stride;
            int dStride = dData.Stride;
            double sx = (double)srcW / dstW;
            double sy = (double)srcH / dstH;
            var xContrib = BuildContrib(dstW, srcW, sx);
            var yContrib = BuildContrib(dstH, srcH, sy);

            int completed = 0;
            int lastPct = -1;

            Action<int> row = y =>
            {
                ct.ThrowIfCancellationRequested();

                var yc = yContrib[y];
                byte* dRow = dBase + (nint)y * dStride;

                for (int x = 0; x < dstW; x++)
                {
                    var xc = xContrib[x];

                    double sumB = 0, sumG = 0, sumR = 0, sumA = 0;
                    double sumW = 0;

                    for (int iy = 0; iy < yc.weights.Length; iy++)
                    {
                        double wy = yc.weights[iy];
                        int syy = yc.start + iy;
                        byte* sRow = sBase + (nint)syy * sStride;

                        for (int ix = 0; ix < xc.weights.Length; ix++)
                        {
                            double wx = xc.weights[ix];
                            double w = wx * wy;
                            int sxx = xc.start + ix;

                            byte* p = sRow + sxx * 4;

                            sumB += p[0] * w;
                            sumG += p[1] * w;
                            sumR += p[2] * w;
                            sumA += p[3] * w;
                            sumW += w;
                        }
                    }

                    if (sumW <= 0) sumW = 1;

                    byte* d = dRow + x * 4;
                    d[0] = ClampToByte(sumB / sumW);
                    d[1] = ClampToByte(sumG / sumW);
                    d[2] = ClampToByte(sumR / sumW);
                    d[3] = ClampToByte(sumA / sumW);
                }

                int done = Interlocked.Increment(ref completed);
                int pct = (int)(done * 100L / dstH);
                int old = Volatile.Read(ref lastPct);
                if (pct > old)
                {
                    Volatile.Write(ref lastPct, pct);
                    progress?.Report(pct);
                }
            };

            if (parallel)
                Parallel.For(0, dstH, new ParallelOptions { CancellationToken = ct }, row);
            else
                for (int y = 0; y < dstH; y++) row(y);

            progress?.Report(100);
            return dst;
        }
        catch (OperationCanceledException)
        {
            needDisposeDst = true;
            return null;
        }
        catch
        {
            needDisposeDst = true;
            throw;
        }
        finally
        {
            if (sData != null) src32.UnlockBits(sData);
            if (dData != null) dst.UnlockBits(dData);
            if (needDisposeDst) dst.Dispose();
        }
    }
    public static unsafe Bitmap? DownscaleBicubic(
    Bitmap src,
    double factorPercent,
    bool parallel,
    IProgress<int>? progress,
    CancellationToken ct)
    {
        if (src == null) throw new ArgumentNullException(nameof(src));
        if (factorPercent <= 0 || factorPercent > 100) throw new ArgumentOutOfRangeException(nameof(factorPercent));

        using Bitmap src32 = Ensure32bppArgb_NoGdi(src);

        int srcW = src32.Width;
        int srcH = src32.Height;

        int dstW = Math.Max(1, (int)Math.Round(srcW * factorPercent / 100.0));
        int dstH = Math.Max(1, (int)Math.Round(srcH * factorPercent / 100.0));

        Bitmap dst = new Bitmap(dstW, dstH, PixelFormat.Format32bppArgb);

        BitmapData? sData = null;
        BitmapData? dData = null;
        bool needDisposeDst = false;

        try
        {
            sData = src32.LockBits(new Rectangle(0, 0, srcW, srcH),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);

            dData = dst.LockBits(new Rectangle(0, 0, dstW, dstH),
                ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);

            byte* sBase = (byte*)sData.Scan0;
            byte* dBase = (byte*)dData.Scan0;
            int sStride = sData.Stride;
            int dStride = dData.Stride;

            double sx = (double)srcW / dstW;
            double sy = (double)srcH / dstH;

            int completed = 0;
            int lastPct = -1;

            Action<int> row = y =>
            {
                ct.ThrowIfCancellationRequested();

                byte* dRow = dBase + (nint)y * dStride;

                double srcY = (y + 0.5) * sy - 0.5;
                int yInt = (int)Math.Floor(srcY);
                double yFrac = srcY - yInt;

                double wy0 = CubicKernel(1 + yFrac);
                double wy1 = CubicKernel(yFrac);
                double wy2 = CubicKernel(1 - yFrac);
                double wy3 = CubicKernel(2 - yFrac);

                int y0 = ClampIndex(yInt - 1, srcH);
                int y1 = ClampIndex(yInt + 0, srcH);
                int y2 = ClampIndex(yInt + 1, srcH);
                int y3 = ClampIndex(yInt + 2, srcH);

                byte* sRow0 = sBase + (nint)y0 * sStride;
                byte* sRow1 = sBase + (nint)y1 * sStride;
                byte* sRow2 = sBase + (nint)y2 * sStride;
                byte* sRow3 = sBase + (nint)y3 * sStride;

                for (int x = 0; x < dstW; x++)
                {
                    double srcX = (x + 0.5) * sx - 0.5;
                    int xInt = (int)Math.Floor(srcX);
                    double xFrac = srcX - xInt;

                    double wx0 = CubicKernel(1 + xFrac);
                    double wx1 = CubicKernel(xFrac);
                    double wx2 = CubicKernel(1 - xFrac);
                    double wx3 = CubicKernel(2 - xFrac);

                    int x0 = ClampIndex(xInt - 1, srcW);
                    int x1 = ClampIndex(xInt + 0, srcW);
                    int x2 = ClampIndex(xInt + 1, srcW);
                    int x3 = ClampIndex(xInt + 2, srcW);

                    double b0 = CubicRow(sRow0, x0, x1, x2, x3, wx0, wx1, wx2, wx3, ch: 0);
                    double b1 = CubicRow(sRow1, x0, x1, x2, x3, wx0, wx1, wx2, wx3, ch: 0);
                    double b2 = CubicRow(sRow2, x0, x1, x2, x3, wx0, wx1, wx2, wx3, ch: 0);
                    double b3 = CubicRow(sRow3, x0, x1, x2, x3, wx0, wx1, wx2, wx3, ch: 0);

                    double g0 = CubicRow(sRow0, x0, x1, x2, x3, wx0, wx1, wx2, wx3, ch: 1);
                    double g1 = CubicRow(sRow1, x0, x1, x2, x3, wx0, wx1, wx2, wx3, ch: 1);
                    double g2 = CubicRow(sRow2, x0, x1, x2, x3, wx0, wx1, wx2, wx3, ch: 1);
                    double g3 = CubicRow(sRow3, x0, x1, x2, x3, wx0, wx1, wx2, wx3, ch: 1);

                    double r0 = CubicRow(sRow0, x0, x1, x2, x3, wx0, wx1, wx2, wx3, ch: 2);
                    double r1 = CubicRow(sRow1, x0, x1, x2, x3, wx0, wx1, wx2, wx3, ch: 2);
                    double r2 = CubicRow(sRow2, x0, x1, x2, x3, wx0, wx1, wx2, wx3, ch: 2);
                    double r3 = CubicRow(sRow3, x0, x1, x2, x3, wx0, wx1, wx2, wx3, ch: 2);

                    double a0 = CubicRow(sRow0, x0, x1, x2, x3, wx0, wx1, wx2, wx3, ch: 3);
                    double a1 = CubicRow(sRow1, x0, x1, x2, x3, wx0, wx1, wx2, wx3, ch: 3);
                    double a2 = CubicRow(sRow2, x0, x1, x2, x3, wx0, wx1, wx2, wx3, ch: 3);
                    double a3 = CubicRow(sRow3, x0, x1, x2, x3, wx0, wx1, wx2, wx3, ch: 3);

                    double B = b0 * wy0 + b1 * wy1 + b2 * wy2 + b3 * wy3;
                    double G = g0 * wy0 + g1 * wy1 + g2 * wy2 + g3 * wy3;
                    double R = r0 * wy0 + r1 * wy1 + r2 * wy2 + r3 * wy3;
                    double A = a0 * wy0 + a1 * wy1 + a2 * wy2 + a3 * wy3;
                    double wSum = (wy0 + wy1 + wy2 + wy3) * (wx0 + wx1 + wx2 + wx3);
                    if (wSum != 0)
                    {
                        B /= wSum; G /= wSum; R /= wSum; A /= wSum;
                    }

                    byte* d = dRow + x * 4;
                    d[0] = ClampToByte(B);
                    d[1] = ClampToByte(G);
                    d[2] = ClampToByte(R);
                    d[3] = ClampToByte(A);
                }

                int done = Interlocked.Increment(ref completed);
                int pct = (int)(done * 100L / dstH);
                int old = Volatile.Read(ref lastPct);
                if (pct > old)
                {
                    Volatile.Write(ref lastPct, pct);
                    progress?.Report(pct);
                }
            };

            if (parallel)
                Parallel.For(0, dstH, new ParallelOptions { CancellationToken = ct }, row);
            else
                for (int y = 0; y < dstH; y++) row(y);

            progress?.Report(100);
            return dst;
        }
        catch (OperationCanceledException)
        {
            needDisposeDst = true;
            return null;
        }
        catch
        {
            needDisposeDst = true;
            throw;
        }
        finally
        {
            if (sData != null) src32.UnlockBits(sData);
            if (dData != null) dst.UnlockBits(dData);
            if (needDisposeDst) dst.Dispose();
        }
    }

    private static int ClampIndex(int i, int len)
    {
        if (i < 0) return 0;
        if (i >= len) return len - 1;
        return i;
    }

    private static double CubicKernel(double x)
    {
        const double a = -0.5;
        x = Math.Abs(x);

        if (x < 1.0)
            return (a + 2) * x * x * x - (a + 3) * x * x + 1;
        if (x < 2.0)
            return a * x * x * x - 5 * a * x * x + 8 * a * x - 4 * a;
        return 0.0;
    }

    private static unsafe double CubicRow(byte* sRow, int x0, int x1, int x2, int x3,
        double w0, double w1, double w2, double w3, int ch)
    {
        byte* p0 = sRow + x0 * 4;
        byte* p1 = sRow + x1 * 4;
        byte* p2 = sRow + x2 * 4;
        byte* p3 = sRow + x3 * 4;

        return p0[ch] * w0 + p1[ch] * w1 + p2[ch] * w2 + p3[ch] * w3;
    }

    private readonly struct Contrib
    {
        public readonly int start;
        public readonly double[] weights;

        public Contrib(int start, double[] weights)
        {
            this.start = start;
            this.weights = weights;
        }
    }

    private static Contrib[] BuildContrib(int dstLen, int srcLen, double scale)
    {
        var result = new Contrib[dstLen];

        for (int d = 0; d < dstLen; d++)
        {
            double s0 = d * scale;
            double s1 = (d + 1) * scale;

            int i0 = (int)Math.Floor(s0);
            int i1 = (int)Math.Ceiling(s1) - 1;

            if (i0 < 0) i0 = 0;
            if (i1 >= srcLen) i1 = srcLen - 1;
            if (i1 < i0) i1 = i0;

            int count = i1 - i0 + 1;
            var w = new double[count];

            for (int i = 0; i < count; i++)
            {
                int si = i0 + i;
                double left = Math.Max(s0, si);
                double right = Math.Min(s1, si + 1.0);
                double overlap = right - left;
                if (overlap < 0) overlap = 0;
                w[i] = overlap;
            }

            result[d] = new Contrib(i0, w);
        }

        return result;
    }

    private static byte ClampToByte(double v)
    {
        v = v + 0.5;
        if (v < 0) return 0;
        if (v > 255) return 255;
        return (byte)v;
    }

    private static Bitmap Ensure32bppArgb_NoGdi(Bitmap src)
    {
        if (src.PixelFormat == PixelFormat.Format32bppArgb)
            return (Bitmap)src.Clone();

        if (src.PixelFormat != PixelFormat.Format24bppRgb &&
            src.PixelFormat != PixelFormat.Format32bppArgb &&
            src.PixelFormat != PixelFormat.Format32bppPArgb &&
            src.PixelFormat != PixelFormat.Format32bppRgb)
        {
            throw new NotSupportedException($"Unsupported PixelFormat: {src.PixelFormat}. Use PNG/JPG/BMP 24/32bpp.");
        }

        Bitmap dst = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);

        BitmapData sData = src.LockBits(
            new Rectangle(0, 0, src.Width, src.Height),
            ImageLockMode.ReadOnly,
            src.PixelFormat);

        BitmapData dData = dst.LockBits(
            new Rectangle(0, 0, dst.Width, dst.Height),
            ImageLockMode.WriteOnly,
            PixelFormat.Format32bppArgb);

        try
        {
            unsafe
            {
                byte* sBase = (byte*)sData.Scan0;
                byte* dBase = (byte*)dData.Scan0;
                int sStride = sData.Stride;
                int dStride = dData.Stride;

                if (src.PixelFormat == PixelFormat.Format24bppRgb)
                {
                    for (int y = 0; y < src.Height; y++)
                    {
                        byte* sRow = sBase + (nint)y * sStride;
                        byte* dRow = dBase + (nint)y * dStride;

                        for (int x = 0; x < src.Width; x++)
                        {
                            dRow[x * 4 + 0] = sRow[x * 3 + 0];
                            dRow[x * 4 + 1] = sRow[x * 3 + 1];
                            dRow[x * 4 + 2] = sRow[x * 3 + 2];
                            dRow[x * 4 + 3] = 255;
                        }
                    }
                }
                else
                {
                    int rowBytes = src.Width * 4;
                    for (int y = 0; y < src.Height; y++)
                    {
                        Buffer.MemoryCopy(
                            source: sBase + (nint)y * sStride,
                            destination: dBase + (nint)y * dStride,
                            destinationSizeInBytes: rowBytes,
                            sourceBytesToCopy: rowBytes);
                    }
                }
            }

            return dst;
        }
        finally
        {
            src.UnlockBits(sData);
            dst.UnlockBits(dData);
        }
    }

    public static unsafe Bitmap CreateSampleByStride(Bitmap src, int step, CancellationToken ct)
    {
        if (src == null) throw new ArgumentNullException(nameof(src));
        if (step <= 0) throw new ArgumentOutOfRangeException(nameof(step));

        using Bitmap src32 = Ensure32bppArgb_NoGdi(src);

        int srcW = src32.Width;
        int srcH = src32.Height;

        int dstW = Math.Max(1, srcW / step);
        int dstH = Math.Max(1, srcH / step);

        Bitmap dst = new Bitmap(dstW, dstH, PixelFormat.Format32bppArgb);

        BitmapData? sData = null;
        BitmapData? dData = null;

        try
        {
            sData = src32.LockBits(new Rectangle(0, 0, srcW, srcH),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);

            dData = dst.LockBits(new Rectangle(0, 0, dstW, dstH),
                ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);

            byte* sBase = (byte*)sData.Scan0;
            byte* dBase = (byte*)dData.Scan0;

            int sStride = sData.Stride;
            int dStride = dData.Stride;

            for (int y = 0; y < dstH; y++)
            {
                ct.ThrowIfCancellationRequested();

                int sy = y * step;
                if (sy >= srcH) sy = srcH - 1;

                byte* sRow = sBase + (nint)sy * sStride;
                byte* dRow = dBase + (nint)y * dStride;

                for (int x = 0; x < dstW; x++)
                {
                    int sx = x * step;
                    if (sx >= srcW) sx = srcW - 1;

                    byte* sp = sRow + sx * 4;
                    byte* dp = dRow + x * 4;

                    dp[0] = sp[0];
                    dp[1] = sp[1];
                    dp[2] = sp[2];
                    dp[3] = sp[3];
                }
            }

            return dst;
        }
        finally
        {
            if (sData != null) src32.UnlockBits(sData);
            if (dData != null) dst.UnlockBits(dData);
        }
    }


}
