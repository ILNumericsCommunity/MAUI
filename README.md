# ILNumerics.Community.MAUI

![Deprecated](https://img.shields.io/badge/STATUS-DEPRECATED-critical?style=for-the-badge) ![Archived](https://img.shields.io/badge/ARCHIVED-2026--12--22-grey?style=for-the-badge)

> [!IMPORTANT]
> **This repository is archived.** Development of the MAUI panel has moved to [ILNumerics Community Renderer](https://github.com/ILNumericsCommunity/Renderer#migrating-existing-panels).
>
> To migrate, update [`ILNumerics.Community.MAUI`](https://www.nuget.org/packages/ILNumerics.Community.MAUI) to the Renderer version and remove any direct reference to the archived project. Existing XAML names and namespaces stay the same. In MAUI, replace manual SkiaSharp and modifier service registration with `builder.UseILNumericsPanel()`.

## Archived implementation

The following examples apply to the software-only panel in this repository. The source targets .NET 10 for Android, iOS, Mac Catalyst and Windows. It references .NET MAUI 10.0.31 and ILNumerics 7.4.77.

## Usage

Declare `xmlns:maui="clr-namespace:ILNumerics.Community.MAUI;assembly=ILNumerics.Community.MAUI"` on the root XAML element, then add the panel.

```xml
<maui:Panel x:Name="ilPanel" />
```

Assign a scene to the panel to render it. A minimal example in C#:

```csharp
// Create a Scene containing a PlotCube and a Surface. Replace 'B' with your data array.
ilPanel.Scene = new Scene
{
    new PlotCube(twoDMode: false)
    {
        new Surface(tosingle(B), colormap: Colormaps.Jet) { new Colorbar() }
    }
};

// Call Configure so ILNumerics computes bounds and internal state required for rendering.
ilPanel.Scene.Configure();
ilPanel.InvalidateSurface();
```

Notes:
- Call `Configure()` on the scene after setup so ILNumerics computes bounds and other internal state required for rendering.
- Assign a new `Scene` or modify an existing one to update what is rendered.
- Use the provided helper functions and the `Panel` events to integrate with your application input and lifecycle.

## Display scaling

ILNumerics renders into a physical-pixel back buffer, while font sizes remain in points. Before forwarding
`BeginRenderFrame`, the panel sets `RenderParameter.DPIScaling` to the physical surface
width divided by the panel's logical width. Native labels and custom render subscribers
therefore receive the same scale. Keep font sizes in points.

The physical size comes from Skia's `RawInfo`, checked on every paint, so density changes
are handled even when the logical view size remains unchanged. The complete buffer is
drawn into the complete canvas extent, including during clipped repaints. Both values of
`IgnorePixelScaling` are supported. The ILNumerics buffer always uses physical pixels.

Skia touches and MAUI taps are normalized in their respective coordinate systems before
being mapped to the physical buffer. `IDriver.Size` and `PickAt` use physical pixels.
The bitmap borrows the ILNumerics pixel memory only during each draw, avoiding retained
pointers when the surface is resized or its handler is replaced.

### DPI regression checks

Run from the repository root:

```powershell
dotnet run --project Tests/MAUI.DpiChecks.csproj -c Release -p:GeneratePackageOnBuild=false -p:ILNAcceleratorEnabled=false
```

The checks compile the actual panel source against MAUI's platform-neutral assemblies
and render an ILNumerics scene onto real Skia surfaces. They cover transitions through
100%, 125%, 150%, 200%, and back to 100% at fixed logical bounds, both pixel-scaling modes,
clipped repaints, unchanged font point sizes, frame DPI, touch/tap alignment, and input
before layout. These checks do not replace native device or monitor-transition testing.

## Keyboard modifier keys (`IModifierKeyService`)

For interactive scene manipulation (for example, orbit/pan/zoom with modifier keys), the project provides an `IModifierKeyService` abstraction and platform-specific implementations under `MAUI/Platforms/*`.

Short integration steps:
- Register or resolve `IModifierKeyService` from your MAUI app's DI container (or construct the platform implementation directly).
- Use the service from input handlers to query current modifier state when processing touch/keyboard events.

Example (in `MauiProgram.cs`):

```csharp
builder.UseSkiaSharp();
builder.Services.AddSingleton<IModifierKeyService, ModifierKeyService>();
```

See [MauiProgram.cs](Demo/MauiProgram.cs) for a concrete example of wiring up `IModifierKeyService` and handling modifier-driven interactions in the demo's input handlers.

## Examples and demos

This repository includes demo projects under the `Demo/` folder showcasing usage across supported MAUI targets. Run [MAUIDemo](Demo/MAUIDemo.csproj) to try the sample scenes.

### License

ILNumerics.Community.MAUI is licensed under the terms of the MIT license (see [LICENSE.txt](LICENSE.txt)).
