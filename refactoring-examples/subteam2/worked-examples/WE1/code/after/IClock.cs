/*
 * WE1 — AFTER
 * Clock abstraction — removes DateTime.Now from domain/data-layer classes.
 *
 * Applying: DIP  (FitsMaskWriter depends on IClock, not System.DateTime.Now)
 *           Testability: MockClock returns a fixed instant for deterministic tests
 *
 * CK: WMC=1, CBO=1 (DateTime), RFC=1, LCOM=N/A
 */

using System;

namespace DataIO.Fits
{
    /// <summary>
    /// Abstracts wall-clock access so callers are deterministically testable.
    /// </summary>
    public interface IClock
    {
        /// <summary>Current UTC time.</summary>
        DateTime UtcNow { get; }
    }

    /// <summary>Production implementation — delegates to DateTime.UtcNow.</summary>
    public sealed class SystemClock : IClock
    {
        public DateTime UtcNow => DateTime.UtcNow;
    }
}
