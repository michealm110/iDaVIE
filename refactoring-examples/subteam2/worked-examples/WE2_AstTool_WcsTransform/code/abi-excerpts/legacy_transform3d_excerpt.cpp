/*
 * WE2 - BEFORE native excerpt from native_plugins_cmake/ast_tool.cpp.
 */

int Transform3D(
    AstFrameSet* frameSetPtr,
    double xIn,
    double yIn,
    double zIn,
    const int forward,
    double* xOut,
    double* yOut,
    double* zOut)
{
    if (!frameSetPtr) {
        return -1;
    }

    int nDims = astGetI(frameSetPtr, "Naxes");
    double* input = new double[nDims];   // may throw across ABI
    double* output = new double[nDims];  // may throw across ABI

    input[0] = xIn;
    input[1] = yIn;
    input[2] = zIn;
    for (int i = 3; i < nDims; i++) {
        input[i] = 1;
    }

    astTranN(frameSetPtr, 1, nDims, 1, input, forward, nDims, 1, output);
    if (!astOK) {
        astClearStatus;
        delete[] input;
        delete[] output;
        return -1;
    }

    *xOut = output[0];
    *yOut = output[1];
    *zOut = output[2];
    delete[] input;
    delete[] output;
    return 0;
}
