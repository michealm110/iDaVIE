# Sub-team 2 Plug-in Harness Prototype

This directory contains a small native prototype for the Sub-team 2 plug-in architecture.

It demonstrates:

- the Team 1 ABI v2 shape: one `idv_plugin_entry` export, a manifest, capability descriptors, and handle-first vtables;
- a small `IDV_CAPABILITY_FITS_IO` implementation in `fits_lite_plugin`;
- a small `IDV_CAPABILITY_STATISTICS` implementation in `stats_plugin`;
- a `dlopen`-based conformance harness that loads both plug-ins without Unity.

This is a refactoring example, not a production replacement for `idavie_native`.

## Build

```sh
make -C refactoring-examples/subteam2
```

## Run

```sh
make -C refactoring-examples/subteam2 test
```

The harness uses `Data/SampleData/test_volume.fits` from the repository. The FITS example plug-in intentionally implements a small subset of FITS: primary image HDU metadata and region reads for simple numeric image cubes. A production FITS plug-in would use the CFITSIO adapter described in `SUBTEAM2_DATA_PLUGINS.md`.
