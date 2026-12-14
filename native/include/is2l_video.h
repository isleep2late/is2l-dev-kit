#ifndef IS2L_VIDEO_H
#define IS2L_VIDEO_H

#include <stddef.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

#define IS2L_VIDEO_API_VERSION 1u

typedef enum is2l_video_caps_bits {
	IS2L_VIDEO_MONO = 1,
	IS2L_VIDEO_STEREO = 2,
	IS2L_VIDEO_DEPTH = 4,
	IS2L_VIDEO_COMPOSITE = 8
} is2l_video_caps_bits;

typedef struct is2l_video_buffer {
	uint32_t struct_size;
	uint32_t screen;
	uint32_t eye;
	uint32_t width;
	uint32_t height;
	uint32_t stride;
	uint32_t pixel_format;
	uint64_t frame;
	const void *pixels;
	uint32_t reserved[8];
} is2l_video_buffer;

typedef struct is2l_depth_buffer {
	uint32_t struct_size;
	uint32_t screen;
	uint32_t width;
	uint32_t height;
	uint32_t depth_format;
	uint64_t frame;
	const void *depth;
	uint32_t reserved[8];
} is2l_depth_buffer;

typedef uint32_t (*is2l_video_caps_fn)(void);
typedef int (*is2l_video_read_fn)(uint32_t screen, uint32_t eye, is2l_video_buffer *out);
typedef int (*is2l_video_depth_fn)(uint32_t screen, is2l_depth_buffer *out);

uint32_t azahar_video_caps(void);
int azahar_video_read(uint32_t screen, uint32_t eye, is2l_video_buffer *out);
uint32_t eden_video_caps(void);
int eden_video_depth(uint32_t screen, is2l_depth_buffer *out);
uint32_t mds_video_caps(void);

#ifdef __cplusplus
}
#endif

#endif
