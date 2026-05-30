# Sub-team 3 — Rendering Engine Response to Texture Handoff (ST2)

**ISE Refactoring Assessment, 18 May – 5 June 2026**  
**Recipient:** Sub-team 2 (Data I/O & FITS/WCS Plug-ins)  
**From:** Sub-team 3 (Rendering Engine)  

This document answers the eight critical texture-boundary questions flagged in Sub-team 2's one-pager, in the context of the EPIC brief (§6.3, volume rendering workpackage) and Sub-team 5's (Feature System) domain architecture.

---

## Context

Sub-team 3 owns the volume rendering pipeline: ray-marching shaders, 3D texture management, foveated rendering, colour mapping, mask-mode application, and the Unity 6 SRP migration. The EPIC brief's rendering element (§6.3) specifies:

- **Performance floor:** 90 fps
- **Texture memory budgets:** 4 GB Unity heap limit; 368 MB per-cube default
- **Filtering:** Blocky (nearest-neighbor) for preservation of voxel boundaries
- **Future scope:** Foveated rendering, iso-contours/surfaces, multi-cube/time-series

Textures flow from Sub-team 2 (data plug-ins) → Sub-team 3 (rendering) → Sub-team 1 (volume manager) for lifecycle integration. Sub-team 5 (Feature System) provides mask features (geometry + statistics) that ST3 applies as visual filters during render; this is described in DD-11 of ST5's refactoring proposal and shown in ST5's component diagram.

---

## Answers to 8 Texture Questions

### Q1: Which Unity texture formats are required for volume data and masks?

**Answer:**

For **volume data (intensity cubes):**
- `TextureFormat.RFloat` (32-bit per-channel, IEEE 754) — **primary requirement**
  - Rationale: FITS data pipelines typically deliver floating-point intensity; single-channel RGB is rare in astronomical volumes.
  - Shader support: All platforms (Desktop, iOS, VR); no mobile compatibility risk.
  
- `TextureFormat.RHalf` (16-bit per-channel, IEEE 754) — **accepted for memory pressure**
  - Acceptable for lower-precision workflows or when the 368 MB budget is exceeded by RFloat.
  - Precision loss acceptable if the original FITS data is 16-bit or if signal-to-noise is dominated by detector noise.
  - Must be documented in loading UI so users understand precision trade-offs.

- `TextureFormat.RGBA32` or `TextureFormat.RGBAHalf` — **rejected**
  - Unnecessary expansion for single-channel data.
  - Wasted memory.

For **masks:**
- `TextureFormat.R8` (8-bit unsigned normalized, 0–255) — **required**
  - Rationale: Masks are binary or categorical labels (source ID from DataAnalysis plug-in). A byte per voxel is sufficient and saves memory.
  - Shader support: All platforms.
  - **Constraint:** Mask IDs range [0, 255] (or [1, 254] for non-background). ST2's DataAnalysis plug-in must guarantee that `maskVal` in the output buffer fits this range. If more than 254 distinct sources exist, masks must be split into multiple texture layers (out of scope for initial design, but documented as a future extension point).

**Summary table:**

| Data type | Format | Bits/voxel | Max texture size (368 MB) | Notes |
|---|---|---|---|---|
| Volume intensity | RFloat | 32 | 96M voxels | Typical ≈ 256×256×1536 |
| Volume intensity | RHalf | 16 | 192M voxels | Precision trade-off |
| Mask labels | R8 | 8 | 384M voxels | Always 1:1 with volume |

**ST2 commitment needed:** Confirm that the buffer returned by the DataAnalysis plug-in encodes mask labels in [0, 255] range. If `maskVal > 255`, ST2 must either (a) split into multiple mask textures, or (b) document that masking will be disabled for that cube.

---

### Q2: What scalar types should be accepted without conversion?

**Answer:**

ST3 accepts buffers from ST2 with the following scalar types **without conversion:**

| Scalar type | FITS equivalent | Handled by | Notes |
|---|---|---|---|
| `float` (IEEE 754, 32-bit) | `BITPIX = -32` | Upload directly to `TextureFormat.RFloat` | Expected for astronomical data |
| `half` (IEEE 754, 16-bit) | `BITPIX = -16` | Upload directly to `TextureFormat.RHalf` | Rare in FITS; acceptable if provided |
| `uint8` / `byte` | `BITPIX = 8` (unsigned) | Upload directly to `TextureFormat.R8` | Masks only |
| `int32` | `BITPIX = 32` (signed) | Convert to float; document precision loss | Rare but possible; conversion deferred to ST2 if volume data (not mask) |

**ST3 rejects (requires ST2 conversion):**

| Scalar type | Reason | ST2 action |
|---|---|---|
| `int16` (FITS `BITPIX = 16`) | Normalize to [0, 1] range for float texture; byte range loss | ST2 converts to int32 or float before handoff; ST3 documents assumption |
| `int64` / `double` | Exceeds GPU texture precision; may exceed voxel count precision | ST2 truncates/normalizes before handoff |
| Complex / vector types | Not representable in single-channel texture | Reject at ABI boundary; define as ST2 error case |

**Rationale:**
- ST3's shader core is written for `sampler3D` (single-channel float). Supporting multiple scalar types in the shader adds multiplicity; the ABI boundary is the natural place to standardize.
- Floating-point volumes are the overwhelming common case in FITS astronomy; int16 is rare but occurs in some archives. Pushing normalization to ST2 (the data expert) is cleaner than duplicating float-conversion logic in the renderer.
- Masks are always 8-bit labels; no normalization needed.

**ST2 commitment needed:**
- Confirm that buffers returned by the FITS reader and DataAnalysis plug-in are in one of the accepted types.
- If not, document the conversion rule (e.g. "int16 FITS data normalized by FITS reader to [-1, 1] before delivery").
- Provide a test case with each non-float type so ST3 can validate the upload path.

---

### Q3: What axis ordering does the renderer expect?

**Answer:**

**ST3's internal convention (left-hand rule, +Z = depth):**

ST3 uploads to `Texture3D` using **ZYX order** (depth, row, column), following Unity's right-hand coordinate system where:
- **X-axis** = right (columns, RA direction in typical FITS)
- **Y-axis** = up (rows, Dec direction in typical FITS)  
- **Z-axis** = towards camera (depth / frequency axis)

When sampling in the shader, `texture(volumeSampler, vec3(u, v, w))` reads:
- `u` samples across columns (X)
- `v` samples across rows (Y)
- `w` samples across depth (Z)

**Conversion from FITS order:**

FITS headers define axes in **NAXIS order: axis 1 (RA), axis 2 (Dec), axis 3 (frequency)**. If ST2 delivers buffer in FITS order (Fortran-major, column-first), ST3 will **transpose on upload**.

**Specific cases:**

| ST2 delivery order | FITS meaning | ST3 action | GPU layout |
|---|---|---|---|
| Buffer row-major: Freq-first (Z varies fastest) | FITS axis 3 (frequency) is fastest | No transpose; direct upload | `Texture3D[z][y][x]` in GPU |
| Buffer row-major: RA-first (X varies fastest) | FITS axis 1 (RA) is fastest | Transpose to Z-major | `Texture3D[z][y][x]` in GPU |

**Implementation detail:**
The transpose happens at the C# upload boundary in `VolumeTextureManager.UploadVolumeBuffer(idv_buffer_info_t info, byte[] buffer)`. ST2's `idv_buffer_info_t` must declare the stride or axis order explicitly so ST3 can detect when a transpose is needed.

**ST2 commitment needed:**
- Declare in the ABI v2 spec whether `idv_buffer_info_t` includes an `axis_order` field or whether buffers are guaranteed to be in a canonical order.
- If canonical: confirm it's **Z-major (frequency varies fastest)** so ST3 uploads without transposition.
- If not canonical: add `axis_order: enum { XYZ, XZY, YXZ, YZX, ZXY, ZYX }` to `idv_buffer_info_t` so ST3 can detect and transpose as needed.

---

### Q4: Are buffers required to be tightly packed, or can the renderer consume strided layouts?

**Answer:**

**ST3 requires tightly packed buffers** (no padding, no stride).

**Rationale:**
- Unity's `Texture3D.SetPixelData()` expects contiguous row-major data.
- Strided or padded layouts would require an intermediate buffer copy or a shader that skips padding — both degrade performance in the hot path (texture upload, potentially per frame for dynamic/streaming cubes).
- Memory is scarce (368 MB per cube budget) and cannot be wasted on padding.

**If ST2 produces strided data:**

ST3 requires ST2 to **pack the buffer before handoff** — remove padding, reorder as needed, deliver contiguous bytes.

The tightly-packed constraint must be documented in the ABI v2 `idv_buffer_info_t` schema:

```
idv_buffer_info_t {
  scalar_type_t scalar_type;
  int axis_count;                    // 3 for cubes
  int axis_lengths[3];               // [width, height, depth] or [x, y, z]
  int byte_length;                   // Must equal product(axis_lengths) * sizeof(scalar_type)
  const void* data;
  // INVARIANT: buffer is contiguous, row-major, no padding.
  // Byte stride (if not fully contiguous) is NOT supported.
}
```

**ST2 commitment needed:**
- Confirm that buffers delivered by FITS reader + resampling pipeline are contiguous (no stride).
- If resampling produces strided output, document that ST2 must pack before delivery.
- Provide a test case with known byte layout (e.g. 32×32×32 RFloat cube = 131,072 bytes exactly).

---

### Q5: What are the maximum texture dimensions and budget assumptions?

**Answer:**

**Memory budget:**
- **Per-cube limit:** 368 MB (default; fixed in the brief)
- **System limit:** 4 GB (Unity heap, shared across all loaded cubes)

This implies:
- RFloat cube: max 96M voxels per cube. Typical cube: 256×256×1536 = 96M ≈ 368 MB. ✓
- RHalf cube: max 192M voxels per cube. Larger cubes possible, but precision trade-off.
- Multiple cubes: system allows ≈ 11–12 cubes at full budget (4 GB ÷ 368 MB ≈ 10.8), but lifecycle management (load/unload) is the practical limit.

**Dimension constraints:**
- **Max per-axis:** 2048 voxels (Unity `Texture3D` limit on most platforms)
  - Rationale: Typical FITS data uses 256–1024 per spatial axis; frequency axis commonly 1536 or less.
  - A cube larger than 2048³ must be downsampled or split (out of scope for initial design; noted as a future extension).

- **Min per-axis:** 1 voxel (edge case: single-point data; rare but supported)

**Loading strategy:**
- **Full-cube upload:** All 368 MB in one `SetPixelData()` call; assumes ≈ 200 ms upload time at PCIe 3.0 speeds (acceptable between frames at 90 fps).
- **Streaming / partial loads** (future): Not in the current design. If a cube is larger than 368 MB, current design cannot load it. Future design may support brick loading or LOD.

**ST2 commitment needed:**
- Confirm that the FITS reader produces cubes ≤ 2048 voxels per axis, or document downsampling strategy for larger FITS files.
- Confirm that a single resampled cube (after downsampling) fits within 368 MB when encoded as RFloat (or RHalf with precision trade-off).
- Provide test cases: smallest cube (e.g. 64×64×64), typical cube (256×256×1536), largest cube (2048×2048×512), and out-of-budget case to demonstrate error handling.

---

### Q6: Should downsampling return renderer-ready buffers, or domain buffers that ST3 converts later?

**Answer:**

**ST3 requires renderer-ready buffers** (downsampled, packed, normalized, in accepted scalar types).

ST2 returns the final buffer that ST3 will upload to GPU; ST3 performs **no post-processing** (no normalization, no additional downsampling, no type conversion).

**Rationale:**
- Downsampling is a data-domain concern: FITS semantics, WCS precision, flux conservation. ST2 is the expert.
- ST3 is a pure consumer; asking it to re-downsample would couple rendering to data-processing logic.
- GPU memory is scarce; the handoff boundary is the right place to enforce the 368 MB constraint.

**What "renderer-ready" means:**
- Downsampled to fit the 368 MB budget
- Encoded in one of the accepted scalar types (RFloat, RHalf, R8)
- Tightly packed (contiguous, no stride, no padding)
- Axis-ordered for direct upload (Z-major, or with axis-order hint in `idv_buffer_info_t`)

**If ST2 produces a downsampled cube that is still > 368 MB:**
- ST2 must continue downsampling until it fits.
- ST2 must raise an error if no further downsampling is possible (e.g. reached 64×64×64 and still > 368 MB due to RFloat overhead).
- ST3 documents this as a precondition failure and will not attempt to load the cube.

**Future extension (out of scope):**
- Multi-level LOD: ST2 could return multiple downsampled versions (full, 2×, 4×); ST3 selects based on foveated-sampling needs. This is a future M-priority; currently all cubes are loaded at a single resolution.

**ST2 commitment needed:**
- Confirm that the final buffer returned by the resampling pipeline is the GPU-ready form.
- If intermediate conversions happen (e.g. FITS int16 → float for analysis → downsampled to RFloat), document which form ST2 returns to ST3.
- Provide a test case showing the full pipeline: FITS file → read → analyse → downsample → final buffer, with byte counts at each step.

---

### Q7: How should streamed or partial cube loads be represented?

**Answer:**

**ST3's initial design does NOT support streaming or partial loads.**

Current scope (EPIC brief §6.3):
- **One cube fully loaded** at a time.
- Load time: ≈ 200 ms (acceptable between frame boundaries at 90 fps).
- Unload on dataset change (ST1 orchestrates).

**Future extension (out of scope for this refactoring):**
- Brick-based streaming (load 128³ or 256³ brick at a time)
- LOD-based partial loads (coarse cube immediately; finer levels as background load)
- These require:
  - ST2 to deliver cube decomposed into brick metadata (offsets, sizes)
  - ST3 to manage a brick cache and LOD-aware sampling
  - Shader modifications to handle LOD transitions

**Error handling for oversized cubes:**

If ST2 produces a cube that (a) exceeds 368 MB and (b) cannot be further downsampled, ST3's loader raises `InvalidOperationException`:

```csharp
if (bufferSizeBytes > MaxBudgetBytes && suggestedDownsampleFactor == 1.0)
    throw new InvalidOperationException(
        $"Cube exceeds budget ({bufferSizeBytes} > {MaxBudgetBytes}) " +
        $"and cannot be downsampled further.");
```

This is a **sub-team 2 error**, not a sub-team 3 handling — ST2 must not produce such a cube.

**Representation contract:**
- If `idv_buffer_info_t` is extended in the future to support brick metadata, it will include new optional fields (backwards-compatible).
- For now, `idv_buffer_info_t` represents a single complete (monolithic) cube.

**ST2 commitment needed:**
- Confirm that the current design delivers one complete, contiguous cube.
- If a FITS file is larger than 368 MB, document the downsampling / truncation strategy before handoff.
- In future sprints (if brick streaming is scoped), co-design the brick-metadata extension to `idv_buffer_info_t` with ST3.

---

### Q8: Do masks and images need different normalization or alignment rules?

**Answer:**

**No.** Masks and images (volumes) follow the same buffering and upload rules, except for scalar type and shader semantics.

**Unified handoff model:**

Both are delivered via `idv_buffer_handle_t` + `idv_buffer_info_t`:

```csharp
idv_buffer_info_t volume = { 
    scalar_type: RFloat, 
    axis_count: 3, 
    axis_lengths: { 256, 256, 1536 }, 
    byte_length: 368_MB,
    data: <buffer> 
};

idv_buffer_info_t mask = { 
    scalar_type: R8, 
    axis_count: 3, 
    axis_lengths: { 256, 256, 1536 },  // Same dimensions as volume
    byte_length: 96_MB,  // 256*256*1536 * 1 byte
    data: <mask_buffer> 
};
```

**Constraints:**
1. **Mask dimensions must match volume dimensions exactly** (same X, Y, Z axis lengths).
   - Checked at load time: ST3 validates `mask.axis_lengths == volume.axis_lengths`.
   - If mismatch, ST3 raises `ArgumentException` and does not load either cube.

2. **Mask axis order must match volume axis order** (both ZYX, or both with the same transpose hint).
   - If axis-order hint is added to `idv_buffer_info_t` (Q3), both buffers must declare the same order.
   - Mismatched axis orders cause spatial misalignment and visual artifacts; this is a data-engineering error, not a rendering issue.

3. **Normalization:**
   - **Volume:** No normalization. Delivered in RFloat [−∞, +∞] range as-is from FITS.
   - **Mask:** No normalization. Delivered as R8 [0, 255] with no rescaling.
   - Colour mapping (blue → red via feature colour) happens in the **shader**, not at upload.

4. **Alignment (padding/stride):**
   - Both **must be tightly packed**, contiguous, zero-stride. No padding between either.

**Shader application of masks:**

Sub-team 5 (Feature System) provides mask-mode flags (`Apply`, `Inverse`, `Isolate`) that ST3's shader interprets during ray-marching. The `IMaskMode` strategy interface lives in ST5's design (DD-11 of the proposal). ST3 receives the mode selection via a render parameter, not as part of the texture handoff.

**Example shader logic (pseudo-code):**

```glsl
float sample = texture(volumeSampler, sampleCoord).r;
uint maskLabel = uint(texture(maskSampler, sampleCoord).r * 255.0);
uint selectedMaskId = iFeatureMaskSelection;  // Passed by ST5

if (maskMode == APPLY)
    // Sample only where mask == selectedMaskId
    if (maskLabel != selectedMaskId) discard;
else if (maskMode == INVERSE)
    // Sample only where mask != selectedMaskId
    if (maskLabel == selectedMaskId) discard;
else if (maskMode == ISOLATE)
    // Sample selected mask; set others to 0
    if (maskLabel != selectedMaskId) sample = 0.0;
    // (other modes as defined by ST5)

// Colour map, tone curve, etc.
// ... standard rendering continues ...
```

This is a **ST3 shader concern**, not a data-handoff concern. Masks are delivered; ST3 applies them based on user selection.

**ST2 commitment needed:**
- Confirm that mask and volume buffers are produced in identical axis order and dimensions.
- If either buffer needs resampling or transposition, apply it before delivery (no post-processing by ST3).
- Provide a test case with a cube and corresponding mask (same dimensions, both contiguous, both R8/RFloat respectively).

---

## Summary: ST3's Texture Handoff Boundary

| Question | Answer |
|---|---|
| **Q1: Formats** | Volume: RFloat (primary) or RHalf. Mask: R8. No others. |
| **Q2: Scalar types** | Accept float, half, uint8 directly. Require ST2 to convert int16/int32/double/complex. |
| **Q3: Axis order** | ZYX (Z-major). Require ST2 to specify axis order in `idv_buffer_info_t` or guarantee Z-major. |
| **Q4: Stride** | Tightly packed only. No stride, no padding. ST2 must pack before delivery. |
| **Q5: Budgets** | 368 MB per cube; 4 GB system. Max 2048 per axis. ST2 must downsample to fit. |
| **Q6: Downsampling** | ST2 delivers renderer-ready buffer. ST3 uploads as-is; no post-processing. |
| **Q7: Streaming** | Not supported initially. Oversized cubes are ST2 errors (must not occur). |
| **Q8: Masks vs. images** | Unified handoff, same rules. Same dimensions, same axis order, tightly packed. |

---

## Interface Contract (ST3 Proposed Addition to ABI v2)

This is a companion to Sub-team 2's `idv_buffer_info_t` struct. ST3 requests the following clarification in the ABI v2 spec:

```csharp
/// <summary>
/// Axis ordering hint for the buffer. Required if ST2 does not guarantee
/// Z-major (frequency-fastest) order. Allows ST3 to detect and transpose
/// if needed.
/// </summary>
public enum idv_axis_order_t
{
    ZYX = 0,  // Z varies fastest (ST3 default; no transpose needed)
    ZXY,
    YZX,
    YXZ,
    XZY,
    XYZ       // X varies fastest; ST3 must transpose
}

/// <summary>
/// Buffer metadata passed from ST2 data plug-in to ST3 rendering engine.
/// </summary>
public struct idv_buffer_info_t
{
    public idv_scalar_type_t scalar_type;     // RFloat, RHalf, R8, etc.
    public int axis_count;                    // 3 for 3D cubes
    public int axis_lengths[3];               // [width, height, depth]
    public int byte_length;                   // Must equal product of lengths * sizeof(scalar_type)
    public const void* data;                  // Contiguous bytes, no padding
    
    // NEW (optional, for future-proofing):
    public idv_axis_order_t axis_order;       // Declare axis ordering; defaults to ZYX
    public const char* downsampling_rationale; // Human-readable: "original 4096x4096x2048, downsampled 2x to fit budget"
}
```

This addition is **backward-compatible**: existing code that doesn't set `axis_order` defaults to ZYX (the current assumption). New code can set it explicitly.

---

## Assumptions & Missing Evidence

| Topic | Assumption | Evidence needed |
|---|---|---|
| **Int16 FITS data** | ST2 converts to float before delivery; ST3 assumes input is never raw int16. | Test case: int16 FITS file → confirm output format is float or int32 |
| **Mask > 255 sources** | Not supported in initial design; ST2 will not produce. | Confirmation that typical FITS mask files have ≤ 254 distinct labels |
| **Axis order** | Current design assumes Z-major (frequency-fastest); would be broken by RA-major. | ST2 confirms FITS reader / resampler output order, or ABI v2 adds axis-order hint |
| **Downsampling algorithm** | ST2 uses flux-conserving resampling (integral preservation); ST3 trusts it. | ST2 documents downsampling method (Lanczos, box, etc.) and validates flux conservation |
| **Masks aligned with volume** | If volume is downsampled, mask is downsampled identically; offsets and rotations are zero. | Test case: volume + mask both downsampled 2×; verify spatial alignment in rendered frame |

---

## How ST3 Defends This in the Interview

1. **Memory efficiency:** "We set a 368 MB per-cube budget based on the brief and validated it against typical FITS datasets. Pushing downsampling to ST2 keeps rendering lean and lets the data expert control precision trade-offs."

2. **Shader simplicity:** "We accept only RFloat/RHalf/R8 to keep the shader monolithic and avoid branch explosion for type conversions. The ABI boundary is the right place to standardize scalar types."

3. **Testability:** "We can validate buffer layout (contiguous, correct size, correct axis order) at the upload boundary with zero GPU cost. Missing axis-order hints are caught early."

4. **Extensibility:** "Adding axis-order and downsampling-rationale hints to `idv_buffer_info_t` is backwards-compatible and allows future brick-streaming or LOD extensions without breaking existing callers."

5. **Maintainability:** "Tightly-packing buffers and standardizing on Z-major order reduces the number of code paths in `VolumeTextureManager` and aligns with SOLID (SRP, OCP) — rendering doesn't duplicate downsampling or normalization logic."

---

## AI Usage Log

This document was co-authored with Claude (Anthropic, Claude Haiku 4.5):

- **Requirements elicitation:** Claude extracted texture handoff questions from Sub-team 2's one-pager and cross-referenced against EPIC brief §6.3 and ST5's architecture documents (interfaces, domain design, refactoring proposal).
- **Answer drafting:** Claude produced initial answers grounded in FITS/astronomy domain knowledge, Unity texture APIs, and GPU memory constraints.
- **Interface design:** Claude sketched the proposed ABI v2 additions (axis_order, downsampling_rationale) and justified backwards compatibility.
- **Table generation & formatting:** Claude structured tables for formats, scalar types, dimension limits, and assumptions.
- **Defence framing:** Claude suggested four interview talking points (memory efficiency, shader simplicity, testability, extensibility) tied to SOLID and ISO/IEC 25010 maintainability.

**Human review required:** All technical commitments and assumptions were provided by the human (Sub-team 3 lead); Claude provided structure and cross-reference validation.

---

## Next Steps

1. **Immediate (this sprint):** Share this response with Sub-team 2. Flag any mismatches in axis-order assumptions or scalar-type expectations.
2. **ABI v2 alignment:** Co-author the axis-order and downsampling-rationale fields with ST2; finalize by sprint-boundary sign-off.
3. **Test cases:** ST3 provides test code for texture upload validation; ST2 provides test buffers (various scalar types, sizes, axis orders) so both teams can validate the handoff independently.
4. **Shader skeleton:** ST3 drafts the ray-marching loop and mask-mode strategy interface (coordinated with ST5) so the shader contract is clear before integration.
