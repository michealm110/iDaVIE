/*
 * WE2 - BEFORE
 * Annotated extract from Assets/Scripts/VolumeData/VolumeDataSet.cs.
 *
 * This is the application-level WCS transform example: data/voxel coordinates
 * are transformed into physical FITS/WCS coordinates for cursor display.
 */

using UnityEngine;

public partial class VolumeDataSet
{
    public void GetFitsCoordsAst(
        double X,
        double Y,
        double Z,
        out double fitsX,
        out double fitsY,
        out double fitsZ)
    {
        if (AstTool.Transform3D(AstFrameSet, X, Y, Z, 1, out fitsX, out fitsY, out fitsZ) != 0)
        {
            Debug.Log("Error transforming sky pixel to physical coordinates!");
        }
    }
}

/*
 * [A] Application intent is good: data coordinate -> WCS physical coordinate.
 * [B] The implementation still depends on static AstTool/idavie_native.
 * [C] The application wrapper logs through UnityEngine; AstTool.cs itself does
 *     not import UnityEngine.
 * [D] The direction is encoded as integer 1 instead of Pixel->World semantics.
 */
