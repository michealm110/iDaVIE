# ST2 Worked Refactoring Examples

This directory contains Sub-team 2 worked examples for the refactoring assignment. These examples are design-level evidence, not production replacements for the current iDaVIE code.

## WE1: FitsReader SaveSubMask

`WE1_FitsReader_SaveSubMask` is the primary ST2 worked example that matches the
assignment requirement for a before/after `FitsReader` method including
unmanaged-memory ownership.

It covers:

- `FitsReader.SaveSubMask` before/after
- a C# kernel-side/application-layer refactor for direct CK comparison
- unmanaged `IntPtr` lifetime and `IDisposable` ownership
- removal of Unity logging from data-I/O logic
- interface/test-double boundaries via `IFitsMaskWriter` and `IFitsIoCapability`
- ABI v2 target mapping from legacy `SaveSubMask` to the FITS I/O capability
- CFITSIO adapter excerpts for an ABI-backed mask subcube write
- CK metric delta and SOLID/GRASP audit
- PlantUML before/after diagrams

## WE2: AstTool WCS Transform

`WE2_AstTool_WcsTransform` is the second formal ST2 worked example required by
the assignment. It shows `AstTool.Transform3D` recast as a Unity-free, pure WCS
coordinate transform service over the `WCS_TRANSFORM` ABI capability.

It covers:

- the current static `AstTool` / `idavie_native` boundary
- raw AST pointer leakage through `IntPtr`
- `forward` boolean replacement with explicit coordinate-space request values
- batch transform shape for WCS coordinate conversion
- interface/test-double boundary via `IWcsTransformCapability`
- ABI mapping to `idv_wcs_transform_v1_t.transform_points`
- CK metric delta and SOLID/GRASP audit
- PlantUML before/after diagrams

## WE3: MaskEditService Extraction

`WE3_MaskEditService` is supporting evidence for the mask-editing boundary
between ST2 and rendering/client code. It extracts mask lifecycle, painting,
undo/redo and persistence concerns from `VolumeDataSetRenderer` into
`MaskEditService`.

It remains useful for ST2/ST3/ST4/ST6 interface alignment, but WE1 and WE2 are
the two formal assignment worked examples.
