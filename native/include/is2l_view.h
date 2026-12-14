#ifndef IS2L_VIEW_H
#define IS2L_VIEW_H

#include <stddef.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

#define IS2L_VIEW_API_VERSION 1u

typedef enum is2l_view_op {
	IS2L_VIEW_CAPS = 1,
	IS2L_VIEW_FINGERPRINT = 2,
	IS2L_VIEW_GATE = 3,
	IS2L_VIEW_MATRIX = 4,
	IS2L_VIEW_FOV_SCALE = 5,
	IS2L_VIEW_ASPECT = 6,
	IS2L_VIEW_OUTPUT = 7,
	IS2L_VIEW_STEREO = 8,
	IS2L_VIEW_RESET = 9,
	IS2L_VIEW_LOG = 10,
	IS2L_DEBUG_BREAK = 64,
	IS2L_DEBUG_STEP = 65,
	IS2L_DEBUG_REGS = 66,
	IS2L_DEBUG_WATCH = 67
} is2l_view_op;

typedef enum is2l_view_result {
	IS2L_VIEW_OK = 0,
	IS2L_VIEW_UNSUPPORTED = 1,
	IS2L_VIEW_BAD_ARGUMENT = 2,
	IS2L_VIEW_GATE_MISMATCH = 3
} is2l_view_result;

#define IS2L_VIEW_FOV_MIN 250
#define IS2L_VIEW_FOV_MAX 4000
#define IS2L_VIEW_ASPECT_MIN 500
#define IS2L_VIEW_ASPECT_MAX 3000

typedef struct is2l_view_caps {
	uint32_t struct_size;
	uint32_t version;
	uint32_t matrix_slots;
	uint32_t stereo;
	uint32_t depth_export;
	uint32_t screens;
	uint32_t fov;
	uint32_t aspect;
	uint32_t output;
	uint64_t skipped;
	uint32_t reserved[8];
} is2l_view_caps;

typedef struct is2l_view_matrix {
	uint32_t mode;
	int32_t target;
	int32_t stage;
	float m[16];
} is2l_view_matrix;

typedef struct is2l_view_stereo {
	uint32_t mode;
	float separation;
	float convergence;
} is2l_view_stereo;

typedef int (*is2l_view_set_fn)(uint32_t op, const void *buf, size_t len);

int mds_view_set(uint32_t op, const void *buf, size_t len);
int azahar_view_set(uint32_t op, const void *buf, size_t len);
int eden_view_set(uint32_t op, const void *buf, size_t len);

#ifdef __cplusplus
}
#endif

#endif
