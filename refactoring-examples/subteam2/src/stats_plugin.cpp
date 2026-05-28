#include "idv_plugin_abi.h"

#include <cmath>
#include <cstring>
#include <limits>
#include <new>

struct idv_plugin_t {
    const idv_kernel_services* services;
};

namespace {

const idv_capability_id kCapabilities[] = {IDV_CAPABILITY_OPERATION_STATISTICS};
const char* kLastError = "";

double value_at(const idv_array_view* input, uint64_t index)
{
    switch (input->scalar_type) {
    case IDV_SCALAR_FLOAT32:
        return static_cast<const float*>(input->data)[index];
    case IDV_SCALAR_FLOAT64:
        return static_cast<const double*>(input->data)[index];
    case IDV_SCALAR_INT16:
        return static_cast<const int16_t*>(input->data)[index];
    case IDV_SCALAR_INT32:
        return static_cast<const int32_t*>(input->data)[index];
    case IDV_SCALAR_INT64:
        return static_cast<double>(static_cast<const int64_t*>(input->data)[index]);
    case IDV_SCALAR_UINT8:
        return static_cast<const uint8_t*>(input->data)[index];
    default:
        return std::numeric_limits<double>::quiet_NaN();
    }
}

uint64_t element_count(const idv_array_view* input)
{
    uint64_t count = 1;
    for (uint32_t i = 0; i < input->axis_count; ++i) {
        count *= input->axis_lengths[i];
    }
    return count;
}

idv_status compute_basic_stats(const idv_array_view* input, idv_basic_stats* out_stats)
{
    if (!input || !input->data || !out_stats || input->axis_count == 0 || input->axis_count > 8) {
        kLastError = "Invalid statistics input";
        return IDV_ERR_INVALID_ARGUMENT;
    }

    const uint64_t count = element_count(input);
    if (count == 0) {
        kLastError = "Statistics input is empty";
        return IDV_ERR_INVALID_ARGUMENT;
    }

    double min_value = std::numeric_limits<double>::infinity();
    double max_value = -std::numeric_limits<double>::infinity();
    double sum = 0.0;
    double sum_sq = 0.0;
    uint64_t finite_count = 0;
    uint64_t nan_count = 0;

    for (uint64_t i = 0; i < count; ++i) {
        const double value = value_at(input, i);
        if (!std::isfinite(value)) {
            ++nan_count;
            continue;
        }
        min_value = std::min(min_value, value);
        max_value = std::max(max_value, value);
        sum += value;
        sum_sq += value * value;
        ++finite_count;
    }

    if (finite_count == 0) {
        kLastError = "Statistics input has no finite values";
        return IDV_ERR_FORMAT;
    }

    const double mean = sum / static_cast<double>(finite_count);
    const double variance = std::max(0.0, (sum_sq / static_cast<double>(finite_count)) - mean * mean);

    std::memset(out_stats, 0, sizeof(*out_stats));
    out_stats->struct_size = sizeof(*out_stats);
    out_stats->min_value = min_value;
    out_stats->max_value = max_value;
    out_stats->mean_value = mean;
    out_stats->stddev_value = std::sqrt(variance);
    out_stats->finite_count = finite_count;
    out_stats->nan_count = nan_count;
    kLastError = "";
    return IDV_OK;
}

idv_status get_last_error(idv_error_info* out_error)
{
    if (!out_error) {
        return IDV_ERR_INVALID_ARGUMENT;
    }
    out_error->struct_size = sizeof(*out_error);
    out_error->status = kLastError[0] ? IDV_ERR_INTERNAL : IDV_OK;
    out_error->message = kLastError;
    return IDV_OK;
}

idv_statistics_api_v1 kStatsApi = {
    sizeof(idv_statistics_api_v1),
    {1, 0, 0},
    compute_basic_stats,
    get_last_error
};

} // namespace

extern "C" idv_status idv_plugin_get_descriptor(idv_plugin_descriptor* out_descriptor)
{
    if (!out_descriptor) {
        return IDV_ERR_INVALID_ARGUMENT;
    }
    out_descriptor->struct_size = sizeof(*out_descriptor);
    out_descriptor->plugin_id = "org.idavie.refactoring.stats";
    out_descriptor->display_name = "iDaVIE statistics operation plug-in";
    out_descriptor->plugin_version = {0, 1, 0};
    out_descriptor->abi_version = {IDV_ABI_VERSION_MAJOR, IDV_ABI_VERSION_MINOR, IDV_ABI_VERSION_PATCH};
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
    if (capability != IDV_CAPABILITY_OPERATION_STATISTICS) {
        *out_api = nullptr;
        return IDV_ERR_UNSUPPORTED;
    }
    *out_api = &kStatsApi;
    return IDV_OK;
}

extern "C" idv_status idv_plugin_shutdown(idv_plugin_handle plugin)
{
    delete plugin;
    return IDV_OK;
}
