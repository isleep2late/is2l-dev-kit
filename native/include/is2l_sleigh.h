#ifndef IS2L_SLEIGH_H
#define IS2L_SLEIGH_H

#include <stddef.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

#if defined(_WIN32)
#define IS2L_SLEIGH_EXPORT __declspec(dllexport)
#else
#define IS2L_SLEIGH_EXPORT __attribute__((visibility("default")))
#endif

#define IS2L_SLEIGH_API_VERSION 1u

typedef enum is2l_re_status {
	IS2L_RE_OK = 0,
	IS2L_RE_CANCELLED = 1,
	IS2L_RE_LIMIT = 2,
	IS2L_RE_UNSUPPORTED = 3,
	IS2L_RE_BAD_LANGUAGE = 4,
	IS2L_RE_BAD_ADDRESS = 5,
	IS2L_RE_ERROR = 6
} is2l_re_status;

typedef struct is2l_re_caps {
	uint32_t struct_size;
	uint32_t version;
	uint32_t has_disasm;
	uint32_t has_pcode;
	uint32_t has_decompiler;
	uint32_t max_instructions;
	uint32_t reserved[8];
} is2l_re_caps;

typedef struct is2l_re_limits {
	uint32_t timeout_ms;
	uint32_t max_memory_mb;
	uint32_t max_instructions;
} is2l_re_limits;

typedef struct is2l_re_host {
	uint32_t struct_size;
	void *user;
	int (*read_bytes)(void *user, uint64_t addr, uint8_t *dst, size_t len);
	const char *(*symbol_at)(void *user, uint64_t addr);
	void *reserved[8];
} is2l_re_host;

typedef struct is2l_re_language is2l_re_language;
typedef struct is2l_re_cancel is2l_re_cancel;

IS2L_SLEIGH_EXPORT uint32_t is2l_sleigh_api_version(void);
IS2L_SLEIGH_EXPORT is2l_re_status is2l_sleigh_caps(is2l_re_caps *out);
IS2L_SLEIGH_EXPORT is2l_re_status is2l_sleigh_open_language(const char *sla_path, const char *pspec_path, const char *cspec_path, is2l_re_language **out);
IS2L_SLEIGH_EXPORT void is2l_sleigh_close_language(is2l_re_language *language);
IS2L_SLEIGH_EXPORT is2l_re_cancel *is2l_sleigh_cancel_new(void);
IS2L_SLEIGH_EXPORT void is2l_sleigh_cancel_set(is2l_re_cancel *cancel);
IS2L_SLEIGH_EXPORT void is2l_sleigh_cancel_free(is2l_re_cancel *cancel);
IS2L_SLEIGH_EXPORT is2l_re_status is2l_sleigh_disasm(is2l_re_language *language, const is2l_re_host *host, uint64_t addr, uint32_t count, const is2l_re_limits *limits, is2l_re_cancel *cancel, char **json_out, size_t *len_out);
IS2L_SLEIGH_EXPORT is2l_re_status is2l_sleigh_pcode(is2l_re_language *language, const is2l_re_host *host, uint64_t addr, uint32_t count, const is2l_re_limits *limits, is2l_re_cancel *cancel, char **json_out, size_t *len_out);
IS2L_SLEIGH_EXPORT is2l_re_status is2l_sleigh_decompile(is2l_re_language *language, const is2l_re_host *host, uint64_t addr, const char *compiler_spec, const is2l_re_limits *limits, is2l_re_cancel *cancel, char **c_out, size_t *len_out);
IS2L_SLEIGH_EXPORT void is2l_sleigh_free(char *buffer);

#ifdef __cplusplus
}
#endif

#endif
