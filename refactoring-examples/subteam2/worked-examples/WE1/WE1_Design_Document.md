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

The refactoring applies **three SOLID principles** to `SaveSubMask` specifically:

### 4.1 Single Responsibility — split into four units

```
FitsNativeBridge          (P/Invoke declarations only; no logic)
FitsPixelRange            (owns the fPix/lPix unmanaged memory pair)
IFitsMaskWriter           (interface seam for testing)
FitsMaskWriter            (implements IFitsMaskWriter; no Unity dependency)
```

The class diagram is in `diagrams/after_FitsReader_class.puml`.

### 4.2 Dependency Inversion — introduce IFitsMaskWriter

`VolumeDataSet` will depend on `IFitsMaskWriter`, not on the static `FitsReader`
class. This enables a `MockFitsMaskWriter` in unit tests without a FITS file on disk.

### 4.3 Open/Closed — error reporting via injected ILogger

Replacing `Debug.Log` calls with a constructor-injected `ILogger` means the class
can be opened for new log destinations (structured logs, file sink) without modifying
the mask-writing logic.

### 4.4 GRASP: Information Expert

`FitsPixelRange` holds both the managed `int[]` arrays and their unmanaged
`IntPtr` counterparts. It is the information expert for pixel-range memory because it
is the only object that knows both representations.

---

## 5. After Code (Refactored)

Full source files are in `code/after/`. A summary follows.

### 5.1 FitsPixelRange — fixes the memory leak

```csharp
// code/after/FitsPixelRange.cs  (key excerpt)
public sealed class FitsPixelRange : IDisposable
{
    public IntPtr FirstPixPtr { get; }
    public IntPtr LastPixPtr  { get; }

    private bool _disposed;

    public FitsPixelRange(int[] firstPix, int[] lastPix)
    {
        FirstPixPtr = Marshal.AllocHGlobal(sizeof(int) * firstPix.Length);
        LastPixPtr  = Marshal.AllocHGlobal(sizeof(int) * lastPix.Length);
        Marshal.Copy(firstPix, 0, FirstPixPtr, firstPix.Length);
        Marshal.Copy(lastPix,  0, LastPixPtr,  lastPix.Length);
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
// code/after/FitsMaskWriter.cs  (key excerpt)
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
            FitsNativeBridge.FitsWriteNewCopySubImageInt16(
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

`_logger`, `_clock`, and `_errorLookup` are all constructor-injected interfaces —
no `UnityEngine` import anywhere in `FitsMaskWriter.cs`.

---

## 6. After CK Metrics (Projected — Day 13 snapshot)

### FitsNativeBridge

| Metric | Before (FitsReader) | After | Delta |
|--------|---------------------|-------|-------|
| WMC | 105 | **47** | −58 |
| CBO | 8 | 1 | −7 |
| RFC | 74 | 47 | −27 |
| LCOM | 1.00 | 1.00* | 0 |

> *Still 1.00 because it remains a static declarations-only class. Justified as
> an Adapter boundary trade-off — documented in ADR-04.

### FitsPixelRange

| Metric | Value | Threshold | Verdict |
|--------|-------|-----------|---------|
| WMC | **4** | ≤ 20 | pass |
| DIT | 0 | ≤ 4 | pass |
| NOC | 0 | ≤ 5 | pass |
| CBO | **3** (Marshal, IDisposable, GC) | ≤ 14 | pass |
| RFC | **7** | ≤ 50 | pass |
| LCOM | **0.00** | ≤ 0.5 | pass |

### FitsMaskWriter

| Metric | Value | Threshold | Verdict |
|--------|-------|-----------|---------|
| WMC | **6** | ≤ 20 | pass |
| DIT | 1 (implements IFitsMaskWriter) | ≤ 4 | pass |
| NOC | 0 | ≤ 5 | pass |
| CBO | **5** (ILogger, IClock, IFitsErrorLookup, FitsNativeBridge, FitsPixelRange) | ≤ 14 | pass |
| RFC | **16** | ≤ 50 | pass |
| LCOM | **0.08** | ≤ 0.5 | pass |

### Summary Delta Table

| Class | WMC Δ | CBO Δ | RFC Δ | LCOM Δ | Unity dep? |
|-------|--------|--------|--------|---------|------------|
| FitsReader (removed) | −105 | — | — | — | was yes |
| FitsNativeBridge | +47 | +1 | +47 | — | **no** |
| FitsPixelRange | +4 | +3 | +7 | — | **no** |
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
                                     FitsNativeBridge (P/Invoke bridge)
                                     FitsPixelRange   (memory ownership)
                                     ILogger          (log abstraction)
                                     IClock           (time abstraction)
                                     IFitsErrorLookup (error table)
```

No circular dependencies. All arrows point toward stable abstractions (interfaces)
or inward-only stable classes (value objects). Passes the Stable Dependencies
Principle.

---

## 8. SOLID and GRASP Compliance

| Principle | Status | Evidence |
|-----------|--------|----------|
| SRP | Satisfied | Four classes, one reason to change each |
| OCP | Satisfied | New mask formats extend via IFitsMaskWriter without modifying FitsMaskWriter |
| LSP | N/A | No inheritance hierarchy introduced |
| ISP | Satisfied | IFitsMaskWriter exposes only SaveSubMask (2 methods); callers do not depend on mask-creation methods they do not use |
| DIP | Satisfied | FitsMaskWriter depends on ILogger/IClock/IFitsErrorLookup abstractions; nothing depends on UnityEngine.Debug |
| GRASP: Information Expert | Satisfied | FitsPixelRange is the only class that knows both the int[] and the IntPtr form of a pixel range |
| GRASP: Protected Variations | Satisfied | FitsNativeBridge encapsulates all CFITSIO ABI variation; the rest of the layer is shielded |
| GRASP: Indirection | Satisfied | IFitsMaskWriter acts as indirection between VolumeDataSet and CFITSIO calls |

---

## 9. Testability Impact

| Test scenario | Before | After |
|---|---|---|
| SaveSubMask with new file | Requires live FITS file + Unity Play-mode | Pure C# unit test with MockFitsMaskWriter |
| SaveSubMask memory correctness | Not testable | FitsPixelRange.Dispose() verifiable with mock allocator |
| FitsErrorMessage unknown code | Throws KeyNotFoundException | IFitsErrorLookup.Describe() returns safe fallback |
| Log output verification | Not possible (Debug.Log global side-effect) | ILogger mock captures all log calls |

Branch/line coverage target for `FitsMaskWriter`: ≥ 70 % (domain class target).
`FitsNativeBridge` is excluded from strict coverage targets (Unity-bound DllImport).

---

## 10. Files in This Worked Example

```
WE1/
├── WE1_Design_Document.md          ← this file
├── diagrams/
│   ├── before_FitsReader_class.puml
│   └── after_FitsReader_class.puml
├── code/
│   ├── before/
│   │   └── FitsReader_SaveSubMask_annotated.cs
│   └── after/
│       ├── IFitsMaskWriter.cs
│       ├── ILogger.cs
│       ├── IClock.cs
│       ├── IFitsErrorLookup.cs
│       ├── FitsPixelRange.cs
│       ├── FitsMaskWriter.cs
│       └── FitsNativeBridge.cs     (excerpt — P/Invoke declarations only)
└── metrics/
    └── CK_Metrics_Delta.md
```
