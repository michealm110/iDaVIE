#ifndef IDV_PLUGIN_ABI_H
#define IDV_PLUGIN_ABI_H

#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

#define IDV_ABI_VERSION_MAJOR 1
#define IDV_ABI_VERSION_MINOR 0
#define IDV_ABI_VERSION_PATCH 0

#define IDV_CAPABILITY_DATA_FORMAT 0x44415441u
#define IDV_CAPABILITY_OPERATION_STATISTICS 0x53544154u

typedef uint32_t idv_status;
typedef uint32_t idv_capability_id;

enum {
    IDV_OK = 0,
    IDV_ERR_INVALID_ARGUMENT = 1,
    IDV_ERR_UNSUPPORTED = 2,
    IDV_ERR_IO = 3,
    IDV_ERR_FORMAT = 4,
    IDV_ERR_OUT_OF_MEMORY = 5,
    IDV_ERR_INTERNAL = 6
};

typedef struct idv_version {
    uint16_t major;
    uint16_t minor;
    uint16_t patch;
} idv_version;

typedef struct idv_plugin_t* idv_plugin_handle;
typedef struct idv_dataset_t* idv_dataset_handle;
typedef struct idv_buffer_t* idv_buffer_handle;

typedef struct idv_error_info {
    uint32_t struct_size;
    idv_status status;
    const char* message;
} idv_error_info;

typedef struct idv_kernel_services {
    uint32_t struct_size;
    void (*log)(int level, const char* message);
} idv_kernel_services;

typedef struct idv_plugin_descriptor {
    uint32_t struct_size;
    const char* plugin_id;
    const char* display_name;
    idv_version plugin_version;
    idv_version abi_version;
    uint32_t capability_count;
    const idv_capability_id* capabilities;
} idv_plugin_descriptor;

typedef enum idv_open_mode {
    IDV_OPEN_READ_ONLY = 0,
    IDV_OPEN_READ_WRITE = 1
} idv_open_mode;

typedef enum idv_dataset_kind {
    IDV_DATASET_IMAGE = 1,
    IDV_DATASET_VOLUME = 2,
    IDV_DATASET_TABLE = 3,
    IDV_DATASET_MIXED = 4
} idv_dataset_kind;

typedef enum idv_scalar_type {
    IDV_SCALAR_FLOAT32 = 1,
    IDV_SCALAR_FLOAT64 = 2,
    IDV_SCALAR_INT16 = 3,
    IDV_SCALAR_INT32 = 4,
    IDV_SCALAR_UINT8 = 5,
    IDV_SCALAR_INT64 = 6
} idv_scalar_type;

typedef struct idv_open_options {
    uint32_t struct_size;
    idv_open_mode mode;
    uint32_t selected_part;
    uint32_t flags;
} idv_open_options;

typedef struct idv_dataset_info {
    uint32_t struct_size;
    idv_dataset_kind kind;
    idv_scalar_type scalar_type;
    uint32_t axis_count;
    uint64_t axis_lengths[8];
    uint32_t part_count;
    uint32_t capability_flags;
} idv_dataset_info;

typedef struct idv_region_request {
    uint32_t struct_size;
    uint32_t part_index;
    uint32_t axis_count;
    uint64_t start[8];
    uint64_t end[8];
    idv_scalar_type output_type;
} idv_region_request;

typedef struct idv_buffer_info {
    uint32_t struct_size;
    void* data;
    uint64_t byte_length;
    idv_scalar_type scalar_type;
    uint32_t axis_count;
    uint64_t axis_lengths[8];
} idv_buffer_info;

typedef struct idv_array_view {
    uint32_t struct_size;
    const void* data;
    uint64_t byte_length;
    idv_scalar_type scalar_type;
    uint32_t axis_count;
    uint64_t axis_lengths[8];
    int64_t strides_bytes[8];
} idv_array_view;

typedef struct idv_basic_stats {
    uint32_t struct_size;
    double min_value;
    double max_value;
    double mean_value;
    double stddev_value;
    uint64_t finite_count;
    uint64_t nan_count;
} idv_basic_stats;

typedef struct idv_data_format_api_v1 {
    uint32_t struct_size;
    idv_version api_version;
    idv_status (*open_dataset)(const char* path, const idv_open_options* options, idv_dataset_handle* out_dataset);
    idv_status (*close_dataset)(idv_dataset_handle dataset);
    idv_status (*get_dataset_info)(idv_dataset_handle dataset, idv_dataset_info* out_info);
    idv_status (*read_header)(idv_dataset_handle dataset, idv_buffer_handle* out_header);
    idv_status (*read_region)(idv_dataset_handle dataset, const idv_region_request* request, idv_buffer_handle* out_buffer);
    idv_status (*get_buffer_info)(idv_buffer_handle buffer, idv_buffer_info* out_info);
    idv_status (*release_buffer)(idv_buffer_handle buffer);
    idv_status (*get_last_error)(idv_dataset_handle dataset, idv_error_info* out_error);
} idv_data_format_api_v1;

typedef struct idv_statistics_api_v1 {
    uint32_t struct_size;
    idv_version api_version;
    idv_status (*compute_basic_stats)(const idv_array_view* input, idv_basic_stats* out_stats);
    idv_status (*get_last_error)(idv_error_info* out_error);
} idv_statistics_api_v1;

typedef idv_status (*idv_plugin_get_descriptor_fn)(idv_plugin_descriptor* out_descriptor);
typedef idv_status (*idv_plugin_initialize_fn)(const idv_kernel_services* services, idv_plugin_handle* out_plugin);
typedef idv_status (*idv_plugin_get_capability_fn)(idv_plugin_handle plugin, idv_capability_id capability, void** out_api);
typedef idv_status (*idv_plugin_shutdown_fn)(idv_plugin_handle plugin);

idv_status idv_plugin_get_descriptor(idv_plugin_descriptor* out_descriptor);
idv_status idv_plugin_initialize(const idv_kernel_services* services, idv_plugin_handle* out_plugin);
idv_status idv_plugin_get_capability(idv_plugin_handle plugin, idv_capability_id capability, void** out_api);
idv_status idv_plugin_shutdown(idv_plugin_handle plugin);

#ifdef __cplusplus
}
#endif

#endif
