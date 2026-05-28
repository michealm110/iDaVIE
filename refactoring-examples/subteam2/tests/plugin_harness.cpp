#include "idv_plugin_abi.h"

#include <dlfcn.h>

#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <string>

namespace {

struct LoadedPlugin {
    void* library = nullptr;
    idv_plugin_handle handle = nullptr;
    idv_plugin_get_descriptor_fn get_descriptor = nullptr;
    idv_plugin_initialize_fn initialize = nullptr;
    idv_plugin_get_capability_fn get_capability = nullptr;
    idv_plugin_shutdown_fn shutdown = nullptr;
};

void log_message(int level, const char* message)
{
    std::fprintf(stderr, "[kernel log %d] %s\n", level, message ? message : "");
}

void require_status(idv_status actual, idv_status expected, const char* label)
{
    if (actual != expected) {
        std::fprintf(stderr, "FAIL: %s returned %u, expected %u\n", label, actual, expected);
        std::exit(1);
    }
    std::printf("ok: %s\n", label);
}

void require_true(bool condition, const char* label)
{
    if (!condition) {
        std::fprintf(stderr, "FAIL: %s\n", label);
        std::exit(1);
    }
    std::printf("ok: %s\n", label);
}

template <typename T>
T load_symbol(void* library, const char* name)
{
    dlerror();
    void* symbol = dlsym(library, name);
    const char* error = dlerror();
    if (error || !symbol) {
        std::fprintf(stderr, "FAIL: dlsym(%s): %s\n", name, error ? error : "missing symbol");
        std::exit(1);
    }
    return reinterpret_cast<T>(symbol);
}

LoadedPlugin load_plugin(const char* path)
{
    LoadedPlugin plugin;
    plugin.library = dlopen(path, RTLD_NOW | RTLD_LOCAL);
    if (!plugin.library) {
        std::fprintf(stderr, "FAIL: dlopen(%s): %s\n", path, dlerror());
        std::exit(1);
    }
    plugin.get_descriptor = load_symbol<idv_plugin_get_descriptor_fn>(plugin.library, "idv_plugin_get_descriptor");
    plugin.initialize = load_symbol<idv_plugin_initialize_fn>(plugin.library, "idv_plugin_initialize");
    plugin.get_capability = load_symbol<idv_plugin_get_capability_fn>(plugin.library, "idv_plugin_get_capability");
    plugin.shutdown = load_symbol<idv_plugin_shutdown_fn>(plugin.library, "idv_plugin_shutdown");

    idv_plugin_descriptor descriptor = {};
    require_status(plugin.get_descriptor(&descriptor), IDV_OK, "get descriptor");
    require_true(descriptor.struct_size == sizeof(idv_plugin_descriptor), "descriptor struct size");
    require_true(descriptor.abi_version.major == IDV_ABI_VERSION_MAJOR, "descriptor ABI major version");
    std::printf("loaded: %s (%s)\n", descriptor.plugin_id, descriptor.display_name);

    idv_kernel_services services = {};
    services.struct_size = sizeof(services);
    services.log = log_message;
    require_status(plugin.initialize(&services, &plugin.handle), IDV_OK, "initialize plugin");
    require_true(plugin.handle != nullptr, "plugin handle not null");
    return plugin;
}

void unload_plugin(LoadedPlugin& plugin)
{
    if (plugin.shutdown && plugin.handle) {
        require_status(plugin.shutdown(plugin.handle), IDV_OK, "shutdown plugin");
        plugin.handle = nullptr;
    }
    if (plugin.library) {
        dlclose(plugin.library);
        plugin.library = nullptr;
    }
}

} // namespace

int main(int argc, char** argv)
{
    if (argc != 4) {
        std::fprintf(stderr, "usage: %s <fits-file> <fits-plugin.so> <stats-plugin.so>\n", argv[0]);
        return 2;
    }

    const char* fits_file = argv[1];
    LoadedPlugin fits_plugin = load_plugin(argv[2]);
    LoadedPlugin stats_plugin = load_plugin(argv[3]);

    void* data_format_ptr = nullptr;
    require_status(
        fits_plugin.get_capability(fits_plugin.handle, IDV_CAPABILITY_DATA_FORMAT, &data_format_ptr),
        IDV_OK,
        "resolve data-format capability");
    auto* data_format = static_cast<idv_data_format_api_v1*>(data_format_ptr);
    require_true(data_format->struct_size == sizeof(idv_data_format_api_v1), "data-format API struct size");

    void* stats_ptr = nullptr;
    require_status(
        stats_plugin.get_capability(stats_plugin.handle, IDV_CAPABILITY_OPERATION_STATISTICS, &stats_ptr),
        IDV_OK,
        "resolve statistics capability");
    auto* stats_api = static_cast<idv_statistics_api_v1*>(stats_ptr);
    require_true(stats_api->struct_size == sizeof(idv_statistics_api_v1), "statistics API struct size");

    idv_open_options options = {};
    options.struct_size = sizeof(options);
    options.mode = IDV_OPEN_READ_ONLY;

    idv_dataset_handle dataset = nullptr;
    require_status(data_format->open_dataset(fits_file, &options, &dataset), IDV_OK, "open FITS dataset");

    idv_dataset_info dataset_info = {};
    require_status(data_format->get_dataset_info(dataset, &dataset_info), IDV_OK, "get dataset info");
    require_true(dataset_info.kind == IDV_DATASET_VOLUME, "dataset is volume");
    require_true(dataset_info.axis_count == 3, "dataset has 3 axes");
    require_true(dataset_info.axis_lengths[0] == 4, "axis 1 length is 4");
    require_true(dataset_info.axis_lengths[1] == 4, "axis 2 length is 4");
    require_true(dataset_info.axis_lengths[2] == 4, "axis 3 length is 4");

    idv_buffer_handle header = nullptr;
    require_status(data_format->read_header(dataset, &header), IDV_OK, "read FITS header");
    idv_buffer_info header_info = {};
    require_status(data_format->get_buffer_info(header, &header_info), IDV_OK, "get header buffer info");
    require_true(header_info.byte_length > 0, "header buffer is non-empty");
    require_status(data_format->release_buffer(header), IDV_OK, "release header buffer");

    idv_region_request region = {};
    region.struct_size = sizeof(region);
    region.part_index = 0;
    region.axis_count = 3;
    region.output_type = IDV_SCALAR_FLOAT64;
    for (uint32_t i = 0; i < 3; ++i) {
        region.start[i] = 0;
        region.end[i] = dataset_info.axis_lengths[i] - 1;
    }

    idv_buffer_handle region_buffer = nullptr;
    require_status(data_format->read_region(dataset, &region, &region_buffer), IDV_OK, "read full FITS region");
    idv_buffer_info region_info = {};
    require_status(data_format->get_buffer_info(region_buffer, &region_info), IDV_OK, "get region buffer info");
    require_true(region_info.scalar_type == IDV_SCALAR_FLOAT64, "region buffer is float64");
    require_true(region_info.axis_count == 3, "region buffer has 3 axes");
    require_true(region_info.byte_length == 64 * sizeof(double), "region buffer has 64 float64 values");

    idv_array_view view = {};
    view.struct_size = sizeof(view);
    view.data = region_info.data;
    view.byte_length = region_info.byte_length;
    view.scalar_type = region_info.scalar_type;
    view.axis_count = region_info.axis_count;
    for (uint32_t i = 0; i < view.axis_count; ++i) {
        view.axis_lengths[i] = region_info.axis_lengths[i];
    }

    idv_basic_stats basic_stats = {};
    require_status(stats_api->compute_basic_stats(&view, &basic_stats), IDV_OK, "compute basic stats");
    require_true(basic_stats.finite_count == 64, "statistics finite count is 64");
    require_true(basic_stats.max_value >= basic_stats.min_value, "statistics min/max ordering");
    std::printf("stats: min=%g max=%g mean=%g stddev=%g\n",
                basic_stats.min_value,
                basic_stats.max_value,
                basic_stats.mean_value,
                basic_stats.stddev_value);

    require_status(data_format->release_buffer(region_buffer), IDV_OK, "release region buffer");
    require_status(data_format->close_dataset(dataset), IDV_OK, "close FITS dataset");

    unload_plugin(stats_plugin);
    unload_plugin(fits_plugin);
    std::printf("all conformance checks passed\n");
    return 0;
}
