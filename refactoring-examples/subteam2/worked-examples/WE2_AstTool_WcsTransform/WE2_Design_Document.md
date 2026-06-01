# Worked Example 2 — AstTool: WCS Transform Plug-in Boundary

**Sub-team:** Apaties IV (Team Beta, Sub-team 2)  
**Work package:** Data I/O and FITS/WCS Plug-ins (Section 6.2)  
**Sprint:** 2 — Design and Worked Refactoring  
**Focus files:** `Assets/Scripts/VolumeData/VolumeDataSet.cs`, `Assets/Scripts/PluginInterface/AstTool.cs`, `native_plugins_cmake/ast_tool.cpp`  
**Target method:** `VolumeDataSet.GetFitsLengthsAst`, backed by `AstTool.Transform3D`, `Distance1D` and `Distance2D`

---

## 1. Assignment Fit

This is the second formal ST2 worked example required by the assignment: **WCS coordinate transformations as a pure function plug-in with no Unity dependency**.

It complements WE1:

| Worked example | Assignment obligation |
|---|---|
| WE1 | before/after of one `FitsReader` method, including unmanaged-memory ownership |
| WE2 | WCS coordinate transformations as a pure function plug-in with no Unity dependency |

The example is design-level construction evidence. It does not replace production iDaVIE code; it shows the before/after boundary, code shape, diagrams and projected CK metric delta.

---

## 2. Problem Statement

The strongest user-facing WCS transform example in the original code is `VolumeDataSet.GetFitsLengthsAst`. It converts two selected region corners from voxel/data coordinates into physical WCS coordinates, then computes axis lengths and angular separation for the selection display:

```csharp
public void GetFitsLengthsAst(Vector3 startPoint, Vector3 endPoint,
    out double xLength, out double yLength, out double zLength, out double angle)
{
    IntPtr astCmpFrame = IntPtr.Zero;
    AstTool.GetAstFrame(AstFrameSet, out astCmpFrame, 2);
    double xStart, yStart, zStart, xEnd, yEnd, zEnd;
    if (AstTool.Transform3D(AstFrameSet, startPoint.x, startPoint.y, startPoint.z, 1, out xStart, out yStart, out zStart) != 0 ||
        AstTool.Transform3D(AstFrameSet, endPoint.x, endPoint.y, endPoint.z, 1, out xEnd, out yEnd, out zEnd) != 0 ||
        AstTool.Distance1D(astCmpFrame, xStart, xEnd, 1, out xLength) != 0 ||
        AstTool.Distance1D(astCmpFrame, yStart, yEnd, 2, out yLength) != 0 ||
        AstTool.Distance1D(astCmpFrame, zStart, zEnd, 3, out zLength) != 0 ||
        AstTool.Distance2D(astCmpFrame, xStart, yStart, xEnd, yEnd, out angle) != 0)
    {
        Debug.Log("Error finding WCS distances!");
    }
}
```

It is called by `VolumeInputController.GetSelectionString` when building the selected-region information display. This is a better worked-example anchor than the simpler `GetFitsCoordsAst` helper because it shows the full application intent: **selected data-region bounds -> WCS physical lengths and angle**. It also exposes the Unity coupling directly in the signature through `Vector3`, while `AstTool.cs` itself remains free of direct `UnityEngine` imports.

Underneath that wrapper, the current `AstTool` API is a static C# P/Invoke façade over the monolithic `idavie_native` library. It exposes raw native AST pointers as `IntPtr` and forces callers to know that WCS conversion is implemented by Starlink AST:

```csharp
[DllImport("idavie_native")]
public static extern int Transform3D(
    IntPtr wcsinfo,
    double xin,
    double yin,
    double zin,
    in int forward,
    out double xout,
    out double yout,
    out double zout);
```

The native implementation in `ast_tool.cpp` also mixes several responsibilities:

| Concern | Current location |
|---|---|
| AST handle validation | `Transform3D` |
| Axis-count query | `Transform3D` |
| Temporary array allocation | `Transform3D` |
| Pixel/world direction choice | `forward` boolean |
| AST batch transform call | `astTranN` |
| AST error cleanup | `Transform3D` |
| ABI error reporting | ad-hoc `-1` return |

Five concrete design problems are visible across this call path:

1. **Unity types and logging at the application wrapper.** `GetFitsLengthsAst` accepts `Vector3` and calls `Debug.Log`; `AstTool.cs` itself does not depend on Unity.
2. **Raw AST pointer crosses the AstTool boundary.** The C# P/Invoke call receives and passes an `IntPtr` that is really an `AstFrameSet*`.
3. **Repeated single-point ABI calls.** A two-point measurement makes two separate `Transform3D` calls, followed by four distance calls.
4. **Exception-unsafe native allocation.** `new double[nDims]` may throw across the ABI.
5. **Boolean direction flag.** `forward` hides whether the call is pixel-to-world or world-to-pixel.

---

## 3. Before Code

See `code/before-csharp/VolumeDataSet_GetFitsLengthsAst_annotated.cs` for the primary application-level method, `code/before-csharp/VolumeDataSet_GetFitsCoordsAst_annotated.cs` for the simpler coordinate helper, `code/before-csharp/AstTool_Transform3D_annotated.cs` for the C# P/Invoke boundary, and `code/abi-excerpts/legacy_transform3d_excerpt.cpp` for the native implementation excerpt.

The before design is:

```text
Unity/client code
    -> VolumeInputController.GetSelectionString(...)
    -> VolumeDataSet.GetFitsLengthsAst(Vector3, Vector3, out ...)
        -> AstTool.Transform3D(...)
        -> AstTool.Distance1D(...) / Distance2D(...)
        -> idavie_native::Transform3D(AstFrameSet*, x, y, z, forward, ...)
            -> Starlink AST astTranN(...)
```

The boundary is static, pointer-oriented and coupled to the monolithic native library.

---

## 4. Target Architecture

WE2 recasts `GetFitsLengthsAst` as a Unity-free kernel-side service method over the `WCS_TRANSFORM` ABI capability described in `deliverables/ST2_AstTool_WCS_Plugin_Design.md`.

```text
WcsCoordinateService          (kernel-side application service; owns WCS measurement intent)
IWcsTransformCapability       (public interface/test-double boundary)
PrototypeWcsPluginApi         (host adapter over WCS_TRANSFORM vtable)
WCS_TRANSFORM plug-in         (native C ABI capability)
Starlink AST                  (hidden behind ast_adapter.c)
```

The important change is that WCS conversion becomes a **pure transform request**:

- caller supplies an immutable frame handle and input point batch
- caller states `from_space` and `to_space`
- plug-in returns a plugin-owned output buffer
- no Unity types, AST types or CFITSIO types cross the boundary

---

## 5. After Code

The after C# code in `code/after-csharp/` is intentionally small:

| File | Responsibility |
|---|---|
| `WcsTypes.cs` | Unity-free coordinate point and transform request/value types |
| `IWcsTransformCapability.cs` | testable public boundary for WCS transformation |
| `WcsCoordinateService.cs` | application service that validates and delegates batch transforms |
| `PrototypeWcsPluginApi.cs` | excerpt showing how the service binds to a `WCS_TRANSFORM` vtable |

The key service method keeps the original application intent explicit:

```csharp
public WcsMeasurement MeasureSelection(IntPtr frame, WcsPoint3D startPoint, WcsPoint3D endPoint)
{
    WcsPoint3D[] world = PixelToWorld(frame, stackalloc[] { startPoint, endPoint });
    return _wcs.ComputeDistance(frame, world[0], world[1]);
}
```

The service is pure with respect to Unity: it takes values in, returns values out, and depends only on `IWcsTransformCapability`.

---

## 6. ABI Mapping

| Legacy member | WE2 target |
|---|---|
| `VolumeDataSet.GetFitsLengthsAst(Vector3, Vector3, out lengths, out angle)` | `WcsCoordinateService.MeasureSelection(frame, startPoint, endPoint)` |
| `VolumeDataSet.GetFitsCoordsAst(X, Y, Z, out fitsX, out fitsY, out fitsZ)` | `WcsCoordinateService.GetFitsCoordinates(frame, dataCoordinate)` |
| `AstTool.Transform3D(IntPtr, x, y, z, forward, out x, out y, out z)` | `IWcsTransformCapability.TransformPoints(frame, request)` |
| `AstTool.Distance1D` / `Distance2D` | `IWcsTransformCapability.ComputeDistance(frame, start, end)` |
| `forward = 1` | `from_space = Pixel`, `to_space = World` |
| `forward = 0` | `from_space = World`, `to_space = Pixel` |
| raw `AstFrameSet*` | opaque `idv_coordinate_frame_handle_t` |
| single point | batch point array |
| return `-1` | `idv_status_t`/exception at host boundary |
| `new[]` temp arrays | plugin-owned buffers released through ABI |

The corresponding ABI excerpt is in `code/abi-excerpts/wcs_transform_vtable_excerpt.h`.

---

## 7. SOLID / GRASP Audit

| Principle | Before | After |
|---|---|---|
| SRP | `GetFitsLengthsAst` mixes Unity vectors, WCS transforms, distance calculations, AST frame extraction and logging; separately, `AstTool` exposes creation, transform, formatting, attributes, spectral conversion and memory operations | `WcsCoordinateService` orchestrates WCS transforms and measurements through a capability boundary |
| DIP | callers depend on `VolumeDataSet` helpers backed by static `AstTool` and `idavie_native` | callers depend on a service backed by `IWcsTransformCapability` |
| OCP | adding a WCS backend means editing P/Invoke declarations and native library exports | backend changes are hidden behind the capability adapter |
| Interface Segregation | one static class exposes every AST operation | transform clients see only transform methods |
| GRASP Information Expert | Callers around the WCS path understand AST handles and `forward` semantics | WCS capability owns coordinate-space semantics |

---

## 8. Testability

The interface boundary can be covered by a fake:

```csharp
public sealed class FakeWcsTransformCapability : IWcsTransformCapability
{
    public WcsPoint3D[] TransformPoints(IntPtr frame, WcsTransformRequest request)
        => request.InputPoints.ToArray();
}
```

This enables Unity-free tests for:

- pixel-to-world request construction
- world-to-pixel request construction
- selected-region measurement without Unity `Vector3`
- batch size validation
- distance-result mapping
- status/error mapping in the adapter
- round-trip property tests using replacement plug-ins or published WCS reference values

---

## 9. Evidence Package

```text
WE2_AstTool_WcsTransform/
├── WE2_Design_Document.md
├── code/
│   ├── before-csharp/
│   ├── after-csharp/
│   └── abi-excerpts/
├── diagrams/
└── metrics/
```

This package satisfies the formal WE2 assignment slot. `WE3_MaskEditService` remains useful supporting evidence, but it is no longer counted as one of the two required ST2 worked examples.
