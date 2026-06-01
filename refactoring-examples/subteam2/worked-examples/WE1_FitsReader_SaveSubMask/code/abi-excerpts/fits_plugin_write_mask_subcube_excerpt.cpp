#include "cfitsio_adapter.h"
#include "idv_plugin_abi.h"

namespace {

using File = idv::CfitsioFile;

idv_status_t remember(const idv::FitsAdapterError& error);

idv_status_t IDV_CALL write_mask_subcube(
    idv_plugin_handle_t,
    idv_fits_file_handle_t file_handle,
    const idv_region_request_t* region,
    const int16_t* mask_data,
    int64_t mask_voxel_count)
{
    if (!file_handle || !region || !mask_data || mask_voxel_count < 0) {
        return IDV_STATUS_INVALID_ARGUMENT;
    }

    auto* file = static_cast<File*>(file_handle);
    auto result = file->write_mask_subcube(*region, mask_data, mask_voxel_count);
    if (result.status != IDV_STATUS_OK) {
        return remember(result);
    }
    return IDV_STATUS_OK;
}

idv_fits_io_v1_t kFitsIoApi = {
    sizeof(idv_fits_io_v1_t),
    open_file,
    close_file,
    get_dataset_info,
    read_header,
    read_region_f32,
    read_region_typed,
    read_table_column,
    write_mask_subcube,
    free_image_f32,
    get_buffer_info,
    release_buffer
};

const idv_capability_descriptor_t kCapabilities[] = {
    {
        sizeof(idv_capability_descriptor_t),
        IDV_CAPABILITY_FITS_IO,
        {1, 0, 0, 0},
        sizeof(idv_fits_io_v1_t),
        &kFitsIoApi
    }
};

} // namespace

