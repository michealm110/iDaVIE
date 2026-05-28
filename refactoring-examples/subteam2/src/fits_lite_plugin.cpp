#include "idv_plugin_abi.h"

#include <algorithm>
#include <cerrno>
#include <climits>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <string>
#include <vector>

struct idv_plugin_t {
    const idv_kernel_services* services;
};

struct idv_buffer_t {
    std::vector<unsigned char> bytes;
    idv_scalar_type scalar_type = IDV_SCALAR_UINT8;
    uint32_t axis_count = 1;
    uint64_t axis_lengths[8] = {0};
};

struct idv_dataset_t {
    std::string path;
    std::vector<std::string> cards;
    std::string header_text;
    int bitpix = 0;
    uint32_t axis_count = 0;
    uint64_t axis_lengths[8] = {0};
    uint64_t data_offset = 0;
    std::string last_error;
};

namespace {

const idv_capability_id kCapabilities[] = {IDV_CAPABILITY_DATA_FORMAT};

idv_version version()
{
    return {IDV_ABI_VERSION_MAJOR, IDV_ABI_VERSION_MINOR, IDV_ABI_VERSION_PATCH};
}

idv_status fail(idv_dataset_t* dataset, const std::string& message, idv_status status)
{
    if (dataset) {
        dataset->last_error = message;
    }
    return status;
}

std::string trim(const std::string& value)
{
    const auto first = value.find_first_not_of(' ');
    if (first == std::string::npos) {
        return "";
    }
    const auto last = value.find_last_not_of(' ');
    return value.substr(first, last - first + 1);
}

bool parse_int_card(const std::string& card, const char* key, long long* out_value)
{
    if (card.compare(0, std::strlen(key), key) != 0) {
        return false;
    }
    const auto equals = card.find('=');
    if (equals == std::string::npos) {
        return false;
    }
    auto value_part = card.substr(equals + 1);
    const auto slash = value_part.find('/');
    if (slash != std::string::npos) {
        value_part = value_part.substr(0, slash);
    }
    value_part = trim(value_part);
    if (value_part.empty()) {
        return false;
    }
    char* end = nullptr;
    errno = 0;
    const long long parsed = std::strtoll(value_part.c_str(), &end, 10);
    if (errno != 0 || end == value_part.c_str()) {
        return false;
    }
    *out_value = parsed;
    return true;
}

uint16_t read_be_u16(const unsigned char* p)
{
    return static_cast<uint16_t>((p[0] << 8) | p[1]);
}

uint32_t read_be_u32(const unsigned char* p)
{
    return (static_cast<uint32_t>(p[0]) << 24) |
           (static_cast<uint32_t>(p[1]) << 16) |
           (static_cast<uint32_t>(p[2]) << 8) |
           static_cast<uint32_t>(p[3]);
}

uint64_t read_be_u64(const unsigned char* p)
{
    uint64_t value = 0;
    for (int i = 0; i < 8; ++i) {
        value = (value << 8) | p[i];
    }
    return value;
}

double read_numeric_value(const unsigned char* p, int bitpix)
{
    switch (bitpix) {
    case 8:
        return static_cast<double>(*p);
    case 16:
        return static_cast<double>(static_cast<int16_t>(read_be_u16(p)));
    case 32:
        return static_cast<double>(static_cast<int32_t>(read_be_u32(p)));
    case 64:
        return static_cast<double>(static_cast<int64_t>(read_be_u64(p)));
    case -32: {
        const uint32_t bits = read_be_u32(p);
        float f = 0.0f;
        std::memcpy(&f, &bits, sizeof(float));
        return static_cast<double>(f);
    }
    default:
        return 0.0;
    }
}

size_t bytes_per_pixel(int bitpix)
{
    switch (bitpix) {
    case 8:
        return 1;
    case 16:
        return 2;
    case 32:
    case -32:
        return 4;
    case 64:
        return 8;
    default:
        return 0;
    }
}

idv_scalar_type scalar_for_bitpix(int bitpix)
{
    switch (bitpix) {
    case 8:
        return IDV_SCALAR_UINT8;
    case 16:
        return IDV_SCALAR_INT16;
    case 32:
        return IDV_SCALAR_INT32;
    case 64:
        return IDV_SCALAR_INT64;
    case -32:
        return IDV_SCALAR_FLOAT32;
    default:
        return IDV_SCALAR_UINT8;
    }
}

idv_status open_dataset(const char* path, const idv_open_options* options, idv_dataset_handle* out_dataset)
{
    if (!path || !out_dataset) {
        return IDV_ERR_INVALID_ARGUMENT;
    }
    if (options && options->mode != IDV_OPEN_READ_ONLY) {
        return IDV_ERR_UNSUPPORTED;
    }
    FILE* file = std::fopen(path, "rb");
    if (!file) {
        return IDV_ERR_IO;
    }

    auto* dataset = new (std::nothrow) idv_dataset_t();
    if (!dataset) {
        std::fclose(file);
        return IDV_ERR_OUT_OF_MEMORY;
    }
    dataset->path = path;

    unsigned char card_buf[80];
    uint64_t bytes_read = 0;
    bool found_end = false;
    while (std::fread(card_buf, 1, sizeof(card_buf), file) == sizeof(card_buf)) {
        bytes_read += sizeof(card_buf);
        std::string card(reinterpret_cast<char*>(card_buf), sizeof(card_buf));
        dataset->cards.push_back(card);
        dataset->header_text += card;
        dataset->header_text += "\n";
        if (card.compare(0, 3, "END") == 0) {
            found_end = true;
            break;
        }
    }

    if (!found_end) {
        std::fclose(file);
        delete dataset;
        return IDV_ERR_FORMAT;
    }

    dataset->data_offset = ((bytes_read + 2879) / 2880) * 2880;

    long long parsed = 0;
    for (const auto& card : dataset->cards) {
        if (parse_int_card(card, "BITPIX", &parsed)) {
            dataset->bitpix = static_cast<int>(parsed);
        } else if (parse_int_card(card, "NAXIS ", &parsed)) {
            dataset->axis_count = static_cast<uint32_t>(parsed);
        } else {
            for (uint32_t axis = 0; axis < 8; ++axis) {
                char key[16];
                std::snprintf(key, sizeof(key), "NAXIS%u", axis + 1);
                if (parse_int_card(card, key, &parsed)) {
                    dataset->axis_lengths[axis] = static_cast<uint64_t>(parsed);
                }
            }
        }
    }

    std::fclose(file);
    if (dataset->axis_count == 0 || dataset->axis_count > 8 || bytes_per_pixel(dataset->bitpix) == 0) {
        delete dataset;
        return IDV_ERR_FORMAT;
    }

    *out_dataset = dataset;
    return IDV_OK;
}

idv_status close_dataset(idv_dataset_handle dataset)
{
    if (!dataset) {
        return IDV_ERR_INVALID_ARGUMENT;
    }
    delete dataset;
    return IDV_OK;
}

idv_status get_dataset_info(idv_dataset_handle dataset, idv_dataset_info* out_info)
{
    if (!dataset || !out_info) {
        return IDV_ERR_INVALID_ARGUMENT;
    }
    std::memset(out_info, 0, sizeof(*out_info));
    out_info->struct_size = sizeof(*out_info);
    out_info->kind = dataset->axis_count >= 3 ? IDV_DATASET_VOLUME : IDV_DATASET_IMAGE;
    out_info->scalar_type = scalar_for_bitpix(dataset->bitpix);
    out_info->axis_count = dataset->axis_count;
    out_info->part_count = 1;
    for (uint32_t i = 0; i < dataset->axis_count; ++i) {
        out_info->axis_lengths[i] = dataset->axis_lengths[i];
    }
    return IDV_OK;
}

idv_status read_header(idv_dataset_handle dataset, idv_buffer_handle* out_header)
{
    if (!dataset || !out_header) {
        return IDV_ERR_INVALID_ARGUMENT;
    }
    auto* buffer = new (std::nothrow) idv_buffer_t();
    if (!buffer) {
        return fail(dataset, "Could not allocate header buffer", IDV_ERR_OUT_OF_MEMORY);
    }
    buffer->bytes.assign(dataset->header_text.begin(), dataset->header_text.end());
    buffer->bytes.push_back('\0');
    buffer->scalar_type = IDV_SCALAR_UINT8;
    buffer->axis_count = 1;
    buffer->axis_lengths[0] = buffer->bytes.size();
    *out_header = buffer;
    return IDV_OK;
}

idv_status read_region(idv_dataset_handle dataset, const idv_region_request* request, idv_buffer_handle* out_buffer)
{
    if (!dataset || !request || !out_buffer) {
        return IDV_ERR_INVALID_ARGUMENT;
    }
    if (request->part_index != 0 || request->axis_count != dataset->axis_count) {
        return fail(dataset, "Unsupported part index or axis count", IDV_ERR_UNSUPPORTED);
    }
    if (request->output_type != IDV_SCALAR_FLOAT64) {
        return fail(dataset, "fits_lite only emits float64 region buffers", IDV_ERR_UNSUPPORTED);
    }
    uint64_t out_lengths[8] = {0};
    uint64_t element_count = 1;
    for (uint32_t axis = 0; axis < dataset->axis_count; ++axis) {
        if (request->start[axis] > request->end[axis] || request->end[axis] >= dataset->axis_lengths[axis]) {
            return fail(dataset, "Region request is out of bounds", IDV_ERR_INVALID_ARGUMENT);
        }
        out_lengths[axis] = request->end[axis] - request->start[axis] + 1;
        element_count *= out_lengths[axis];
    }

    FILE* file = std::fopen(dataset->path.c_str(), "rb");
    if (!file) {
        return fail(dataset, "Could not reopen FITS file for region read", IDV_ERR_IO);
    }

    auto* buffer = new (std::nothrow) idv_buffer_t();
    if (!buffer) {
        std::fclose(file);
        return fail(dataset, "Could not allocate region buffer", IDV_ERR_OUT_OF_MEMORY);
    }
    buffer->bytes.resize(element_count * sizeof(double));
    buffer->scalar_type = IDV_SCALAR_FLOAT64;
    buffer->axis_count = dataset->axis_count;
    for (uint32_t i = 0; i < dataset->axis_count; ++i) {
        buffer->axis_lengths[i] = out_lengths[i];
    }

    const size_t bpp = bytes_per_pixel(dataset->bitpix);
    const uint64_t nx = dataset->axis_lengths[0];
    const uint64_t ny = dataset->axis_count > 1 ? dataset->axis_lengths[1] : 1;
    double* out = reinterpret_cast<double*>(buffer->bytes.data());
    uint64_t out_index = 0;
    std::vector<unsigned char> pixel(bpp);

    for (uint64_t z = request->start[2]; z <= request->end[2]; ++z) {
        for (uint64_t y = request->start[1]; y <= request->end[1]; ++y) {
            for (uint64_t x = request->start[0]; x <= request->end[0]; ++x) {
                const uint64_t pixel_index = x + y * nx + z * nx * ny;
                const uint64_t offset = dataset->data_offset + pixel_index * bpp;
                if (std::fseek(file, static_cast<long>(offset), SEEK_SET) != 0 ||
                    std::fread(pixel.data(), 1, bpp, file) != bpp) {
                    std::fclose(file);
                    delete buffer;
                    return fail(dataset, "Could not read FITS pixel data", IDV_ERR_IO);
                }
                out[out_index++] = read_numeric_value(pixel.data(), dataset->bitpix);
            }
        }
    }

    std::fclose(file);
    *out_buffer = buffer;
    return IDV_OK;
}

idv_status get_buffer_info(idv_buffer_handle buffer, idv_buffer_info* out_info)
{
    if (!buffer || !out_info) {
        return IDV_ERR_INVALID_ARGUMENT;
    }
    std::memset(out_info, 0, sizeof(*out_info));
    out_info->struct_size = sizeof(*out_info);
    out_info->data = buffer->bytes.data();
    out_info->byte_length = buffer->bytes.size();
    out_info->scalar_type = buffer->scalar_type;
    out_info->axis_count = buffer->axis_count;
    for (uint32_t i = 0; i < buffer->axis_count; ++i) {
        out_info->axis_lengths[i] = buffer->axis_lengths[i];
    }
    return IDV_OK;
}

idv_status release_buffer(idv_buffer_handle buffer)
{
    delete buffer;
    return IDV_OK;
}

idv_status get_last_error(idv_dataset_handle dataset, idv_error_info* out_error)
{
    if (!out_error) {
        return IDV_ERR_INVALID_ARGUMENT;
    }
    out_error->struct_size = sizeof(*out_error);
    out_error->status = dataset && !dataset->last_error.empty() ? IDV_ERR_INTERNAL : IDV_OK;
    out_error->message = dataset ? dataset->last_error.c_str() : "";
    return IDV_OK;
}

idv_data_format_api_v1 kDataFormatApi = {
    sizeof(idv_data_format_api_v1),
    {1, 0, 0},
    open_dataset,
    close_dataset,
    get_dataset_info,
    read_header,
    read_region,
    get_buffer_info,
    release_buffer,
    get_last_error
};

} // namespace

extern "C" idv_status idv_plugin_get_descriptor(idv_plugin_descriptor* out_descriptor)
{
    if (!out_descriptor) {
        return IDV_ERR_INVALID_ARGUMENT;
    }
    out_descriptor->struct_size = sizeof(*out_descriptor);
    out_descriptor->plugin_id = "org.idavie.refactoring.fits_lite";
    out_descriptor->display_name = "iDaVIE FITS lite data-format plug-in";
    out_descriptor->plugin_version = {0, 1, 0};
    out_descriptor->abi_version = version();
    out_descriptor->capability_count = 1;
    out_descriptor->capabilities = kCapabilities;
    return IDV_OK;
}

extern "C" idv_status idv_plugin_initialize(const idv_kernel_services* services, idv_plugin_handle* out_plugin)
{
    if (!out_plugin) {
        return IDV_ERR_INVALID_ARGUMENT;
    }
    auto* plugin = new (std::nothrow) idv_plugin_t();
    if (!plugin) {
        return IDV_ERR_OUT_OF_MEMORY;
    }
    plugin->services = services;
    *out_plugin = plugin;
    return IDV_OK;
}

extern "C" idv_status idv_plugin_get_capability(idv_plugin_handle, idv_capability_id capability, void** out_api)
{
    if (!out_api) {
        return IDV_ERR_INVALID_ARGUMENT;
    }
    if (capability != IDV_CAPABILITY_DATA_FORMAT) {
        *out_api = nullptr;
        return IDV_ERR_UNSUPPORTED;
    }
    *out_api = &kDataFormatApi;
    return IDV_OK;
}

extern "C" idv_status idv_plugin_shutdown(idv_plugin_handle plugin)
{
    delete plugin;
    return IDV_OK;
}
