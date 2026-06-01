/*
 * WE1 — AFTER
 * Logger abstraction — removes UnityEngine.Debug from domain/data-layer classes.
 *
 * Applying: DIP  (data-layer depends on ILogger, not UnityEngine.Debug)
 *           OCP  (new sinks — structured log, file log — added without modifying callers)
 *
 * CK: WMC=3, CBO=0, RFC=3, LCOM=N/A
 */

namespace DataIO.Fits
{
    /// <summary>
    /// Minimal structured logging abstraction for the data-I/O layer.
    /// The production implementation wraps UnityEngine.Debug.
    /// The test implementation writes to a List&lt;string&gt; for assertion.
    /// </summary>
    public interface ILogger
    {
        void Log(string message);
        void Warning(string message);
        void Error(string message);
    }
}
