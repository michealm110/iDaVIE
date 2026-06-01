# Sub-team 2 Refactoring Examples

This directory contains two different kinds of Sub-team 2 evidence. They are kept
separate because they answer different assignment questions.

```text
subteam2/
├── abi-prototype/      # runnable C/C++ plug-in ABI prototype
└── worked-examples/    # C# before/after worked refactoring examples
```

## ABI Prototype

`abi-prototype/` contains a small native prototype for the Sub-team 2 plug-in
architecture.

It demonstrates:

- the Team 1 ABI v2 shape: one `idv_plugin_entry` export, a manifest, capability descriptors, and handle-first vtables;
- a small `IDV_CAPABILITY_FITS_IO` implementation in `fits_lite_plugin`;
- an optional CFITSIO-backed FITS adapter plug-in in `fits_cfitsio_plugin`;
- a small `IDV_CAPABILITY_STATISTICS` implementation in `stats_plugin`;
- a `dlopen`-based conformance harness that loads both plug-ins without Unity.

This is a refactoring example, not a production replacement for `idavie_native`.

## Worked Examples

The worked examples live in `worked-examples/`:

- `WE1_FitsReader_SaveSubMask`: primary assignment-aligned `FitsReader.SaveSubMask` before/after example, including unmanaged-memory ownership and CK metric deltas.
- `WE2_MaskEditService`: supporting mask-editing boundary example that extracts `MaskEditService` from `VolumeDataSetRenderer`.

The assignment still calls for a WCS pure-function plug-in worked example. `WE2` is useful supporting evidence, but it should not silently replace the WCS example without an explicit justification.

## Build

```sh
make -C refactoring-examples/subteam2/abi-prototype
```

## Run

```sh
make -C refactoring-examples/subteam2/abi-prototype test
```

The harness uses `Data/SampleData/test_volume.fits` from the repository. The FITS
example plug-in intentionally implements a small subset of FITS: primary image HDU
metadata and region reads for simple numeric image cubes. A production FITS plug-in
would use the CFITSIO adapter in `abi-prototype/src/cfitsio_adapter.{h,cpp}`.

## Optional CFITSIO Adapter

The CFITSIO-backed adapter is not part of the default build because CI/dev machines may not have CFITSIO headers and libraries installed. When CFITSIO is available, build it with:

```sh
make -C refactoring-examples/subteam2/abi-prototype cfitsio-plugin
```

Run the same harness against the adapter:

```sh
make -C refactoring-examples/subteam2/abi-prototype test-cfitsio
```

If CFITSIO is installed outside the compiler's default search paths, pass flags explicitly:

```sh
make -C refactoring-examples/subteam2/abi-prototype test-cfitsio \
  CFITSIO_CFLAGS="-I/path/to/cfitsio/include" \
  CFITSIO_LIBS="-L/path/to/cfitsio/lib -lcfitsio"
```

`abi-prototype/src/cfitsio_adapter.{h,cpp}` is the adapter boundary: it translates
between Team 1's `idv_fits_io_v1_t` ABI concepts and CFITSIO's `fitsfile*`,
one-based coordinates, status codes, and memory rules.
