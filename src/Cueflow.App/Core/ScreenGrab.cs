using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Cueflow.Core;

/// <summary>
/// Diagnostics: a screenshot of the primary display as DWM composes it (DXGI desktop duplication). GDI screen
/// copies miss windows that draw with per-pixel transparency, such as the liquid-glass player.
/// Cueflow.exe --grab out.png [delayMs]
/// </summary>
internal static class ScreenGrab
{
    public static int Run(string path, int delayMs)
    {
        Thread.Sleep(delayMs);
        D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, null, out ID3D11Device? device).CheckError();
        using var dev = device!;
        using var dxgiDevice = dev.QueryInterface<IDXGIDevice>();
        using var adapter = dxgiDevice.GetAdapter();
        adapter.EnumOutputs(0, out IDXGIOutput? output).CheckError();
        using var out0 = output!;
        using var out1 = out0.QueryInterface<IDXGIOutput1>();
        using var dup = out1.DuplicateOutput(dev);

        IDXGIResource? res = null;
        for (int i = 0; i < 20; i++)
        {
            var hr = dup.AcquireNextFrame(500, out var info, out res);
            if (hr.Success && info.LastPresentTime != 0) break;
            if (hr.Success) { res?.Dispose(); res = null; dup.ReleaseFrame(); }
        }
        if (res is null) return 2;

        using var tex = res.QueryInterface<ID3D11Texture2D>();
        var d = tex.Description;
        var staging = new Texture2DDescription
        {
            Width = d.Width, Height = d.Height, MipLevels = 1, ArraySize = 1, Format = d.Format,
            SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Staging, CPUAccessFlags = CpuAccessFlags.Read,
        };
        using var copy = dev.CreateTexture2D(staging);
        dev.ImmediateContext.CopyResource(copy, tex);
        var map = dev.ImmediateContext.Map(copy, 0, MapMode.Read);
        try
        {
            using var bmp = new Bitmap((int)d.Width, (int)d.Height, PixelFormat.Format32bppRgb);
            var bd = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            for (int y = 0; y < bmp.Height; y++)
            {
                var row = new byte[bmp.Width * 4];
                Marshal.Copy(map.DataPointer + (nint)(y * map.RowPitch), row, 0, row.Length);
                Marshal.Copy(row, 0, bd.Scan0 + y * bd.Stride, row.Length);
            }
            bmp.UnlockBits(bd);
            bmp.Save(path, ImageFormat.Png);
        }
        finally
        {
            dev.ImmediateContext.Unmap(copy, 0);
            res.Dispose();
            dup.ReleaseFrame();
        }
        return 0;
    }
}
