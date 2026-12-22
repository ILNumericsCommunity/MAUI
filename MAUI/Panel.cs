using System;
using System.Drawing;
using ILNumerics.Community.MAUI.Services;
using ILNumerics.Drawing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using SkiaSharp;
using SkiaSharp.Views.Maui;
using SkiaSharp.Views.Maui.Controls;
using Color = System.Drawing.Color;
using Point = System.Drawing.Point;
using PointF = System.Drawing.PointF;

namespace ILNumerics.Community.MAUI;

/// <summary>
/// .NET MAUI rendering panel for ILNumerics (based on GDI driver).
/// </summary>
/// <remarks>
/// This panel uses SkiaSharp for cross-platform rendering and wraps the <see cref="GDIDriver" />
/// to provide consistent rendering across all .NET MAUI platforms including Windows, iOS, Android, and macOS.
/// </remarks>
public sealed class Panel : SKCanvasView, IDriver
{
    private readonly Clock _clock;
    private readonly GDIDriver _driver;
    private readonly InputController _inputController;

    private IModifierKeyService? _modifierKeyService;

    private double _renderScaling = 1;

    static Panel()
    {
        // Disable GDI+ to ensure consistent rendering across all .NET MAUI platforms (incl. Windows)
        GDIDriver.IsGDIPlusSupported = false;
    }

    public Panel()
    {
        _clock = new Clock { Running = false };

        _driver = new GDIDriver(new CommonBackBuffer());
        _driver.FPSChanged += (_, _) => OnFPSChanged();
        _driver.BeginRenderFrame += (_, a) => OnBeginRenderFrame(a.Parameter);
        _driver.EndRenderFrame += (_, a) => OnEndRenderFrame(a.Parameter);
        _driver.RenderingFailed += (_, a) => OnRenderingFailed(a.Exception, a.Timeout);

        _inputController = new InputController(this);

        var singleTabRecognizer = new TapGestureRecognizer { NumberOfTapsRequired = 1 };
        singleTabRecognizer.Tapped += (_, a) => OnTapped(a);
        GestureRecognizers.Add(singleTabRecognizer);
        var doubleTabRecognizer = new TapGestureRecognizer { NumberOfTapsRequired = 2 };
        doubleTabRecognizer.Tapped += (_, a) => OnDoubleTapped(a);
        GestureRecognizers.Add(doubleTabRecognizer);

        EnableTouchEvents = true;
    }

    /// <summary>
    /// Gets or sets the background color using <see cref="System.Drawing.Color" />.
    /// </summary>
    /// <remarks>This is an alias for <see cref="BackColor" /> for MAUI compatibility.</remarks>
    public Color Background
    {
        get => _driver.BackColor;
        set => _driver.BackColor = value;
    }

    #region Implementation of IDriver

    /// <inheritdoc />
    public event EventHandler? FPSChanged;

    /// <inheritdoc />
    public event EventHandler<RenderEventArgs>? BeginRenderFrame;

    /// <inheritdoc />
    public event EventHandler<RenderEventArgs>? EndRenderFrame;

    /// <inheritdoc />
    public event EventHandler<RenderErrorEventArgs>? RenderingFailed;

    /// <inheritdoc />
    [Obsolete("Use Scene.First<Camera>() instead!")]
    public Camera Camera => _driver.Camera;

    /// <inheritdoc />
    public Color BackColor
    {
        get => _driver.BackColor;
        set => _driver.BackColor = value;
    }

    /// <inheritdoc />
    public int FPS => _driver.FPS;

    /// <inheritdoc />
    public void Render(long timeMs)
    {
        InvalidateSurface();
    }

    /// <inheritdoc />
    public void Configure()
    {
        _driver.Configure();
    }

    /// <inheritdoc />
    public Scene Scene
    {
        get => _driver.Scene;
        set => _driver.Scene = value;
    }

    /// <inheritdoc />
    public Scene LocalScene => _driver.LocalScene;

    /// <inheritdoc />
    public Group SceneSyncRoot => _driver.SceneSyncRoot;

    /// <inheritdoc />
    public Group LocalSceneSyncRoot => _driver.LocalSceneSyncRoot;

    /// <inheritdoc />
    public RectangleF Rectangle
    {
        get => _driver.Rectangle;
        set => _driver.Rectangle = value;
    }

    /// <inheritdoc />
    public bool Supports(Capabilities capability) => _driver.Supports(capability);

    /// <inheritdoc />
    public Matrix4 ViewTransform => _driver.ViewTransform;

    /// <inheritdoc />
    public RendererTypes RendererType => RendererTypes.GDI;

    /// <inheritdoc />
    public Scene GetCurrentScene(long ms = 0) => _driver.GetCurrentScene(ms);

    /// <summary>Pick a scene object at physical back-buffer pixel coordinates.</summary>
    public int? PickAt(Point screenCoords, long timeMs) => _driver.PickAt(screenCoords, timeMs);

    /// <inheritdoc />
    public System.Drawing.Size Size
    {
        get => _driver.Size;
        set => _driver.Size = value;
    }

    /// <inheritdoc />
    public uint Timeout
    {
        get => _driver.Timeout;
        set => _driver.Timeout = value;
    }

    #endregion

    private void OnFPSChanged()
    {
        FPSChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnBeginRenderFrame(RenderParameter parameter)
    {
        // Native text and frame subscribers share the same physical-pixel scale.
        parameter.DPIScaling = _renderScaling;
        BeginRenderFrame?.Invoke(this, new RenderEventArgs(parameter));
    }

    private void OnEndRenderFrame(RenderParameter parameter)
    {
        EndRenderFrame?.Invoke(this, new RenderEventArgs(parameter));
    }

    private void OnRenderingFailed(Exception exc, bool timeout = false)
    {
        RenderingFailed?.Invoke(this, new RenderErrorEventArgs { Exception = exc, Timeout = timeout });
    }

    #region Overrides of SKCanvasView

    /// <inheritdoc />
    protected override void OnPaintSurface(SKPaintSurfaceEventArgs e)
    {
        base.OnPaintSurface(e);

        // RawInfo is the physical surface even when IgnorePixelScaling is enabled.
        // Recheck every frame: density can change without a logical SizeChanged event.
        var raw = e.RawInfo;
        if (raw.Width <= 0 || raw.Height <= 0 || e.Info.Width <= 0 || e.Info.Height <= 0)
            return;

        _renderScaling = double.IsFinite(Width) && Width > 0 ? raw.Width / Width
            : double.IsFinite(Height) && Height > 0 ? raw.Height / Height : 1;
        var size = new System.Drawing.Size(raw.Width, raw.Height);
        if (_driver.Size != size)
            _driver.Size = size;

        _driver.Configure();
        _driver.Render();

        var canvas = e.Surface.Canvas;
        canvas.Clear();
        if (_driver.BackBuffer is not CommonBackBuffer backBuffer)
            throw new InvalidOperationException($"BackBuffer is not of type {nameof(CommonBackBuffer)}.");

        Array<int> pixelBuffer = backBuffer.PixelBuffer;
        var info = new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        // Wrap borrowed pixels only for this draw; never retain them across buffer resizes.
        using var bitmap = new SKBitmap();
        if (!bitmap.InstallPixels(info, pixelBuffer.GetHostPointerForRead(), info.RowBytes))
            throw new InvalidOperationException("Could not access the ILNumerics back buffer.");

        // Info describes canvas coordinates, RawInfo describes physical pixels. An explicit
        // full destination keeps partial repaint clips from stretching/cropping the scene.
        canvas.DrawBitmap(bitmap, new SKRect(0, 0, size.Width, size.Height),
            new SKRect(0, 0, e.Info.Width, e.Info.Height));
    }

    #endregion

    #region Overrides of VisualElement

    /// <inheritdoc />
    protected override void OnHandlerChanged()
    {
        base.OnHandlerChanged();

        // Get the modifier key service from the MAUI context
        _modifierKeyService = Handler?.MauiContext?.Services.GetRequiredService<IModifierKeyService>();
    }

    #endregion

    #region TouchEventHandlers

    /// <inheritdoc />
    protected override void OnTouch(SKTouchEventArgs e)
    {
        base.OnTouch(e);

        switch (e.ActionType)
        {
            case SKTouchAction.Entered:
                _inputController.OnMouseEnter(MouseEventArgs.Empty);
                break;
            case SKTouchAction.Pressed:
                _inputController.OnMouseDown(PointerEvent(e, CanvasSize, _clock.TimeMilliseconds));
                break;
            case SKTouchAction.Moved:
                _inputController.OnMouseMove(PointerEvent(e, CanvasSize, _clock.TimeMilliseconds));
                break;
            case SKTouchAction.Released:
                _inputController.OnMouseUp(PointerEvent(e, CanvasSize, _clock.TimeMilliseconds));
                break;
            case SKTouchAction.Cancelled:
                _inputController.OnMouseUp(PointerEvent(e, CanvasSize, _clock.TimeMilliseconds));
                break;
            case SKTouchAction.Exited:
                _inputController.OnMouseLeave(MouseEventArgs.Empty);
                break;
            case SKTouchAction.WheelChanged:
                _inputController.OnMouseWheel(PointerEvent(e, CanvasSize, _clock.TimeMilliseconds));
                break;
            default:
                throw new ArgumentOutOfRangeException();
        }
    }

    private void OnTapped(TappedEventArgs e)
    {
        _inputController.OnMouseClick(TappedMouseEvent(e, 1, _clock.TimeMilliseconds));
    }

    private void OnDoubleTapped(TappedEventArgs e)
    {
        _inputController.OnMouseDoubleClick(TappedMouseEvent(e, 2, _clock.TimeMilliseconds));
    }

    #endregion

    #region MouseEventConversion

    private MouseEventArgs PointerEvent(SKTouchEventArgs args, SKSize rect, long timeMS)
    {
        var point = args.Location;
        var locationF = NormalizePosition(point.X, point.Y, rect.Width, rect.Height);
        var location = ToPhysicalPosition(locationF);

        var shift = _modifierKeyService?.IsKeyDown(ModifierKeys.Shift) ?? false;
        var alt = _modifierKeyService?.IsKeyDown(ModifierKeys.Alt) ?? false;
        var ctrl = _modifierKeyService?.IsKeyDown(ModifierKeys.Control) ?? false;

        var buttons = MouseButtons.None;
        if (args.MouseButton == SKMouseButton.Left)
            buttons = MouseButtons.Left;
        else if (args.MouseButton == SKMouseButton.Middle)
            buttons = MouseButtons.Center;
        else if (args.MouseButton == SKMouseButton.Right)
            buttons = MouseButtons.Right;

        return new MouseEventArgs(locationF, location, shift, alt, ctrl) { TimeMS = timeMS, Button = buttons, Delta = args.WheelDelta };
    }

    private MouseEventArgs TappedMouseEvent(TappedEventArgs args, int clickCount, long timeMS)
    {
        var point = args.GetPosition(this) ?? Microsoft.Maui.Graphics.Point.Zero;

        // MAUI taps use logical coordinates; Skia touch events use CanvasSize units.
        // Normalize each in its own coordinate system, then convert exactly once.
        var locationF = NormalizePosition(point.X, point.Y, Width, Height);
        var location = ToPhysicalPosition(locationF);

        var shift = _modifierKeyService?.IsKeyDown(ModifierKeys.Shift) ?? false;
        var alt = _modifierKeyService?.IsKeyDown(ModifierKeys.Alt) ?? false;
        var ctrl = _modifierKeyService?.IsKeyDown(ModifierKeys.Control) ?? false;

        return new MouseEventArgs(locationF, location, shift, alt, ctrl) { TimeMS = timeMS, Button = MouseButtons.Left, Clicks = clickCount };
    }

    private static PointF NormalizePosition(double x, double y, double width, double height)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(width)
            || !double.IsFinite(height) || width <= 0 || height <= 0)
            return PointF.Empty;
        return new PointF((float)(x / width), (float)(y / height));
    }

    private Point ToPhysicalPosition(PointF normalized) =>
        new((int)Math.Round(normalized.X * _driver.Size.Width),
            (int)Math.Round(normalized.Y * _driver.Size.Height));

    #endregion
}
