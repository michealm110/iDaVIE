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

## WE2: MaskEditService Extraction

`WE2_MaskEditService` is a supporting worked example for the mask-editing boundary
between ST2 and rendering/client code. It extracts mask lifecycle, painting,
undo/redo and persistence concerns from `VolumeDataSetRenderer` into
`MaskEditService`.

It is useful evidence for ST2/ST3/ST4/ST6 interface alignment, but it is not a direct replacement for the assignment's WCS worked-example requirement. If used as one of the two formal ST2 examples, the submission should explicitly justify why mask persistence is being counted instead of a WCS pure-function plug-in example.

## Remaining Worked Example Gap

The assignment explicitly asks for WCS coordinate transformations as a pure function plug-in with no Unity dependency. That should still be produced or clearly justified as out of scope if `WE2` is retained as the second formal example.
