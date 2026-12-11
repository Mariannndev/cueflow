using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;
using Cueflow.Core;
using Vortice.D3DCompiler;

namespace Cueflow.Liquid;

/// <summary>The liquid-glass pixel shader (LiquidGlass.hlsl, compiled once at start to ps_3_0).</summary>
internal sealed class GlassEffect : ShaderEffect
{
    private static PixelShader? _shader;
    private static bool _failed;

    /// <summary>The shader compiled and the GPU runs ps_3_0 (software rendering can't).</summary>
    public static bool Available
    {
        get
        {
            if (Environment.GetEnvironmentVariable("CUEFLOW_NOGLASS") == "1") return false;
            if (_shader is null && !_failed) Compile();
            return _shader is not null && RenderCapability.IsPixelShaderVersionSupported(3, 0);
        }
    }

    /// <summary>Diagnostics: compile the shader and return the error, or null.</summary>
    public static string? CompileOnly()
    {
        try
        {
            using var st = Assembly.GetExecutingAssembly().GetManifestResourceStream("Cueflow.Glass.LiquidGlass.hlsl")!;
            var src = new StreamReader(st).ReadToEnd();
            var code = Compiler.Compile(src, "main", "LiquidGlass.hlsl", "ps_3_0", ShaderFlags.OptimizationLevel3);
            Log.Info($"glass shader: {code.Length} bytes");
            return null;
        }
        catch (Exception ex) { return ex.ToString(); }
    }

    private static void Compile()
    {
        try
        {
            string src;
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Cueflow.Glass.LiquidGlass.hlsl")!)
            using (var r = new StreamReader(s))
                src = r.ReadToEnd();
            var code = Compiler.Compile(src, "main", "LiquidGlass.hlsl", "ps_3_0", ShaderFlags.OptimizationLevel3);
            var ps = new PixelShader();
            ps.SetStreamSource(new MemoryStream(code.ToArray()));
            ps.Freeze();
            _shader = ps;
        }
        catch (Exception ex)
        {
            _failed = true;
            Log.Warn($"Liquid glass shader: {ex.Message}");
        }
    }

    public static readonly DependencyProperty InputProperty = RegisterPixelShaderSamplerProperty("Input", typeof(GlassEffect), 0);
    public static readonly DependencyProperty SoftProperty = RegisterPixelShaderSamplerProperty("Soft", typeof(GlassEffect), 1);

    public Brush Input { get => (Brush)GetValue(InputProperty); set => SetValue(InputProperty, value); }
    public Brush Soft { get => (Brush)GetValue(SoftProperty); set => SetValue(SoftProperty, value); }

    private static DependencyProperty Reg(string name, int register) =>
        DependencyProperty.Register(name, typeof(Point4D), typeof(GlassEffect),
            new UIPropertyMetadata(new Point4D(), PixelShaderConstantCallback(register)));

    public static readonly DependencyProperty C0 = Reg("Size", 0);
    public static readonly DependencyProperty C1 = Reg("Refr", 1);
    public static readonly DependencyProperty C2 = Reg("Disp", 2);
    public static readonly DependencyProperty C3 = Reg("Tint", 3);
    public static readonly DependencyProperty C4 = Reg("Light", 4);
    public static readonly DependencyProperty C5 = Reg("Light2", 5);
    public static readonly DependencyProperty C6 = Reg("Rim", 6);
    public static readonly DependencyProperty C7 = Reg("Rim2", 7);
    public static readonly DependencyProperty C8 = Reg("Lips", 8);
    public static readonly DependencyProperty C9 = Reg("Fx", 9);
    public static readonly DependencyProperty C10 = Reg("NeonA", 10);
    public static readonly DependencyProperty C11 = Reg("NeonB", 11);
    public static readonly DependencyProperty C12 = Reg("ScrimA", 12);
    public static readonly DependencyProperty C13 = Reg("ScrimB", 13);

    public GlassEffect()
    {
        if (Available) PixelShader = _shader;
        Soft = GlassSurfaceEmpty.Brush;
        PaddingBottom = PaddingTop = PaddingLeft = PaddingRight = 0;
        foreach (var dp in new[] { InputProperty, SoftProperty, C0, C1, C2, C3, C4, C5, C6, C7, C8, C9, C10, C11, C12, C13 })
            UpdateShaderValue(dp);
    }

    public void Set(DependencyProperty dp, double x, double y, double z, double w)
    {
        var v = new Point4D(x, y, z, w);
        if ((Point4D)GetValue(dp) != v) SetValue(dp, v);
    }
}

internal static class GlassSurfaceEmpty
{
    public static readonly ImageBrush Brush = Make();

    private static ImageBrush Make()
    {
        var bmp = System.Windows.Media.Imaging.BitmapSource.Create(1, 1, 96, 96, PixelFormats.Pbgra32, null, new byte[4], 4);
        bmp.Freeze();
        var b = new ImageBrush(bmp);
        b.Freeze();
        return b;
    }
}
