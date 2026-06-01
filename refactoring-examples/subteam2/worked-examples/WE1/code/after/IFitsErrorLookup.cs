/*
 * WE1 — AFTER
 * Error-code lookup abstraction — fixes the KeyNotFoundException production bug.
 *
 * The original FitsReader.FitsErrorMessage(status) calls ErrorCodes[status]
 * without checking ContainsKey.  Any CFITSIO status code absent from the
 * dictionary throws KeyNotFoundException.
 *
 * This interface + implementation fixes that with a safe fallback.
 *
 * CK: WMC=1 (interface), WMC=2 (FitsErrorLookup), CBO=1, RFC=3, LCOM=0.0
 */

using System.Collections.Generic;

namespace DataIO.Fits
{
    public interface IFitsErrorLookup
    {
        /// <summary>Returns a human-readable description; never throws.</summary>
        string Describe(int statusCode);
    }

    /// <summary>Production implementation backed by the CFITSIO error table.</summary>
    public sealed class FitsErrorLookup : IFitsErrorLookup
    {
        private static readonly Dictionary<int, string> KnownErrors = new()
        {
            { 101, "input and output files are the same" },
            { 103, "tried to open too many FITS files at once" },
            { 104, "could not open the named file" },
            { 105, "could not create the named file" },
            { 106, "error writing to FITS file" },
            { 107, "tried to move past end of file" },
            { 108, "error reading from FITS file" },
            { 110, "could not close the file" },
            { 111, "array dimensions exceed internal limit" },
            { 112, "Cannot write to readonly file" },
            { 113, "Could not allocate memory" },
            { 114, "invalid fitsfile pointer" },
            { 115, "NULL input pointer to routine" },
            { 116, "error seeking position in file" },
            { 202, "keyword not found in header" },
            { 212, "illegal NAXIS keyword value" },
            { 213, "illegal NAXISn keyword value" },
            // ... (full table mirrors FitsReader.ErrorCodes)
        };

        /// <inheritdoc/>
        public string Describe(int statusCode)
        {
            // Safe: never throws on missing key
            return KnownErrors.TryGetValue(statusCode, out var msg)
                ? $"#{statusCode} {msg}"
                : $"#{statusCode} (unknown CFITSIO status)";
        }
    }
}
