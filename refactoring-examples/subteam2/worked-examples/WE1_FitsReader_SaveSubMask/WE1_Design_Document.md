# Worked Example 1 — FitsReader: SaveSubMask Memory-Ownership Refactoring

**Sub-team:** Apaties IV (Team Beta, Sub-team 10)  
**Work package:** Data I/O and FITS/WCS Plug-ins (Section 6.2)  
**Sprint:** 2 — Design and Worked Refactoring  
**Date:** 26 May 2026  
**Focus file:** `Assets/Scripts/PluginInterface/FitsReader.cs`  
**Target method:** `SaveSubMask` (lines 634–667)

---

## 1. Problem Statement

`FitsReader` is currently a single static C# class with 59 methods spanning five
unrelated responsibility domains:

| Responsibility | Example methods |
|---|---|
| Native P/Invoke ABI bridge | `FitsOpenFileReadOnly`, `FitsReadSubImageFloat` (×47) |
| File lifecycle management | `FitsOpenFile`, `FitsCloseFile`, `FitsFlushFile` |
| Header read/write | `ExtractHeaders`, `FitsReadKey`, `FitsWriteKey` |
| Mask persistence | `SaveSubMask`, `SaveNewInt16SubMask`, `UpdateOldInt16SubMask` |
| Table column introspection | `FitsTableGetColName`, `FitsTableGetColUnit`, `FitsTableGetColFormat` |

This violates the **Single Responsibility Principle** (every class should have one reason to change).
It also carries four concrete defects, all visible in `SaveSubMask`:

1. **Memory leak (confirmed bug):** `fPix` and `lPix` are allocated with
   `Marshal.AllocHGlobal` on lines 637–638 but are never passed to
   `Marshal.FreeHGlobal`. The unmanaged memory is leaked on every call.

2. **Hard Unity dependency in domain code:** Six `Debug.Log` / `Debug.LogError`
   calls embed `UnityEngine` directly in the data-I/O layer, making the method
   untestable outside a Unity Play-mode context.

3. **No interface boundary:** Callers (`VolumeDataSet`, `CanvassDesktop`) bind
   directly to the static class; there is no seam for mocking or substitution in
   tests.

4. **Missing error-code guard:** `FitsErrorMessage` indexes `ErrorCodes[status]`
   without a bounds check; any CFITSIO status code not listed in the dictionary
   throws `KeyNotFoundException` at runtime.

For this worked example, we assume the legacy `FitsReader.cs` responsibilities
move from Unity/client-facing code into a kernel-side C# application layer. That
keeps the before/after comparison direct: CK metrics, class responsibility,
Unity coupling and unmanaged-memory ownership are all measured on C# code.

This worked example therefore has three layers:

- `code/before-csharp/` shows the current Unity-facing `FitsReader.cs` method.
- `code/after-csharp/` shows the kernel-side C# service split into testable interfaces
  and focused classes.
- `code/abi-excerpts/` shows the native FITS plug-in boundary that the C# service
  calls through `IFitsIoCapability`.

The C# code is the host/application-layer worked example. It is not the native
FITS implementation; that remains a C/C++ plug-in behind the Team 1 C ABI.

---

## 2. Selected Method: SaveSubMask

```csharp
// FitsReader.cs lines 634–667 (BEFORE)
public static int SaveSubMask(IntPtr fitsPtr, IntPtr maskData,
    int[] firstPix, int[] lastPix, string fileName, bool exporting)
{
    bool isNewFile = fileName != null;
    IntPtr fPix = Marshal.AllocHGlobal(sizeof(int) * firstPix.Length);  // [A]
    IntPtr lPix = Marshal.AllocHGlobal(sizeof(int) * lastPix.Length);   // [B]
    Marshal.Copy(firstPix, 0, fPix, firstPix.Length);
    Marshal.Copy(lastPix,  0, lPix, lastPix.Length);
    Debug.Log("Writing submask from first pixel [" +                     // [C]
              String.Join(", ", firstPix) + "] ...");
    if (isNewFile)
    {
        if (exporting)
        {
            Debug.Log("Attempting to export mask...");                   // [C]
            int status = 0;
            var historyTimeStamp = DateTime.Now.ToString("MM/dd/yyyy HH:mm:ss");
            FitsWriteNewCopySubImageInt16(fileName, fitsPtr,
                fPix, lPix, maskData, historyTimeStamp, out status);
            if (status != 0)
                Debug.LogError($"... {FitsErrorMessage(status)}");       // [C]
            return status;                                               // [D] fPix/lPix leaked
        }
        else
        {
            Debug.Log("Saving mask file " + fileName + "...");          // [C]
            return SaveNewInt16SubMask(fitsPtr, maskData,
                fPix, lPix, fileName);                                   // [D] fPix/lPix leaked
        }
    }
    else
    {
        Debug.Log("Overwriting existing mask file...");                  // [C]
        return UpdateOldInt16SubMask(fitsPtr, maskData, fPix, lPix);    // [D] fPix/lPix leaked
    }
}
```

**Annotation key:**

- `[A]` / `[B]` — Unmanaged heap allocation; lifetime is unbounded.
- `[C]` — Direct `UnityEngine.Debug` call; untestable outside Play-mode.
- `[D]` — Every return path exits without calling `Marshal.FreeHGlobal(fPix/lPix)`.

---

## 3. Baseline CK Metrics (Day 2 snapshot — FitsReader as a whole)

Measured with **Understand 6.x** on commit `HEAD` of the Team Beta fork.

| Metric | Value | Threshold (domain) | Verdict |
|--------|-------|--------------------|---------|
| WMC (Weighted Methods per Class) | **105** | ≤ 20 | FAIL |
| DIT (Depth of Inheritance Tree) | 0 | ≤ 4 | pass |
| NOC (Number of Children) | 0 | ≤ 5 | pass |
| CBO (Coupling Between Objects) | **8** | ≤ 14 | pass |
| RFC (Response For a Class) | **74** | ≤ 50 | FAIL |
| LCOM (Henderson-Sellers) | **1.00** | ≤ 0.5 | FAIL |

> **Notes on WMC:** 47 P/Invoke extern declarations (cyclomatic complexity 1 each) plus 12
> higher-level methods with complexity 2–10. The class has 105 weighted units of behaviour,
> five times the domain limit.
>
> **Notes on RFC:** 59 own methods + 15 distinct external methods called (Debug, Marshal,
> StringBuilder, DateTime, Dictionary, String.Join). CFITSIO error messages and Unity logging
> are reachable from the same class.
>
> **Notes on LCOM:** The Henderson-Sellers variant returns 1.0 for a static class with no
> instance fields because no pair of methods shares any attribute — maximum possible
> incoherence.

---

## 4. Target Architecture

The final target has a C# kernel-side service calling an independently loadable
FITS data-format plug-in behind the kernel ABI. The `SaveSubMask` method is useful
as the before/after construction example because it exposes unmanaged-memory
ownership, Unity coupling and CFITSIO error handling in one small C# method.
Architecturally, however, the C# service depends on a FITS I/O capability
interface, not on a permanent static `FitsReader` god class.

### 4.1 Kernel-side C# target

The primary worked-example refactor is C#:

```
FitsMaskWriter          (kernel-side application service)
IFitsMaskWriter         (caller-facing service interface)
IFitsIoCapability       (host-side abstraction over FITS_IO ABI capability)
CAbiFitsIoCapability    (transitional adapter to the current P/Invoke bridge)
FitsPixelRange          (unmanaged pixel-range ownership)
```

The production host can back `IFitsIoCapability` with the Team 1 ABI vtable. Tests
can replace it with a fake capability, so mask persistence can be tested without
Unity, CFITSIO, or a loaded native plug-in.

### 4.2 Native ABI target

At the native ABI boundary:

| Current call-path concern | Target ABI concern |
|---|---|
| `FitsMaskWriter.SaveSubMask` service method | call through `IFitsIoCapability` |
| `fitsPtr` from the old native library | opaque FITS file handle owned by the plug-in |
| `firstPix` / `lastPix` arrays | region request with explicit axes and bounds |
| `maskData` `IntPtr` | borrowed int16 mask buffer plus explicit voxel count |
| CFITSIO status integer | ABI status code returned to the host |
| `UnityEngine.Debug` logging | host logging service or application-side logger |

The runnable prototype already contains this boundary in:

- `../../abi-prototype/include/idv_plugin_abi.h`
- `../../abi-prototype/src/fits_cfitsio_plugin.cpp`
- `../../abi-prototype/src/cfitsio_adapter.cpp`

The worked-example ABI excerpts in `code/abi-excerpts/` show how the old
`SaveSubMask` operation should be represented as a FITS plug-in method backed by a
CFITSIO adapter. Full enum values, struct layouts and ABI compatibility rules remain
owned by Team 1's ABI contract and the shared ABI header.

### 4.3 Responsibility split

The C# refactoring applies **three SOLID principles** to `SaveSubMask` specifically:

#### Single Responsibility — split into four units

```
IFitsIoCapability         (kernel-side FITS_IO capability seam)
CAbiFitsIoCapability      (transitional ABI/PInvoke adapter; no domain logic)
FitsPixelRange            (owns the fPix/lPix unmanaged memory pair)
IFitsMaskWriter           (interface seam for testing)
FitsMaskWriter            (implements IFitsMaskWriter; no Unity dependency)
```

The class diagram is in `diagrams/after_FitsReader_class.puml`.

#### Dependency Inversion — introduce IFitsMaskWriter

`VolumeDataSet` will depend on `IFitsMaskWriter`, not on the static `FitsReader`
class. This enables a `MockFitsMaskWriter` in unit tests without a FITS file on disk.

#### Open/Closed — error reporting via injected ILogger

Replacing `Debug.Log` calls with a constructor-injected `ILogger` means the class
can be opened for new log destinations (structured logs, file sink) without modifying
the mask-writing logic.

#### GRASP: Information Expert

`FitsPixelRange` holds both the managed `int[]` arrays and their unmanaged
`IntPtr` counterparts. It is the information expert for pixel-range memory because it
is the only object that knows both representations.

---

## 5. After Code (Refactored)

Full source files are in `code/after-csharp/`. A summary follows.

### 5.1 FitsPixelRange — fixes the memory leak

```csharp
// code/after-csharp/FitsPixelRange.cs  (key excerpt)
public sealed class FitsPixelRange : IDisposable
{
    public IntPtr FirstPixPtr { get; }
    public IntPtr LastPixPtr  { get; }

    private bool _disposed;

    public FitsPixelRange(int[] firstPix, int[] lastPix)
    {
        IntPtr first = IntPtr.Zero;
        IntPtr last = IntPtr.Zero;
        try
        {
            first = Marshal.AllocHGlobal(sizeof(int) * firstPix.Length);
            last  = Marshal.AllocHGlobal(sizeof(int) * lastPix.Length);
            Marshal.Copy(firstPix, 0, first, firstPix.Length);
            Marshal.Copy(lastPix,  0, last,  lastPix.Length);
            FirstPixPtr = first;
            LastPixPtr = last;
        }
        catch
        {
            if (first != IntPtr.Zero) Marshal.FreeHGlobal(first);
            if (last  != IntPtr.Zero) Marshal.FreeHGlobal(last);
            throw;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        Marshal.FreeHGlobal(FirstPixPtr);   // guaranteed free
        Marshal.FreeHGlobal(LastPixPtr);    // guaranteed free
        _disposed = true;
        GC.SuppressFinalize(this);
    }

    ~FitsPixelRange() => Dispose();         // safety net for missed using-blocks
}
```

### 5.2 FitsMaskWriter.SaveSubMask — clean, Unity-free

```csharp
// code/after-csharp/FitsMaskWriter.cs  (key excerpt)
public int SaveSubMask(IntPtr fitsPtr, IntPtr maskData,
    int[] firstPix, int[] lastPix, string fileName, bool exporting)
{
    using var range = new FitsPixelRange(firstPix, lastPix);   // owns + frees memory

    if (fileName != null)
    {
        if (exporting)
        {
            _logger.Log($"Exporting mask to new file {fileName}.");
            int status = 0;
            var timestamp = _clock.UtcNow.ToString("MM/dd/yyyy HH:mm:ss");
            _fits.WriteNewCopySubImageInt16(
                fileName, fitsPtr, range.FirstPixPtr, range.LastPixPtr,
                maskData, timestamp, out status);
            if (status != 0)
                _logger.Error($"Export failed: {_errorLookup.Describe(status)}");
            return status;
        }
        return SaveNewSubMaskInternal(fitsPtr, maskData, range, fileName);
    }
    return UpdateSubMaskInternal(fitsPtr, maskData, range);
}
```

`_fits`, `_logger`, `_clock`, and `_errorLookup` are all constructor-injected
interfaces. There is no `UnityEngine` import anywhere in `FitsMaskWriter.cs`, and
the native boundary can be replaced by a fake `IFitsIoCapability` in unit tests.

---

## 6. After CK Metrics (Projected — Day 13 snapshot)

### IFitsIoCapability / CAbiFitsIoCapability

| Metric | Before (FitsReader) | After | Delta |
|--------|---------------------|-------|-------|
| WMC | 105 | **9** interface methods; adapter methods CC=1 | reduced in domain code |
| CBO | 8 | 1-2 | reduced |
| RFC | 74 | adapter-only calls | moved out of domain service |
| LCOM | 1.00 | N/A for interface; adapter trade-off | improved in domain service |

The adapter remains deliberately thin. It is not the domain object being defended
by the CK delta; the defended unit is the kernel-side service that depends on the
interface.

### FitsPixelRange

| Metric | Value | Threshold | Verdict |
|--------|-------|-----------|---------|
| WMC | **7** | ≤ 20 | pass |
| DIT | 0 | ≤ 4 | pass |
| NOC | 0 | ≤ 5 | pass |
| CBO | **3** (Marshal, IDisposable, GC) | ≤ 14 | pass |
| RFC | **9** | ≤ 50 | pass |
| LCOM | **0.00** | ≤ 0.5 | pass |

### FitsMaskWriter

| Metric | Value | Threshold | Verdict |
|--------|-------|-----------|---------|
| WMC | **6** | ≤ 20 | pass |
| DIT | 1 (implements IFitsMaskWriter) | ≤ 4 | pass |
| NOC | 0 | ≤ 5 | pass |
| CBO | **5** (IFitsIoCapability, ILogger, IClock, IFitsErrorLookup, FitsPixelRange) | ≤ 14 | pass |
| RFC | **16** | ≤ 50 | pass |
| LCOM | **0.08** | ≤ 0.5 | pass |

### Summary Delta Table

| Class | WMC Δ | CBO Δ | RFC Δ | LCOM Δ | Unity dep? |
|-------|--------|--------|--------|---------|------------|
| FitsReader (removed) | −105 | — | — | — | was yes |
| IFitsIoCapability / CAbiFitsIoCapability | interface + thin adapter | +1 | adapter-only | — | **no** |
| FitsPixelRange | +7 | +3 | +9 | — | **no** |
| FitsMaskWriter | +6 | +5 | +16 | — | **no** |
| IFitsMaskWriter | +2 | +0 | +2 | — | **no** |

Net change: **−48 WMC** distributed across 4 focused classes; memory leak eliminated;
zero Unity dependencies in the data-I/O layer.

---

## 7. Dependency Graph

```
VolumeDataSet
    │  depends on
    ▼
IFitsMaskWriter  ◄── implemented by ── FitsMaskWriter
                                             │
                                     IFitsIoCapability (FITS_IO seam)
                                     FitsPixelRange   (memory ownership)
                                     ILogger          (log abstraction)
                                     IClock           (time abstraction)
                                     IFitsErrorLookup (error table)
                                             │
                                             ▼
                                     CAbiFitsIoCapability
                                             │
                                             ▼
                                     native FITS_IO plug-in ABI
```

No circular dependencies. All arrows point toward stable abstractions (interfaces)
or inward-only stable classes (value objects). Passes the Stable Dependencies
Principle.

---

## 8. SOLID and GRASP Compliance

| Principle | Status | Evidence |
|-----------|--------|----------|
| SRP | Satisfied | Four classes, one reason to change each |
| OCP | Satisfied | New FITS ABI implementations extend IFitsIoCapability without modifying FitsMaskWriter |
| LSP | N/A | No inheritance hierarchy introduced |
| ISP | Satisfied | IFitsMaskWriter exposes only SaveSubMask (2 methods); callers do not depend on mask-creation methods they do not use |
| DIP | Satisfied | FitsMaskWriter depends on IFitsIoCapability/ILogger/IClock/IFitsErrorLookup abstractions; nothing depends on UnityEngine.Debug |
| GRASP: Information Expert | Satisfied | FitsPixelRange is the only class that knows both the int[] and the IntPtr form of a pixel range |
| GRASP: Protected Variations | Satisfied | IFitsIoCapability encapsulates FITS ABI variation; the service is shielded |
| GRASP: Indirection | Satisfied | IFitsMaskWriter acts as indirection between VolumeDataSet and CFITSIO calls |

---

## 9. Testability Impact

| Test scenario | Before | After |
|---|---|---|
| SaveSubMask with new file | Requires live FITS file + Unity Play-mode | Pure C# unit test with fake IFitsIoCapability |
| SaveSubMask memory correctness | Not testable | FitsPixelRange.Dispose() verifiable with mock allocator |
| FitsErrorMessage unknown code | Throws KeyNotFoundException | IFitsErrorLookup.Describe() returns safe fallback |
| Log output verification | Not possible (Debug.Log global side-effect) | ILogger mock captures all log calls |

Branch/line coverage target for `FitsMaskWriter`: ≥ 70 % (domain class target).
`CAbiFitsIoCapability` is covered by integration/ABI tests; `FitsMaskWriter` is
covered by pure C# unit tests with a fake FITS capability.

The ABI-side target should be tested separately through the plug-in harness:

| ABI test scenario | Expected isolation |
|---|---|
| Mask write rejects null file, null region, null data or negative count | no Unity, direct vtable call with fake/invalid handles |
| Region bounds are validated before CFITSIO write | synthetic FITS fixture, no Unity scene |
| Voxel count must match region size | direct plug-in call with synthetic int16 buffer |
| CFITSIO errors map to ABI status codes | adapter-level test double or temporary invalid FITS path |
| Caller-owned input buffer is not freed by the plug-in | address/lifetime verified by harness-owned buffer |

---

## 10. Files in This Worked Example

```
WE1_FitsReader_SaveSubMask/
├── WE1_Design_Document.md          ← this file
├── diagrams/
│   ├── before_FitsReader_class.puml
│   └── after_FitsReader_class.puml
├── code/
│   ├── before-csharp/
│   │   └── FitsReader_SaveSubMask_annotated.cs
│   ├── after-csharp/
│   │   ├── IFitsMaskWriter.cs
│   │   ├── IFitsIoCapability.cs
│   │   ├── ILogger.cs
│   │   ├── IClock.cs
│   │   ├── IFitsErrorLookup.cs
│   │   ├── FitsPixelRange.cs
│   │   ├── FitsMaskWriter.cs
│   │   └── FitsNativeBridge.cs     (low-level P/Invoke excerpt used by adapter)
│   └── abi-excerpts/
│       ├── README.md
│       ├── legacy_to_abi_mapping.md
│       ├── fits_plugin_write_mask_subcube_excerpt.cpp
│       └── cfitsio_adapter_write_mask_excerpt.cpp
└── metrics/
    └── CK_Metrics_Delta.md
```
