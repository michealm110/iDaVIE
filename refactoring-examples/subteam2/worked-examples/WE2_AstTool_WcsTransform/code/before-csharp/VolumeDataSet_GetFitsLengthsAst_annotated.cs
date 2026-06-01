/*
 * WE2 - BEFORE
 * Annotated extract from Assets/Scripts/VolumeData/VolumeDataSet.cs.
 *
 * This is the primary application-level WCS measurement example: selected
 * region bounds are transformed into WCS coordinates and measured for display.
 */

using System;
using UnityEngine;

public partial class VolumeDataSet
{
    public void GetFitsLengthsAst(
        Vector3 startPoint,
        Vector3 endPoint,
        out double xLength,
        out double yLength,
        out double zLength,
        out double angle)
    {
        IntPtr astCmpFrame = IntPtr.Zero; // [A] raw AST frame pointer crosses C# code
        AstTool.GetAstFrame(AstFrameSet, out astCmpFrame, 2);

        double xStart, yStart, zStart, xEnd, yEnd, zEnd;
        if (AstTool.Transform3D(AstFrameSet, startPoint.x, startPoint.y, startPoint.z, 1, out xStart, out yStart, out zStart) != 0 ||
            AstTool.Transform3D(AstFrameSet, endPoint.x, endPoint.y, endPoint.z, 1, out xEnd, out yEnd, out zEnd) != 0 ||
            AstTool.Distance1D(astCmpFrame, xStart, xEnd, 1, out xLength) != 0 ||
            AstTool.Distance1D(astCmpFrame, yStart, yEnd, 2, out yLength) != 0 ||
            AstTool.Distance1D(astCmpFrame, zStart, zEnd, 3, out zLength) != 0 ||
            AstTool.Distance2D(astCmpFrame, xStart, yStart, xEnd, yEnd, out angle) != 0)
        {
            Debug.Log("Error finding WCS distances!");
            AstTool.DeleteObject(astCmpFrame);
            xLength = yLength = zLength = angle = 0;
        }
    }
}

/*
 * [A] Coupling: AST frame handles are represented as IntPtr in application code.
 * [B] Unity dependency: the method signature uses Vector3.
 * [C] Repeated ABI calls: two transforms plus four distance calls.
 * [D] Error handling/logging is embedded in the measurement method.
 */
