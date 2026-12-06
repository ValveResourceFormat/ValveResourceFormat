#ifndef SHOKADO_SHIM_H
#define SHOKADO_SHIM_H

#include <stddef.h>
#include <stdint.h>

#if defined(_WIN32)
#if defined(SKD_SHIM_BUILDING)
#define SKD_SHIM_API __declspec(dllexport)
#else
#define SKD_SHIM_API __declspec(dllimport)
#endif
#else
#define SKD_SHIM_API __attribute__((visibility("default")))
#endif

#ifdef __cplusplus
extern "C" {
#endif

typedef struct skd_shim_module skd_shim_module;

/* One constant buffer global of the module. */
typedef struct skd_shim_global {
	const char* name;
	uint32_t    binding;
	uint32_t    firstMember;      /* index into the member array, for a struct */
	uint32_t    memberCount;
	uint64_t    typeSize;         /* bytes */
} skd_shim_global;

typedef struct skd_shim_member {
	const char* name;
	const char* typeName;
	uint64_t    offset; /* bytes into the struct */
} skd_shim_member;

/* Stage of an entry point. */
enum {
	SKD_SHIM_STAGE_VERTEX = 1,
	SKD_SHIM_STAGE_FRAGMENT = 2,
	SKD_SHIM_STAGE_COMPUTE = 3
};

/* One entry point of the module that has a body. */
typedef struct skd_shim_entry {
	const char* name;
	int32_t     stage; /* SKD_SHIM_STAGE_* */
} skd_shim_entry;

/* Kind of a feature field. */
enum {
	SKD_SHIM_FEATURE_BOOLEAN = 1,
	SKD_SHIM_FEATURE_DOMAIN = 2, /* one range of integers, low to max */
	SKD_SHIM_FEATURE_OTHER = 3
};

/* One field of a feature block of the linked program. */
typedef struct skd_shim_feature_field {
	const char* feature; /* "Feature" or "module::Feature" */
	const char* name;
	int32_t     kind; /* SKD_SHIM_FEATURE_* */
	uint32_t    low;  /* smallest value, 0 for a boolean */
	uint32_t    max;  /* largest value, 1 for a boolean */
} skd_shim_feature_field;

/* What a module declares, in declaration order. */
typedef struct skd_shim_reflection {
	const skd_shim_global*        globals;
	const skd_shim_member*        members;
	const skd_shim_entry*         entries;
	const skd_shim_feature_field* features;
	int32_t                       globalCount;
	int32_t                       memberCount;
	int32_t                       entryCount;
	int32_t                       featureCount;
} skd_shim_reflection;

/* Kind of an entry point input. */
enum {
	SKD_SHIM_INPUT_ATTRIBUTE = 1,
	SKD_SHIM_INPUT_TEXTURE = 2
};

/* Scalar type of an attribute. */
enum {
	SKD_SHIM_SCALAR_NONE = 0,
	SKD_SHIM_SCALAR_FLOAT = 1,
	SKD_SHIM_SCALAR_SINT = 2,
	SKD_SHIM_SCALAR_UINT = 3
};

/* One attribute or sampled texture the entry point declares. A texture is a sampled or texel fetch image;
   storage images are not listed. */
typedef struct skd_shim_input {
	int32_t  kind;         /* SKD_SHIM_INPUT_* */
	uint32_t binding;      /* attribute location, or texture unit */
	uint32_t length;       /* array element count, 1 for a non-array */
	int32_t  scalar;       /* attribute: SKD_SHIM_SCALAR_* */
	uint32_t components;   /* attribute: 1 to 4 */
	uint32_t dimensions;   /* texture: 1, 2 or 3, or 6 for a cube */
	int32_t  layered;      /* texture: nonzero for an array of layers */
	int32_t  multisampled; /* texture */
} skd_shim_input;

/* The module an import names. */
typedef struct skd_shim_source {
	const char* path;       /* shown in diagnostics */
	const void* data;
	size_t      length;
	int32_t     isBytecode; /* a compiled .sbc module, not Bento source text */
} skd_shim_source;

/* Finds the module `import name;` names, where name is not terminated. Returns nonzero with *source filled
   when there is one; its path and data stay valid until skd_shim_compile returns. */
typedef int32_t (*skd_shim_resolve)(void* udata, const char* name, size_t nameLength, skd_shim_source* source);

/* Parses one Bento source and links the modules it imports, each found once through resolve.
   Returns NULL and sets *errorOut (free with skd_shim_free) on failure. */
SKD_SHIM_API skd_shim_module* skd_shim_compile(const char* source, size_t length, const char* fileName,
	skd_shim_resolve resolve, void* udata, char** errorOut);

/* Extensions the host GL context has, as bits of the glOptions argument of skd_shim_generate. */
enum {
	SKD_SHIM_GL_DEMOTE_TO_HELPER_INVOCATION = 1 << 0,
	SKD_SHIM_GL_INTEGER_DOT_PRODUCT = 1 << 1,
	SKD_SHIM_GL_SHADER_INTEGER_FUNCTIONS2 = 1 << 2,
	SKD_SHIM_GL_SHADER_TRINARY_MINMAX = 1 << 3,
	SKD_SHIM_GL_SHADER_ATOMIC_FLOAT = 1 << 4,
	SKD_SHIM_GL_SHADER_ATOMIC_FLOAT2 = 1 << 5,
	SKD_SHIM_GL_SHADER_ATOMIC_INT64 = 1 << 6,
	SKD_SHIM_GL_SHADER_SUBGROUP_ROTATE = 1 << 7
};

/* Generates OpenGL 4.5 SPIR-V with every call inlined. featureValues holds one value per feature field
   of skd_shim_reflect, in that order, nonzero for a true boolean. glOptions is a mask of SKD_SHIM_GL_*.
   Safe to call concurrently on one module.
   Returns 0 on success; *spirvOut and *inputsOut are freed with skd_shim_free. The inputs are the
   attributes and textures the entry point declares once the features are applied.
   Sets *errorOut (free with skd_shim_free) on failure. */
SKD_SHIM_API int skd_shim_generate(const skd_shim_module* module, const char* entry,
	const uint32_t* featureValues, uint32_t glOptions,
	uint32_t** spirvOut, size_t* wordCountOut, skd_shim_input** inputsOut, int* inputCountOut,
	char** errorOut);

/* The constant buffer globals, entry points and feature fields. Valid until the module is freed. */
SKD_SHIM_API const skd_shim_reflection* skd_shim_reflect(const skd_shim_module* module);

SKD_SHIM_API void skd_shim_free(void* pointer);
SKD_SHIM_API void skd_shim_module_free(skd_shim_module* module);

#ifdef __cplusplus
}
#endif

#endif
