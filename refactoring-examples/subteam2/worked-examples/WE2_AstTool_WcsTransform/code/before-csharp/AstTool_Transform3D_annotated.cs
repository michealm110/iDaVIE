/*
 * WE2 - BEFORE
 * Annotated extract from Assets/Scripts/PluginInterface/AstTool.cs.
 *
 * Problem: this static facade exposes the monolithic idavie_native DLL directly
 * to callers. The IntPtr is really an AstFrameSet*, and the boolean forward flag
 * hides the coordinate-space semantics.
 */

using System;
using System.Runtime.InteropServices;

public class AstTool
{
    [DllImport("idavie_native")]
    public static extern int Transform3D(
        IntPtr wcsinfo,      // [A] raw native AST pointer crosses C# boundary
        double xin,
        double yin,
        double zin,
        in int forward,      // [B] 1=pixel->world, 0=world->pixel is implicit
        out double xout,
        out double yout,
        out double zout);    // [C] one point per ABI call
}

/*
 * [A] Coupling: callers pass opaque IntPtr values that are actually AST objects.
 * [B] Analysability: the boolean direction flag does not say which spaces are used.
 * [C] Performance/testability: batch transforms require repeated P/Invoke calls.
 */
