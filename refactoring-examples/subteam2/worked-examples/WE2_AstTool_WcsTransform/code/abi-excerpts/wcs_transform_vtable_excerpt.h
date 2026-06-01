/*
 * WE2 - AFTER ABI excerpt.
 * Source of truth remains Team 1's ABI contract and
 * deliverables/ST2_AstTool_WCS_Plugin_Design.md.
 */

typedef void* idv_plugin_handle_t;
typedef void* idv_coordinate_frame_handle_t;
typedef void* idv_buffer_handle_t;

typedef enum idv_coordinate_space_e {
    IDV_COORDINATE_PIXEL = 1,
    IDV_COORDINATE_WORLD = 2,
    IDV_COORDINATE_SPECTRAL = 3,
    IDV_COORDINATE_ALTERNATE_SPECTRAL = 4
} idv_coordinate_space_t;

typedef struct idv_coordinate_point_s {
    double axis[8];
} idv_coordinate_point_t;

typedef struct idv_coordinate_transform_request_s {
    uint32_t struct_size;
    idv_coordinate_space_t from_space;
    idv_coordinate_space_t to_space;
    uint32_t axis_count;
    int64_t point_count;
    const idv_coordinate_point_t* input_points;
} idv_coordinate_transform_request_t;

typedef struct idv_wcs_transform_v1_s {
    uint32_t struct_size;

    idv_status_t (*transform_points)(
        idv_plugin_handle_t plugin,
        idv_coordinate_frame_handle_t frame,
        const idv_coordinate_transform_request_t* request,
        idv_buffer_handle_t* out_points);

    idv_status_t (*get_buffer_info)(
        idv_plugin_handle_t plugin,
        idv_buffer_handle_t buffer,
        idv_buffer_info_t* out_info);

    idv_status_t (*release_buffer)(
        idv_plugin_handle_t plugin,
        idv_buffer_handle_t buffer);
} idv_wcs_transform_v1_t;
