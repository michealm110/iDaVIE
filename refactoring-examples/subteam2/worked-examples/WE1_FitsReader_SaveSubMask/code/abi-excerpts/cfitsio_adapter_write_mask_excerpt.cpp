#include "cfitsio_adapter.h"

#include <fitsio.h>

namespace idv {

FitsAdapterError CfitsioFile::write_mask_subcube(
    const idv_region_request_t& region,
    const int16_t* mask_data,
    int64_t mask_voxel_count)
{
    FitsImageInfo info;
    auto info_result = image_info(&info);
    if (info_result.status != IDV_STATUS_OK) {
        return info_result;
    }
    if (!mask_data || !validate_region(region, info)) {
        return {IDV_STATUS_INVALID_ARGUMENT, 0, "FITS mask region is outside image bounds"};
    }

    const int64_t expected = region_element_count(region);
    if (mask_voxel_count != expected) {
        return {IDV_STATUS_INVALID_ARGUMENT, 0, "FITS mask voxel count does not match region"};
    }

    long first[IDV_MAX_AXES] = {1};
    long last[IDV_MAX_AXES] = {1};
    for (uint32_t axis = 0; axis < region.axis_count; ++axis) {
        first[axis] = static_cast<long>(region.start[axis] + 1);
        last[axis] = static_cast<long>(region.end[axis] + 1);
    }

    int status = 0;
    if (fits_write_subset(file_, TSHORT, first, last, const_cast<int16_t*>(mask_data), &status) != 0) {
        return fail(status, "CFITSIO could not write int16 FITS mask subcube");
    }
    if (fits_flush_file(file_, &status) != 0) {
        return fail(status, "CFITSIO could not flush FITS mask subcube");
    }
    return ok();
}

} // namespace idv

