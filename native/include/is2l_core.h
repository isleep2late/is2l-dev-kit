#ifndef IS2L_CORE_H
#define IS2L_CORE_H

#include <stddef.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

#if defined(_WIN32)
#define IS2L_EXPORT __declspec(dllexport)
#else
#define IS2L_EXPORT __attribute__((visibility("default")))
#endif

#define IS2L_CORE_API_VERSION 1u
#define IS2L_CORE_RESERVED_SLOTS 32

typedef enum is2l_status {
	IS2L_OK = 0,
	IS2L_UNSUPPORTED = 1,
	IS2L_BAD_ARGUMENT = 2,
	IS2L_FAILED = 3,
	IS2L_CANCELLED = 4,
	IS2L_LIMIT = 5
} is2l_status;

typedef enum is2l_pixel_format {
	IS2L_PIXEL_RGBA8888 = 0,
	IS2L_PIXEL_BGRA8888 = 1,
	IS2L_PIXEL_RGB565 = 2
} is2l_pixel_format;

typedef enum is2l_depth_format {
	IS2L_DEPTH_NONE = 0,
	IS2L_DEPTH_FLOAT32 = 1,
	IS2L_DEPTH_UNORM24 = 2,
	IS2L_DEPTH_UNORM16 = 3
} is2l_depth_format;

typedef struct is2l_screen {
	uint32_t index;
	uint32_t width;
	uint32_t height;
	uint32_t stride;
	is2l_pixel_format format;
	const void *pixels;
	const void *second_eye;
	is2l_depth_format depth_format;
	const void *depth;
	uint32_t reserved[8];
} is2l_screen;

typedef struct is2l_audio {
	const int16_t *samples;
	size_t frames;
	uint32_t rate;
	uint32_t channels;
} is2l_audio;

typedef void (*is2l_debug_event_fn)(void *host, const char *event, const char *json, size_t len);

typedef struct is2l_host {
	uint32_t struct_size;
	uint32_t api_version;
	void *host;
	void (*log)(void *host, int level, const char *message);
	is2l_debug_event_fn debug_event;
	void *reserved[16];
} is2l_host;

typedef struct is2l_core_api {
	uint32_t struct_size;
	uint32_t api_version;
	const char *(*caps_json)(void);
	is2l_status (*init)(const is2l_host *host, const char *system_dir, const char *save_dir);
	is2l_status (*load)(const char *path, const void *data, size_t size);
	void (*unload)(void);
	void (*deinit)(void);
	void (*reset)(void);
	void (*run_frame)(void);
	void (*set_input)(uint32_t port, uint32_t button, int16_t value);
	void (*set_touch)(uint32_t screen, int32_t x, int32_t y, int down);
	uint32_t (*screen_count)(void);
	is2l_status (*screen)(uint32_t index, is2l_screen *out);
	is2l_status (*audio)(is2l_audio *out);
	size_t (*battery_size)(void);
	is2l_status (*battery_read)(void *dst, size_t len);
	is2l_status (*battery_write)(const void *src, size_t len);
	size_t (*state_size)(void);
	is2l_status (*state_save)(void *dst, size_t len);
	is2l_status (*state_load)(const void *src, size_t len);
	is2l_status (*memory_read)(uint64_t addr, void *dst, size_t len);
	is2l_status (*memory_write)(uint64_t addr, const void *src, size_t len);
	is2l_status (*view_set)(uint32_t op, const void *buf, size_t len);
	is2l_status (*debug)(const char *verb, const char *json, size_t len, char *reply, size_t reply_cap);
	is2l_status (*verb)(const char *verb, const char *json, size_t len, char *reply, size_t reply_cap);
	void *reserved[IS2L_CORE_RESERVED_SLOTS];
} is2l_core_api;

typedef const is2l_core_api *(*is2l_core_get_api_fn)(uint32_t version);

IS2L_EXPORT const is2l_core_api *is2l_core_get_api(uint32_t version);

#ifdef __cplusplus
}
#endif

#endif
