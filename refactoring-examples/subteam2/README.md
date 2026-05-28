# Sub-team 2 Plug-in Harness Prototype

This directory contains a small native prototype for the Sub-team 2 plug-in architecture.

It demonstrates:

- a stable C-style kernel plug-in ABI;
- a data-format capability implemented by `fits_lite_plugin`;
- a data-operation/statistics capability implemented by `stats_plugin`;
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
