using System.Reflection;
using ILNumerics;
using ILNumerics.Drawing;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using SkiaSharp;
using SkiaSharp.Views.Maui;
using PlotPanel = ILNumerics.Community.MAUI.Panel;

using var scope = Scope.Enter();
var panel = new PlotPanel();
((IView)panel).Arrange(new Microsoft.Maui.Graphics.Rect(0, 0, 400, 300));
var corner = new ScreenObject { Location = new(.8f, .8f), Anchor = new(0, 0), Width = .15f, Height = .15f, WidthUnit = Units.Viewport, HeightUnit = Units.Viewport };
corner.Background.Color = System.Drawing.Color.Red;
corner.Border.Visible = false;
var caption = new ILNumerics.Drawing.Label("DPI") { Font = new global::ILNumerics.Drawing.Compat.Font("Arial", 12) };
var text = new ScreenObject(); text.Background.Visible = false; text.Border.Visible = false; text.Add(caption);
panel.Scene = new Scene { corner, text };
double observed = 0;
panel.BeginRenderFrame += (_, e) => observed = e.Parameter.DPIScaling;
panel.RenderingFailed += (_, e) => throw new Exception("Native rendering failed", e.Exception);
var flags = BindingFlags.NonPublic | BindingFlags.Instance;
var paint = typeof(PlotPanel).GetMethod("OnPaintSurface", flags)!;
var pointer = typeof(PlotPanel).GetMethod("PointerEvent", flags)!;
var tap = typeof(PlotPanel).GetMethod("TappedMouseEvent", flags)!;

foreach (bool ignore in new[] { false, true })
foreach (double scale in new[] { 1d, 1.25, 1.5, 2, 1 })
foreach (bool clipped in new[] { false, true })
{
    panel.IgnorePixelScaling = ignore;
    int width = (int)(400 * scale), height = (int)(300 * scale);
    var raw = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
    var info = ignore ? raw.WithSize(400, 300) : raw;
    using var surface = SKSurface.Create(raw);
    if (ignore) surface.Canvas.Scale((float)scale);
    if (clipped) surface.Canvas.ClipRect(new SKRect(info.Width * .75f, info.Height * .75f, info.Width, info.Height));
    paint.Invoke(panel, [new SKPaintSurfaceEventArgs(surface, info, raw)]);
    if (panel.Size.Width != width || panel.Size.Height != height || observed != scale)
        throw new Exception($"Incorrect buffer or DPI at {scale}; observed {observed}, size {panel.Size}");
    using var image = surface.Snapshot();
    using var pixels = SKBitmap.FromImage(image);
    int red = 0;
    for (int y = (int)(height * .75); y < height; y++) for (int x = (int)(width * .75); x < width; x++)
    {
        var color = pixels.GetPixel(x, y);
        if (color.Red > 200 && color.Green < 50 && color.Blue < 50) red++;
    }
    if (red < width * height * .01) throw new Exception($"Bottom-right geometry cropped: {scale}, ignore={ignore}, clip={clipped}");
    if (caption.Font.SizeInPoints != 12) throw new Exception("Font point size was mutated");

    var touch = new SKTouchEventArgs(1, SKTouchAction.Pressed, new SKPoint(info.Width * .5f, info.Height * .5f), true);
    var mouse = (ILNumerics.Drawing.MouseEventArgs)pointer.Invoke(panel, [touch, new SKSize(info.Width, info.Height), 0L])!;
    // Both MAUI logical taps and Skia canvas touches must target the same physical pixel.
    var tapped = new CenterTap();
    var tappedMouse = (ILNumerics.Drawing.MouseEventArgs)tap.Invoke(panel, [tapped, 1, 0L])!;
    if (mouse.Location != new System.Drawing.Point((int)Math.Round(width / 2d), (int)Math.Round(height / 2d)) || tappedMouse.Location != mouse.Location)
        throw new Exception($"Touch/tap mismatch at {scale}: {mouse.Location}, {tappedMouse.Location}");
    Console.WriteLine($"PASS {scale:P0}, IgnorePixelScaling={ignore}, clipped={clipped}: full image, native DPI, touch and tap");
}
var normalize = typeof(PlotPanel).GetMethod("NormalizePosition", BindingFlags.NonPublic | BindingFlags.Static)!;
foreach (var size in new[] { (0d, 0d), (-1d, 300d), (double.NaN, 300d) })
{
    var point = (System.Drawing.PointF)normalize.Invoke(null, [20d, 30d, size.Item1, size.Item2])!;
    if (point != System.Drawing.PointF.Empty) throw new Exception("Invalid input bounds were not handled");
}
Console.WriteLine("PASS input before layout");

sealed class CenterTap() : TappedEventArgs(null)
{
    public override Microsoft.Maui.Graphics.Point? GetPosition(Element? relativeTo) => new(200, 150);
}
