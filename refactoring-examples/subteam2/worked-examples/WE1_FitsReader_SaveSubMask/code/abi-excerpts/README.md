# WE1 ABI Target Excerpts

These excerpts show the intended ABI-level target for the `FitsReader.SaveSubMask`
worked example.

The authoritative ABI definitions live in:

- `refactoring-examples/subteam2/abi-prototype/include/idv_plugin_abi.h`
- Team 1's `Plugin_ABI_Contract_v2.docx`

The C# files in `../after/` are the kernel-side application-layer worked example.
They remove the immediate Unity dependency and unmanaged-memory leak from the
original `FitsReader.SaveSubMask` call path, then depend on `IFitsIoCapability`
instead of a static native wrapper. The native boundary remains the FITS plug-in
capability exposed through `idv_plugin_entry` and the FITS I/O vtable.
