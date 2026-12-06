#ifdef _WIN32
#define _CRT_RAND_S
#else
#define _GNU_SOURCE
#endif
#define SKD_SHIM_BUILDING
#include <stdlib.h>
#include <string.h>
#ifndef _WIN32
#include <sys/random.h>
#endif

#include "skd_system.h"
#include "skd_context.h"
#include "skd_stream.h"
#include "skd_arena.h"
#include "skd_ir.h"
#include "skd_ir_image.h"
#include "skd_ir_verify.h"
#include "bto_parse.h"
#include "bto_sema.h"
#include "skd_link.h"
#include "skd_gen.h"
#include "skd_eval.h"
#include "skd_const.h"
#include "shokado_shim.h"

#define SHIM_MAX_IMPORTS 64

_Static_assert((int)SKD_SHIM_STAGE_VERTEX == (int)SKD_IR_STAGE_VERTEX, "vertex stage value");
_Static_assert((int)SKD_SHIM_STAGE_FRAGMENT == (int)SKD_IR_STAGE_FRAGMENT, "fragment stage value");
_Static_assert((int)SKD_SHIM_STAGE_COMPUTE == (int)SKD_IR_STAGE_COMPUTE, "compute stage value");

/* System: the C heap and the random bytes of the platform */

static void* heap_alloc(void* udata, SKDLength size, SKDLength alignment) {
	(void)udata;
	alignment = SKD_MAX(alignment, sizeof(void*));
	const SKDLength extra = alignment + sizeof(void*);
	unsigned char* const raw = size > SKD_LENGTH_MAX - extra
		? SKD_NULLPTR
		: (unsigned char*)malloc(size + extra);
	if (!raw) {
		return SKD_NULLPTR;
	}
	/* The pointer from malloc is kept just below the aligned block */
	void** const data = (void**)SKD_ALIGN((SKDAddress)(raw + sizeof(void*)), alignment);
	data[-1] = raw;
	return data;
}

static void heap_free(void* udata, void* data, SKDLength size, SKDLength alignment) {
	(void)udata;
	(void)size;
	(void)alignment;
	free(((void**)data)[-1]);
}

static void* heap_realloc(void* udata, void* data, SKDLength old_size, SKDLength new_size, SKDLength alignment) {
	(void)udata;
	alignment = SKD_MAX(alignment, sizeof(void*));
	const SKDLength extra = alignment + sizeof(void*);
	unsigned char* const raw = (unsigned char*)((void**)data)[-1];
	const SKDLength offset = (SKDLength)((unsigned char*)data - raw);
	unsigned char* const moved = new_size > SKD_LENGTH_MAX - extra
		? SKD_NULLPTR
		: (unsigned char*)realloc(raw, new_size + extra);
	if (!moved) {
		return SKD_NULLPTR;
	}
	void** const fresh = (void**)SKD_ALIGN((SKDAddress)(moved + sizeof(void*)), alignment);
	if ((unsigned char*)fresh != moved + offset) {
		memmove(fresh, moved + offset, SKD_MIN(old_size, new_size));
	}
	fresh[-1] = moved;
	return fresh;
}

static SKDBool random_fill(void* udata, void* data, SKDLength size) {
	SKDUint8* const bytes = (SKDUint8*)data;
	(void)udata;
#ifdef _WIN32
	for (SKDLength i = 0; i < size; i++) {
		unsigned int word = 0;
		if (rand_s(&word) != 0) {
			return false;
		}
		bytes[i] = (SKDUint8)word;
	}
	return true;
#else
	return getrandom(bytes, size, 0) == (ssize_t)size;
#endif
}

static const SKDAllocator HEAP = { heap_alloc, heap_realloc, heap_free, SKD_NULLPTR };
static const SKDRandom RANDOM = { random_fill, SKD_NULLPTR };
static const SKDSystem SYSTEM = { SKD_NULLPTR, &HEAP, &RANDOM, SKD_NULLPTR, SKD_NULLPTR };

static SKDString shim_string(const char* text) {
	return skd_string_make((SKDUint8*)text, strlen(text));
}

/* Work: a context whose diagnostics are collected as text */

typedef struct Work {
	SKDReporter     reporter;
	SKDContext      context;
	SKDString       file; /* file shown for a diagnostic without one */
	SKDBufferStream errors;
} Work;

static void work_display(void* udata, const SKDDiagnostic* diagnostic) {
	Work* const work = (Work*)udata;
	SKDStream* const out = &work->errors.stream;
	const SKDString file = skd_string_length(diagnostic->file) != 0 ? diagnostic->file : work->file;
	if (skd_string_length(file) != 0) {
		skd_fmt(out, "{}:", file);
	}
	if (diagnostic->line != 0) {
		skd_fmt(out, "{}:{}:", diagnostic->line, diagnostic->column);
	}
	if (skd_string_length(file) != 0 || diagnostic->line != 0) {
		skd_stream_print_char(out, ' ');
	}
	skd_fmt(out, "{}: {}\n", skd_diagnostic_kind_name(diagnostic->kind), diagnostic->message);
}

static SKDBool work_init(Work* work, const char* file) {
	work->reporter.display = work_display;
	work->reporter.udata = work;
	work->file = shim_string(file);
	skd_buffer_stream_init(&work->errors, SKD_NULLPTR, &HEAP);
	return skd_context_init(&work->context, &SYSTEM, &work->reporter);
}

static void work_fini(Work* work) {
	skd_context_fini(&work->context);
	skd_buffer_stream_fini(&work->errors);
}

/* The diagnostics reported so far, or the name of the status when there are none, in a malloc block */
static char* work_error(Work* work, SKDStatus status) {
	SKDString text;
	if (work->errors.length == 0) {
		skd_fmt(&work->errors.stream, "{}\n", skd_status_string(status));
	}
	skd_buffer_stream_result(&work->errors, &text);
	const SKDLength length = skd_string_length(text);
	char* const copy = (char*)malloc(length + 1);
	memcpy(copy, skd_slice_data(text), length);
	copy[length] = 0;
	return copy;
}

/* Modules */

typedef struct Unit Unit;

/* The program, or a module it imports */
struct Unit {
	SKDIRModule ir;
	SKDString   name;                      /* as imported, empty for the program */
	SKDBool     building;
	Unit*       imports[SHIM_MAX_IMPORTS]; /* direct imports and everything they import, in import order */
	SKDLength   n_imports;
};

struct skd_shim_module {
	Work                work;
	skd_shim_resolve    resolve; /* called while compiling */
	void*               udata;
	Unit                units[1 + SHIM_MAX_IMPORTS]; /* the program, then each module in the order found */
	SKDLength           n_units;
	SKDIRModule         linked;
	const SKDIRModule*  active; /* the program, or linked when it has imports to link */
	SKDArena            arena;  /* reflection arrays and strings */
	const char*         fileName;
	skd_shim_reflection reflection;
};

static void* module_alloc(skd_shim_module* module, SKDLength count, SKDLength size) {
	return skd_alloc(SKD_NULLPTR, &module->arena.allocator, SKD_MAX(count, 1) * size, SKD_ALIGNOF(SKDUint64), true);
}

static const char* module_string(skd_shim_module* module, SKDString text) {
	const SKDLength length = skd_string_length(text);
	char* const copy = (char*)module_alloc(module, length + 1, 1);
	memcpy(copy, skd_slice_data(text), length);
	return copy;
}

static SKDStatus unit_build(skd_shim_module* module, Unit* unit, const skd_shim_source* source);

static void unit_add_import(Unit* unit, Unit* import) {
	for (SKDLength i = 0; i < unit->n_imports; i++) {
		if (unit->imports[i] == import) {
			return;
		}
	}
	unit->imports[unit->n_imports++] = import;
}

/* Finds and builds a module that no unit has imported yet */
static SKDStatus unit_load(skd_shim_module* module, SKDString name, SKDDiagnostic at, Unit** out) {
	SKDContext* const ctx = &module->work.context;
	const SKDString file = module->work.file;
	skd_shim_source source;
	if (!module->resolve(module->udata, (const char*)skd_slice_data(name), skd_string_length(name), &source)) {
		skd_report(ctx, at, "can't find module '{}' as {}.bento or {}.sbc along the search paths", name, name, name);
		return SKD_STATUS_NOT_FOUND;
	}
	if (module->n_units == SKD_COUNTOF(module->units)) {
		skd_report(ctx, at, "there are too many imports");
		return SKD_STATUS_INVALID;
	}
	Unit* const unit = &module->units[module->n_units++];
	skd_ir_module_init(&unit->ir, ctx);
	unit->name = shim_string(module_string(module, name));
	unit->building = true;
	SKDStatus status = unit_build(module, unit, &source);
	unit->building = false;
	module->work.file = file;
	if (status == SKD_STATUS_OK && !skd_string_equal(unit->ir.name, name)) {
		skd_report(ctx, at, "{} contains module '{}', not '{}'", shim_string(source.path), unit->ir.name, name);
		status = SKD_STATUS_INVALID;
	}
	*out = unit;
	return status;
}

/* Gives a unit the module of that name and everything the module imports */
static SKDStatus unit_import(skd_shim_module* module, Unit* importer, SKDString name, SKDDiagnostic at) {
	Unit* unit = SKD_NULLPTR;
	for (SKDLength i = 1; i < module->n_units; i++) {
		if (skd_string_equal(module->units[i].name, name)) {
			unit = &module->units[i];
		}
	}
	if (!unit) {
		const SKDStatus status = unit_load(module, name, at, &unit);
		if (status != SKD_STATUS_OK) {
			return status;
		}
	} else if (unit->building) {
		skd_report(&module->work.context, at, "module '{}' imports itself", name);
		return SKD_STATUS_INVALID;
	}
	unit_add_import(importer, unit);
	for (SKDLength i = 0; i < unit->n_imports; i++) {
		unit_add_import(importer, unit->imports[i]);
	}
	return SKD_STATUS_OK;
}

static SKDStatus source_imports(skd_shim_module* module, Unit* unit, const BTOAST* ast) {
	const BTOASTNodes declarations = bto_ast_children(ast->root);
	for skd_slice_each(BTOASTNode* const, element, declarations) {
		const BTOASTNode* const declaration = *element;
		if (declaration->kind != BTO_AST_IMPORT) {
			continue;
		}
		const SKDDiagnostic at = bto_ast_diagnostic(ast, SKD_STATUS_NOT_FOUND, declaration->location[0]);
		const SKDStatus status = unit_import(module, unit, bto_ast_ref(declaration)->name, at);
		if (status != SKD_STATUS_OK) {
			return status;
		}
	}
	return SKD_STATUS_OK;
}

/* Parses and analyses source text into the unit, after the modules it imports */
static SKDStatus source_build(skd_shim_module* module, Unit* unit, SKDString text) {
	SKDContext* const ctx = &module->work.context;
	BTOAST tree;
	BTOParser parser;
	bto_ast_init(&tree, ctx);
	bto_parse_init(&parser, &tree);
	const SKDStatus parsed = bto_parse(&parser, module->work.file, text, ctx);
	SKDStatus status = tree.root ? source_imports(module, unit, &tree) : parsed;
	if (status == SKD_STATUS_OK) {
		const SKDIRModule* given[SHIM_MAX_IMPORTS];
		for (SKDLength i = 0; i < unit->n_imports; i++) {
			given[i] = &unit->imports[i]->ir;
		}
		const SKDIRModules modules = { given, unit->n_imports };
		const BTOSemaOptions limits = bto_sema_default_options();
		status = bto_sema(&tree, modules, &unit->ir, &limits, ctx);
	}
	bto_ast_fini(&tree);
	return parsed != SKD_STATUS_OK ? parsed : status;
}

/* Reads a precompiled module into the unit, then the modules it imports */
static SKDStatus bytecode_build(skd_shim_module* module, Unit* unit, SKDString bytes) {
	SKDContext* const ctx = &module->work.context;
	SKDStatus status = skd_ir_image_read(&unit->ir, bytes, ctx);
	if (status == SKD_STATUS_OK) {
		status = skd_ir_verify(&unit->ir, ctx);
	}
	for skd_slice_each(const SKDString, name, unit->ir.imports) {
		if (status != SKD_STATUS_OK) {
			break;
		}
		status = unit_import(module, unit, *name, skd_diagnostic_bare(SKD_STATUS_NOT_FOUND));
	}
	return status;
}

static SKDStatus unit_build(skd_shim_module* module, Unit* unit, const skd_shim_source* source) {
	/* The module keeps a 16 byte aligned copy of the input */
	const SKDLength size = SKD_MAX(source->length, 1);
	SKDUint8* const copy = (SKDUint8*)skd_alloc(SKD_NULLPTR, &unit->ir.arena.allocator, size, 16, false);
	if (!copy) {
		return SKD_STATUS_OOM;
	}
	memcpy(copy, source->data, source->length);
	const SKDString input = skd_string_make(copy, source->length);
	module->work.file = shim_string(source->path);
	return source->isBytecode ? bytecode_build(module, unit, input) : source_build(module, unit, input);
}

/* Joins the program and the modules it imports, other than std, into one program */
static SKDStatus program_link(skd_shim_module* module) {
	SKDContext* const ctx = &module->work.context;
	const Unit* const program = &module->units[0];
	const SKDIRModule* given[1 + SHIM_MAX_IMPORTS];
	SKDLength count = 0;
	given[count++] = &program->ir;
	for (SKDLength i = 0; i < program->n_imports; i++) {
		const Unit* const unit = program->imports[i];
		if (!skd_string_equal(unit->name, SKD_STRING("std"))) {
			given[count++] = &unit->ir;
		}
	}
	module->active = &program->ir;
	if (count == 1) {
		return SKD_STATUS_OK;
	}
	const SKDEvalOptions eval = skd_eval_default_options();
	module->work.file = skd_string_make(SKD_NULLPTR, 0);
	module->active = &module->linked;
	const SKDStatus status = skd_link(&module->linked, given, count, &eval, ctx);
	return status == SKD_STATUS_OK ? skd_ir_verify(&module->linked, ctx) : status;
}

/* Reflection */

static const char* reflect_type(skd_shim_module* module, const SKDType* type) {
	SKDBufferStream buffer;
	SKDString text;
	skd_buffer_stream_init(&buffer, SKD_NULLPTR, &HEAP);
	skd_type_print(&buffer.stream, type);
	skd_buffer_stream_result(&buffer, &text);
	const char* const result = module_string(module, text);
	skd_buffer_stream_fini(&buffer);
	return result;
}

/* The number of members of a struct, with nested structs replaced by their members */
static SKDLength count_flat_members(const SKDType* type) {
	SKDLength count = 0;
	for (SKDLength m = 0; m < skd_type_name_count(type); m++) {
		const SKDType* const member = skd_type_member(type, m);
		count += member->kind == SKD_TYPE_KIND_STRUCT ? count_flat_members(member) : 1;
	}
	return count;
}

/* Appends the members of a struct at a byte offset, with nested structs replaced by their members */
static void reflect_members(skd_shim_module* module, const SKDType* type, uint64_t base, skd_shim_member* out, int32_t* count) {
	for (SKDLength m = 0; m < skd_type_name_count(type); m++) {
		const SKDType* const member = skd_type_member(type, m);
		const uint64_t offset = base + (type->as.structure.offsets ? type->as.structure.offsets[m] : 0);
		if (member->kind == SKD_TYPE_KIND_STRUCT) {
			reflect_members(module, member, offset, out, count);
			continue;
		}
		skd_shim_member* const flat = &out[(*count)++];
		flat->name = module_string(module, skd_type_name(type, m));
		flat->typeName = reflect_type(module, member);
		flat->offset = offset;
	}
}

/* The constant buffer globals, and the members of the ones that are structs */
static void reflect_globals(skd_shim_module* module) {
	const SKDIRGlobals globals = module->active->globals;
	skd_shim_reflection* const reflection = &module->reflection;
	SKDLength n_members = 0;
	for skd_slice_each(SKDIRGlobal* const, element, globals) {
		const SKDType* const type = skd_type_unarray(skd_type_nonref((*element)->symbol.type));
		if ((*element)->binding.kind == SKD_IR_BIND_CONSTANT && type->kind == SKD_TYPE_KIND_STRUCT) {
			n_members += count_flat_members(type);
		}
	}
	skd_shim_global* const outGlobals = (skd_shim_global*)module_alloc(module, skd_slice_length(globals), sizeof(skd_shim_global));
	skd_shim_member* const outMembers = (skd_shim_member*)module_alloc(module, n_members, sizeof(skd_shim_member));
	for skd_slice_each(SKDIRGlobal* const, element, globals) {
		const SKDIRGlobal* const global = *element;
		if (global->binding.kind != SKD_IR_BIND_CONSTANT) {
			continue;
		}
		const SKDType* const declared = skd_type_nonref(global->symbol.type);
		const SKDType* const type = skd_type_unarray(declared);
		skd_shim_global* const out = &outGlobals[reflection->globalCount++];
		out->name = module_string(module, global->symbol.name);
		out->binding = global->binding.number;
		out->typeSize = declared->size;
		out->firstMember = (uint32_t)reflection->memberCount;
		if (type->kind != SKD_TYPE_KIND_STRUCT) {
			continue;
		}
		reflect_members(module, type, 0, outMembers, &reflection->memberCount);
		out->memberCount = (uint32_t)reflection->memberCount - out->firstMember;
	}
	reflection->globals = outGlobals;
	reflection->members = outMembers;
}

/* The entry points that have a body */
static void reflect_entries(skd_shim_module* module) {
	const SKDIRFunctions functions = module->active->functions;
	skd_shim_reflection* const reflection = &module->reflection;
	skd_shim_entry* const entries = (skd_shim_entry*)module_alloc(module, skd_slice_length(functions), sizeof(skd_shim_entry));
	for skd_slice_each(SKDIRFunction* const, element, functions) {
		const SKDIRFunction* const fn = *element;
		if (fn->stage == SKD_IR_STAGE_NONE || !skd_ir_body(fn)) {
			continue;
		}
		skd_shim_entry* const out = &entries[reflection->entryCount++];
		out->name = module_string(module, fn->symbol.name);
		out->stage = (int32_t)fn->stage;
	}
	reflection->entries = entries;
}

/* The fields of every feature block */
static SKDStatus reflect_features(skd_shim_module* module) {
	const SKDIRGlobals globals = module->active->globals;
	skd_shim_reflection* const reflection = &module->reflection;
	SKDLength n_fields = 0;
	for skd_slice_each(SKDIRGlobal* const, element, globals) {
		const SKDType* const type = (*element)->symbol.type;
		if (skd_type_is_feature(type)) {
			n_fields += skd_type_name_count(type);
		}
	}
	skd_shim_feature_field* const fields = (skd_shim_feature_field*)module_alloc(module, n_fields, sizeof(skd_shim_feature_field));
	reflection->features = fields;
	for skd_slice_each(SKDIRGlobal* const, element, globals) {
		const SKDIRGlobal* const global = *element;
		const SKDType* const type = global->symbol.type;
		if (!skd_type_is_feature(type)) {
			continue;
		}
		const char* const feature = module_string(module, global->symbol.name);
		const SKDLength count = skd_type_name_count(type);
		for (SKDLength m = 0; m < count; m++) {
			const SKDType* const member = skd_type_member(type, m);
			const SKDScalarKind scalar = skd_type_scalar_of(member).kind;
			skd_shim_feature_field* const out = &fields[reflection->featureCount++];
			out->feature = feature;
			out->name = module_string(module, skd_type_name(type, m));
			if (member->kind == SKD_TYPE_KIND_DOMAIN) {
				const SKDRanges ranges = member->as.domain.ranges;
				if (scalar == SKD_SCALAR_KIND_FLOAT || skd_slice_length(ranges) != 1) {
					skd_report(&module->work.context, skd_diagnostic_bare(SKD_STATUS_INVALID),
						"feature '{}.{}' must be an integer domain with one range", global->symbol.name,
						skd_type_name(type, m));
					return SKD_STATUS_INVALID;
				}
				const SKDRange range = skd_slice_load(ranges, 0);
				out->kind = SKD_SHIM_FEATURE_DOMAIN;
				out->low = (uint32_t)range.low;
				out->max = (uint32_t)range.high;
			} else if (scalar == SKD_SCALAR_KIND_BOOL) {
				out->kind = SKD_SHIM_FEATURE_BOOLEAN;
				out->max = 1;
			} else {
				out->kind = SKD_SHIM_FEATURE_OTHER;
			}
		}
	}
	return SKD_STATUS_OK;
}

void skd_shim_module_free(skd_shim_module* module) {
	if (!module) {
		return;
	}
	skd_ir_module_fini(&module->linked);
	for (SKDLength i = 0; i < module->n_units; i++) {
		skd_ir_module_fini(&module->units[i].ir);
	}
	skd_arena_fini(&module->arena);
	work_fini(&module->work);
	free(module);
}

skd_shim_module* skd_shim_compile(const char* source, size_t length, const char* fileName,
	skd_shim_resolve resolve, void* udata, char** errorOut)
{
	skd_shim_module* const module = (skd_shim_module*)calloc(1, sizeof(skd_shim_module));
	Unit* const program = &module->units[0];
	SKDContext* const ctx = &module->work.context;
	SKDStatus status = SKD_STATUS_INVALID;
	*errorOut = NULL;
	const SKDBool ready = work_init(&module->work, fileName);
	skd_arena_init(&module->arena, &HEAP, 0);
	skd_ir_module_init(&module->linked, ctx);
	skd_ir_module_init(&program->ir, ctx);
	module->n_units = 1;
	module->resolve = resolve;
	module->udata = udata;
	module->fileName = module_string(module, module->work.file);
	if (ready) {
		const skd_shim_source text = { module->fileName, source, length, 0 };
		status = unit_build(module, program, &text);
	}
	if (status == SKD_STATUS_OK) {
		status = program_link(module);
	}
	if (status == SKD_STATUS_OK) {
		reflect_globals(module);
		reflect_entries(module);
		status = reflect_features(module);
	}
	if (status != SKD_STATUS_OK) {
		*errorOut = work_error(&module->work, status);
		skd_shim_module_free(module);
		return NULL;
	}
	return module;
}

const skd_shim_reflection* skd_shim_reflect(const skd_shim_module* module) {
	return &module->reflection;
}

/* Generate */

/* Instantiates each feature block with its fields set to their values, taken in reflection order */
static SKDStatus features_instantiate(const skd_shim_module* module, SKDIRModule* clone, const uint32_t* values,
	SKDContext* ctx)
{
	SKDArena* const scratch = skd_acquire_scratch(ctx);
	const SKDAllocator* const allocator = &scratch->allocator;
	const SKDEvalOptions eval = skd_eval_default_options();
	const SKDIRGlobals globals = clone->globals;
	SKDIRFeature* const list = SKD_ALLOC_ARRAY(ctx, allocator, SKDIRFeature, skd_slice_length(globals), true);
	SKDLength n_features = 0;
	int field = 0;
	for skd_slice_each(SKDIRGlobal* const, element, globals) {
		const SKDIRGlobal* const global = *element;
		const SKDType* const type = global->symbol.type;
		if (!skd_type_is_feature(type)) {
			continue;
		}
		const SKDLength count = skd_type_name_count(type);
		SKDUint8* const bytes = SKD_ALLOC_ARRAY(ctx, allocator, SKDUint8, type->size, true);
		SKDUint64* const lanes = SKD_ALLOC_ARRAY(ctx, allocator, SKDUint64, count, true);
		SKDLength at = 0;
		for (SKDLength m = 0; m < count; m++) {
			lanes[m] = values[field];
			if (module->reflection.features[field].kind == SKD_SHIM_FEATURE_BOOLEAN) {
				lanes[m] = values[field] != 0;
			}
			field++;
		}
		skd_const_store(type, bytes, lanes, &at);
		list[n_features].name = global->symbol.name;
		list[n_features].payload = skd_agg(SKDBytes){ bytes, type->size };
		n_features++;
	}
	const SKDIRFeatures features = { list, n_features };
	const SKDStatus status = skd_ir_instantiate(clone, features, &eval, ctx, skd_diagnostic_locate_none, SKD_NULLPTR);
	skd_release_scratch(ctx, scratch);
	return status;
}

static int32_t scalar_of(const SKDType* type) {
	switch (skd_type_scalar_of(type).kind) {
	case SKD_SCALAR_KIND_FLOAT: return SKD_SHIM_SCALAR_FLOAT;
	case SKD_SCALAR_KIND_SINT: return SKD_SHIM_SCALAR_SINT;
	case SKD_SCALAR_KIND_UINT: return SKD_SHIM_SCALAR_UINT;
	default: return SKD_SHIM_SCALAR_NONE;
	}
}

static uint32_t length_of(const SKDType* declared) {
	return declared->kind == SKD_TYPE_KIND_ARRAY ? (uint32_t)skd_type_length(declared) : 1;
}

/* The attributes of a generated entry point and the textures it reaches, in a malloc block */
static skd_shim_input* inputs_build(SKDIRModule* ir, SKDContext* ctx, SKDString entryName, int* count) {
	const SKDLength n_functions = skd_slice_length(ir->functions);
	const SKDLength n_globals = skd_slice_length(ir->globals);
	const SKDIRFunction* entry = SKD_NULLPTR;
	SKDBitset reachedFunctions;
	SKDBitset reachedGlobals;
	skd_bitset_init(ctx, &reachedFunctions, &HEAP, n_functions);
	skd_bitset_init(ctx, &reachedGlobals, &HEAP, n_globals);
	for (SKDLength i = 0; i < n_functions; i++) {
		const SKDIRFunction* const fn = skd_slice_load(ir->functions, i);
		if (fn->stage != SKD_IR_STAGE_NONE && skd_ir_body(fn) && skd_string_equal(entryName, fn->symbol.name)) {
			entry = fn;
			skd_bitset_mark(&reachedFunctions, i);
		}
	}
	skd_ir_reach(ir, &reachedFunctions, &reachedGlobals, ctx);

	const SKDTypes params = skd_type_params(entry->symbol.type);
	const SKDLength n_params = skd_slice_length(entry->inputs);
	skd_shim_input* const inputs = (skd_shim_input*)calloc(n_params + n_globals + 1, sizeof(skd_shim_input));
	for (SKDLength i = 0; i < n_params; i++) {
		const SKDIRBinding binding = skd_slice_load(entry->inputs, i);
		if (binding.kind != SKD_IR_BIND_ATTRIBUTE) {
			continue;
		}
		const SKDType* const declared = skd_type_nonref(skd_slice_load(params, i));
		const SKDType* const type = skd_type_unarray(declared);
		skd_shim_input* const input = &inputs[(*count)++];
		input->kind = SKD_SHIM_INPUT_ATTRIBUTE;
		input->binding = binding.number;
		input->length = length_of(declared);
		input->scalar = scalar_of(type);
		input->components = skd_type_lanes(type);
	}
	for (SKDLength i = 0; i < n_globals; i++) {
		const SKDIRGlobal* const global = skd_slice_load(ir->globals, i);
		if (global->binding.kind != SKD_IR_BIND_TEXTURE || !skd_bitset_test(&reachedGlobals, i)) {
			continue;
		}
		const SKDType* const declared = skd_type_nonref(global->symbol.type);
		const SKDType* const type = skd_type_unarray(declared);
		if (type->kind != SKD_TYPE_KIND_IMAGE || type->as.image.kind == SKD_IMAGE_STORAGE) {
			continue;
		}
		skd_shim_input* const input = &inputs[(*count)++];
		input->kind = SKD_SHIM_INPUT_TEXTURE;
		input->binding = global->binding.number;
		input->length = length_of(declared);
		input->dimensions = type->as.image.dimensions;
		input->layered = type->as.image.layered;
		input->multisampled = type->as.image.multisampled;
	}
	skd_bitset_fini(&reachedGlobals);
	skd_bitset_fini(&reachedFunctions);
	return inputs;
}

int skd_shim_generate(const skd_shim_module* module, const char* entry,
	const uint32_t* featureValues, uint32_t glOptions,
	uint32_t** spirvOut, size_t* wordCountOut, skd_shim_input** inputsOut, int* inputCountOut,
	char** errorOut)
{
	Work work;
	SKDContext* const ctx = &work.context;
	SKDIRModule clone;
	SKDBufferStream code;
	SKDString bytes;
	SKDStatus status = SKD_STATUS_INVALID;
	*spirvOut = NULL;
	*wordCountOut = 0;
	*inputsOut = NULL;
	*inputCountOut = 0;
	*errorOut = NULL;
	const SKDBool ready = work_init(&work, module->fileName);
	skd_ir_module_init(&clone, ctx);
	skd_buffer_stream_init(&code, SKD_NULLPTR, &HEAP);
	if (ready) {
		status = skd_ir_module_clone(&clone, module->active, ctx);
	}
	if (status == SKD_STATUS_OK && module->reflection.featureCount != 0) {
		status = features_instantiate(module, &clone, featureValues, ctx);
	}
	if (status == SKD_STATUS_OK) {
		SKDGenOptions gen = skd_gen_default_options();
		gen.entry = shim_string(entry);
		gen.environment = SKD_STRING("opengl4.5");
		gen.opt = SKD_OPT_ALL;
		/* Fast transforms match the OpenGL default, so no NoContraction decorations are emitted */
		gen.math_override = true;
		gen.math_flags = SKD_IR_FAST_TRANSFORMS;
		gen.gl_demote_to_helper_invocation = (glOptions & SKD_SHIM_GL_DEMOTE_TO_HELPER_INVOCATION) != 0;
		gen.gl_integer_dot_product = (glOptions & SKD_SHIM_GL_INTEGER_DOT_PRODUCT) != 0;
		gen.gl_shader_integer_functions2 = (glOptions & SKD_SHIM_GL_SHADER_INTEGER_FUNCTIONS2) != 0;
		gen.gl_shader_trinary_minmax = (glOptions & SKD_SHIM_GL_SHADER_TRINARY_MINMAX) != 0;
		gen.gl_shader_atomic_float = (glOptions & SKD_SHIM_GL_SHADER_ATOMIC_FLOAT) != 0;
		gen.gl_shader_atomic_float2 = (glOptions & SKD_SHIM_GL_SHADER_ATOMIC_FLOAT2) != 0;
		gen.gl_shader_atomic_int64 = (glOptions & SKD_SHIM_GL_SHADER_ATOMIC_INT64) != 0;
		gen.gl_shader_subgroup_rotate = (glOptions & SKD_SHIM_GL_SHADER_SUBGROUP_ROTATE) != 0;
		status = skd_gen(SKD_STRING("spirv"), &clone, &gen, &code.stream, ctx);
	}
	if (status == SKD_STATUS_OK) {
		status = skd_buffer_stream_result(&code, &bytes);
	}
	if (status == SKD_STATUS_OK) {
		const size_t size = skd_string_length(bytes);
		uint32_t* const words = (uint32_t*)malloc(size);
		memcpy(words, skd_slice_data(bytes), size);
		*spirvOut = words;
		*wordCountOut = size / 4;
		/* Generation leaves only what the entry reaches, so the inputs are read after it */
		*inputsOut = inputs_build(&clone, ctx, shim_string(entry), inputCountOut);
	} else {
		*errorOut = work_error(&work, status);
	}
	skd_buffer_stream_fini(&code);
	skd_ir_module_fini(&clone);
	work_fini(&work);
	return status == SKD_STATUS_OK ? 0 : 1;
}

void skd_shim_free(void* pointer) {
	free(pointer);
}
