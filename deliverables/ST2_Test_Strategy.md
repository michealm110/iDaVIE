# ST2 Sub-team Test Strategy: Data I/O and FITS/WCS Plug-ins

**Sub-team:** Apaties IV (Team Beta, Sub-team 2 - Data I/O and FITS/WCS Plug-ins)  
**Authors:** Matthew Fitzgerald, Adam Ryan, Dillon Lynch, Micheal McMagh  
**Version:** 1.0 | **Date:** 31 May 2026 | **Status:** Draft  
**Reference standards:** SWEBOK v4 Ch.5 (Verification and Validation), SWEBOK v4 Ch.7 (Quality Assurance), ISO/IEC 25010:2023 (Maintainability), iDaVIE Plug-in ABI Contract v2

## 1. Purpose

This document defines how Sub-team 2 will verify the refactored data plumbing against the assignment brief and the requirements baseline in [ST2_Requirements_Document.md](./ST2_Requirements_Document.md). It covers the test strategy for the plug-in architecture, not the implementation details of the plug-ins themselves.

The goal is to prove three things:

1. The plug-ins conform to the Team 1 ABI v2 contract.
2. The plug-ins reproduce the observable behaviour required by the legacy application.
3. The test suite runs without Unity and can be executed in CI.

## 2. Test Objectives

The test strategy is organised around the maintainability and correctness goals in the requirements document:

- `NFR-TST-1`: domain testable without the engine.
- `NFR-TST-2`: high coverage and mockable logic.
- `NFR-MFY-2`: volatile libraries isolated behind adapters.
- `NFR-MFY-3`: forward-compatible ABI layout.

The main functional targets are:

- `FR-IO` and `FR-EXT` for FITS I/O and multi-extension access.
- `FR-WCS` for coordinate transforms.
- `FR-STAT`, `FR-DSMP`, and `FR-SRCF` for data operations.
- `FR-GEN` for behavioural parity with the legacy code.

## 3. Test Layers

### 3.1 Unit Tests

Unit tests cover internal modules and pure logic that can be exercised without loading a plug-in through the ABI.

Examples:

- FITS header parsing helpers.
- CFITSIO adapter status mapping.
- Region validation and coordinate translation.
- Statistics calculations on synthetic arrays.
- Downsampling strategy dispatch.
- Source aggregation and derived metric calculations.

Unit tests should run fast, require no Unity installation, and be deterministic.

### 3.2 ABI Conformance Tests

ABI tests load plug-ins through `dlopen`/`LoadLibrary`, obtain `idv_plugin_entry`, resolve capability descriptors, and exercise each advertised vtable.

These tests verify:

- manifest shape and version negotiation
- capability discovery
- struct size validation
- `idv_status_t` values and error paths
- handle ownership and release semantics
- buffer metadata via `get_buffer_info`
- shutdown cleanliness and repeat load/unload

The existing native harness in `refactoring-examples/subteam2/abi-prototype/tests/plugin_harness.cpp` is the starting point for this layer.

### 3.3 Integration Tests

Integration tests combine multiple capabilities without Unity.

Examples:

- FITS open -> read header -> read region -> compute statistics.
- FITS header -> WCS frame creation -> coordinate transform.
- FITS region -> downsampling -> stats on the downsampled output.
- Mask volume -> source finding -> per-source statistics.

These tests validate the expected handoff between capabilities and catch mismatches in metadata, ownership, and axis conventions.

### 3.4 Property-Based Tests

Property-based tests are required for the numerically sensitive paths.

Required properties:

- FITS round-trip: reading a synthetic cube and then re-reading the same data after write path support should preserve shape and numeric bounds within the expected scalar tolerance.
- WCS round-trip: pixel -> world -> pixel should return the original coordinates within a small tolerance for supported frames.
- Downsampling invariants: output dimensions must match the request and finite-value constraints must hold.
- Source metrics invariants: derived source statistics must remain consistent under repeated evaluation of the same mask and coordinate context.

These tests should use generated inputs as well as a small fixed corpus.

## 4. Reference Corpus

The test suite should use both synthetic fixtures and public reference data.

Synthetic fixtures:

- small 2D and 3D FITS images
- int16 mask cubes
- multi-HDU FITS files
- simple table HDUs
- WCS edge cases with known transforms

Public corpus:

- Astropy FITS images and cubes for basic read and WCS checks
- public VOTable examples for schema and metadata handling
- representative MUSE or similar 3D cubes for realistic header and spectral-axis checks

The corpus should stay small enough for CI, but broad enough to cover the major format and coordinate cases in the requirements baseline.

## 5. Isolation Strategy

The conformance suite must run without Unity, SteamVR, or the editor.

The isolation rules are:

- tests load native plug-ins directly
- the harness provides fake or minimal host services
- no Unity scene lifecycle is required
- no rendering or texture upload is part of plug-in correctness tests

Unity-specific behaviour, such as texture upload and UI integration, belongs to a separate client/render test layer owned by the downstream integration work.

## 6. Tooling and CI

The recommended test stack is:

- native unit tests for internal modules
- the ABI harness for plug-in conformance
- sanitiser-enabled builds for memory and UB checks
- coverage reporting for the domain code

CI should run the suite on a machine without Unity installed. The minimum gating set is:

1. build the native plug-ins
2. run the ABI conformance harness
3. run the unit tests
4. run the property-based tests
5. run sanitiser builds at least on Linux

## 7. Coverage Targets

The acceptance target is not "100% everywhere". The target is:

- 100% of public ABI entry points exercised by the conformance harness
- 100% of capability discovery and lifecycle code exercised
- high branch coverage for adapter and validation logic
- broad fixture coverage for format and WCS edge cases

The important quality gate is that all declared capabilities behave consistently across the harness and corpus, and that unsupported operations fail with the correct `idv_status_t`.

## 8. Traceability

Traceability should be maintained from:

- requirements IDs in [ST2_Requirements_Document.md](./ST2_Requirements_Document.md)
- to design-level test cases in the three plug-in design documents
- to executable tests in the native harness and unit test suite

The test strategy is therefore the bridge between the requirements baseline, the ABI contract, and the actual test code.

## 9. Summary

Sub-team 2 will verify the refactor with a layered, Unity-independent test strategy:

- unit tests for internal logic
- ABI conformance tests for plug-in loading and capability use
- integration tests for capability handoff
- property-based tests for FITS and WCS correctness
- corpus-based regression tests for realistic data

This aligns with SWEBOK V and VII emphasis on validation, verification, and measurable quality criteria, while keeping the test surface focused on the plug-in architecture rather than the Unity client.
