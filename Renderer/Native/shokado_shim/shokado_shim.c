#ifdef _WIN32
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#define _CRT_RAND_S
#else
#define _GNU_SOURCE
#endif
#define SKD_SHIM_BUILDING
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#ifdef _WIN32
#include <windows.h>

#undef near
#undef far
#else
#include <dlfcn.h>
#include <pthread.h>
#include <sys/random.h>
#endif

#include "skd_system.h"
#include "skd_context.h"
#include "skd_stream.h"
#include "skd_hash.h"
#include "skd_ir.h"
#include "skd_ir_image.h"
#include "skd_ir_verify.h"
#include "skd_ir_instance.h"
#include "bto_parse.h"
#include "bto_sema.h"
#include "skd_link.h"
#include "skd_gen.h"
#include "skd_eval.h"
#include "skd_const.h"
#include "skd_math.h"
#include "shokado_shim.h"

#define SHIM_MAX_FIELDS 64
#define SHIM_MAX_MODULES 64

_Static_assert(SKD_SHIM_STAGE_VERTEX == SKD_IR_STAGE_VERTEX, "vertex stage value");
_Static_assert(SKD_SHIM_STAGE_FRAGMENT == SKD_IR_STAGE_FRAGMENT, "fragment stage value");
_Static_assert(SKD_SHIM_STAGE_COMPUTE == SKD_IR_STAGE_COMPUTE, "compute stage value");

static SKDString shim_string(const char* text) {
	return skd_string_make((SKDUint8*)text, strlen(text));
}

static char* copy_bytes(const char* data, size_t length) {
	char* const copy = (char*)malloc(length + 1);
	if (copy) {
		memcpy(copy, data, length);
		copy[length] = 0;
	}
	return copy;
}

static char* copy_string(const char* text) {
	return copy_bytes(text, strlen(text));
}

static char* copy_skd_string(SKDString text) {
	return copy_bytes((const char*)skd_slice_data(text), skd_string_length(text));
}

/* Work: a context with its own heap and a reporter that collects diagnostics into text */

typedef struct Work {
#ifdef _WIN32
	HANDLE       heap;
#endif
	SKDAllocator allocator;
	SKDRandom    random;
	SKDSystem    system;
	SKDReporter  reporter;
	SKDContext   context;
	SKDString    file; /* file shown for a diagnostic without one */
	char*        diag;
	size_t       diagLength;
	size_t       diagCapacity;
} Work;

static void diag_append(Work* work, const char* text, size_t length) {
	if (work->diagLength + length + 1 > work->diagCapacity) {
		size_t capacity = work->diagCapacity ? work->diagCapacity * 2 : 256;
		while (capacity < work->diagLength + length + 1) {
			capacity *= 2;
		}
		char* const grown = (char*)realloc(work->diag, capacity);
		if (!grown) {
			return;
		}
		work->diag = grown;
		work->diagCapacity = capacity;
	}
	memcpy(work->diag + work->diagLength, text, length);
	work->diagLength += length;
	work->diag[work->diagLength] = 0;
}

static void diag_text(Work* work, const char* text) {
	diag_append(work, text, strlen(text));
}

static void work_display(void* udata, const SKDDiagnostic* diagnostic) {
	Work* const work = (Work*)udata;
	const SKDString file = skd_string_length(diagnostic->file) != 0 ? diagnostic->file : work->file;
	const SKDString kind = skd_diagnostic_kind_name(diagnostic->kind);
	char number[48];
	if (skd_string_length(file) != 0) {
		diag_append(work, (const char*)skd_slice_data(file), skd_string_length(file));
		diag_text(work, ":");
	}
	if (diagnostic->line != 0) {
		snprintf(number, sizeof number, "%u:%u:", diagnostic->line, diagnostic->column);
		diag_text(work, number);
	}
	if (skd_string_length(file) != 0 || diagnostic->line != 0) {
		diag_text(work, " ");
	}
	diag_append(work, (const char*)skd_slice_data(kind), skd_string_length(kind));
	diag_text(work, ": ");
	diag_append(work, (const char*)skd_slice_data(diagnostic->message), skd_string_length(diagnostic->message));
	diag_text(work, "\n");
}

/* The text of the diagnostics reported so far, or the name of the status when there are none */
static char* error_text(Work* work, SKDStatus status) {
	if (work->diagLength == 0) {
		const SKDString name = skd_status_string(status);
		diag_append(work, (const char*)skd_slice_data(name), skd_string_length(name));
		diag_text(work, "\n");
	}
	return copy_string(work->diag ? work->diag : "");
}

#ifdef _WIN32

/* Heap of one work, without locking: a work is only used by one thread at a time. */
static void* heap_alloc(void* udata, SKDLength size, SKDLength alignment) {
	alignment = SKD_MAX(alignment, sizeof(void*));
	const SKDLength extra = alignment + sizeof(void*);
	unsigned char* const raw = size > SKD_LENGTH_MAX - extra
		? SKD_NULLPTR
		: (unsigned char*)HeapAlloc((HANDLE)udata, 0, size + extra);
	if (!raw) {
		return SKD_NULLPTR;
	}
	void** const data = (void**)SKD_ALIGN((SKDAddress)(raw + sizeof(void*)), alignment);
	data[-1] = raw;
	return data;
}

static void heap_free(void* udata, void* data, SKDLength size, SKDLength alignment) {
	(void)size;
	(void)alignment;
	HeapFree((HANDLE)udata, 0, ((void**)data)[-1]);
}

static void* heap_realloc(void* udata, void* data, SKDLength old_size, SKDLength new_size, SKDLength alignment) {
	alignment = SKD_MAX(alignment, sizeof(void*));
	const SKDLength extra = alignment + sizeof(void*);
	unsigned char* const raw = (unsigned char*)((void**)data)[-1];
	const SKDLength offset = (SKDLength)((unsigned char*)data - raw);
	unsigned char* const moved = new_size > SKD_LENGTH_MAX - extra
		? SKD_NULLPTR
		: (unsigned char*)HeapReAlloc((HANDLE)udata, 0, raw, new_size + extra);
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

static SKDBool heap_init(Work* work) {
	work->heap = HeapCreate(HEAP_NO_SERIALIZE, 0, 0);
	work->allocator.udata = work->heap;
	return work->heap != NULL;
}

static void heap_fini(Work* work) {
	HeapDestroy(work->heap);
}

static SKDBool random_fill(void* udata, void* data, SKDLength size) {
	SKDUint8* const bytes = (SKDUint8*)data;
	(void)udata;
	for (SKDLength i = 0; i < size; i++) {
		unsigned int word = 0;
		if (rand_s(&word) != 0) {
			return false;
		}
		bytes[i] = (SKDUint8)word;
	}
	return true;
}

#else

static void* heap_alloc(void* udata, SKDLength size, SKDLength alignment) {
	void* data = NULL;
	(void)udata;
	alignment = SKD_MAX(alignment, sizeof(void*));
	if (posix_memalign(&data, alignment, size ? size : 1) != 0) {
		return SKD_NULLPTR;
	}
	return data;
}

static void heap_free(void* udata, void* data, SKDLength size, SKDLength alignment) {
	(void)udata;
	(void)size;
	(void)alignment;
	free(data);
}

static void* heap_realloc(void* udata, void* data, SKDLength old_size, SKDLength new_size, SKDLength alignment) {
	void* const moved = heap_alloc(udata, new_size, alignment);
	if (!moved) {
		return SKD_NULLPTR;
	}
	memcpy(moved, data, SKD_MIN(old_size, new_size));
	free(data);
	return moved;
}

static SKDBool heap_init(Work* work) {
	work->allocator.udata = NULL;
	return true;
}

static void heap_fini(Work* work) {
	(void)work;
}

static SKDBool random_fill(void* udata, void* data, SKDLength size) {
	SKDUint8* const bytes = (SKDUint8*)data;
	(void)udata;
	for (SKDLength done = 0; done < size;) {
		const ssize_t got = getrandom(bytes + done, size - done, 0);
		if (got <= 0) {
			return false;
		}
		done += (SKDLength)got;
	}
	return true;
}

#endif

static Work* work_create(void) {
	Work* const work = (Work*)calloc(1, sizeof(Work));
	if (!work) {
		return NULL;
	}
	const SKDBool heapReady = heap_init(work);
	work->allocator.alloc = heap_alloc;
	work->allocator.realloc = heap_realloc;
	work->allocator.free = heap_free;
	work->random.fill = random_fill;
	work->system.allocator = &work->allocator;
	work->system.random = &work->random;
	work->reporter.display = work_display;
	work->reporter.udata = work;
	if (!heapReady || !skd_context_init(&work->context, &work->system, &work->reporter)) {
		if (heapReady) {
			heap_fini(work);
		}
		free(work);
		return NULL;
	}
	return work;
}

static void work_destroy(Work* work) {
	if (!work) {
		return;
	}
	skd_context_fini(&work->context);
	heap_fini(work);
	free(work->diag);
	free(work);
}

/* Files */

#ifdef _WIN32

static wchar_t* to_wide(const char* text) {
	const int count = MultiByteToWideChar(CP_UTF8, 0, text, -1, NULL, 0);
	if (count <= 0) {
		return NULL;
	}
	wchar_t* const wide = (wchar_t*)malloc((size_t)count * sizeof(wchar_t));
	if (wide) {
		MultiByteToWideChar(CP_UTF8, 0, text, -1, wide, count);
	}
	return wide;
}

static char* from_wide(const wchar_t* wide) {
	const int count = WideCharToMultiByte(CP_UTF8, 0, wide, -1, NULL, 0, NULL, NULL);
	if (count <= 0) {
		return NULL;
	}
	char* const text = (char*)malloc((size_t)count);
	if (text) {
		WideCharToMultiByte(CP_UTF8, 0, wide, -1, text, count, NULL, NULL);
	}
	return text;
}

/* Absolute path with forward slashes */
static char* full_path(const char* path) {
	wchar_t* const wide = to_wide(path);
	if (!wide) {
		return NULL;
	}
	const DWORD count = GetFullPathNameW(wide, 0, NULL, NULL);
	wchar_t* const full = count ? (wchar_t*)malloc(count * sizeof(wchar_t)) : NULL;
	char* text = NULL;
	if (full && GetFullPathNameW(wide, count, full, NULL) != 0) {
		text = from_wide(full);
	}
	free(full);
	free(wide);
	for (char* c = text; c && *c; c++) {
		if (*c == '\\') {
			*c = '/';
		}
	}
	return text;
}

/* Whole contents of a file, in a malloc block. */
static SKDBool read_file(const char* path, char** data, size_t* length) {
	wchar_t* const wide = to_wide(path);
	if (!wide) {
		return false;
	}
	const HANDLE file = CreateFileW(wide, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
		NULL, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, NULL);
	free(wide);
	if (file == INVALID_HANDLE_VALUE) {
		return false;
	}
	LARGE_INTEGER size;
	char* bytes = NULL;
	SKDBool ok = GetFileSizeEx(file, &size) && size.QuadPart < 0x40000000;
	if (ok) {
		bytes = (char*)malloc((size_t)size.QuadPart + 1);
		ok = bytes != NULL;
	}
	size_t done = 0;
	while (ok && done < (size_t)size.QuadPart) {
		DWORD got = 0;
		ok = ReadFile(file, bytes + done, (DWORD)((size_t)size.QuadPart - done), &got, NULL) && got != 0;
		done += got;
	}
	CloseHandle(file);
	if (!ok) {
		free(bytes);
		return false;
	}
	bytes[done] = 0;
	*data = bytes;
	*length = done;
	return true;
}

static char* library_directory(void) {
	HMODULE handle = NULL;
	wchar_t path[MAX_PATH];
	if (!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
	                        (LPCWSTR)&library_directory, &handle)) {
		return NULL;
	}
	const DWORD length = GetModuleFileNameW(handle, path, MAX_PATH);
	if (length == 0 || length >= MAX_PATH) {
		return NULL;
	}
	wchar_t* slash = path + length;
	while (slash > path && slash[-1] != L'\\' && slash[-1] != L'/') {
		slash--;
	}
	if (slash == path) {
		return NULL;
	}
	slash[-1] = 0;
	return from_wide(path);
}

/* Path and module name order, case-insensitive on Windows */
#define path_compare _stricmp

#else

static char* full_path(const char* path) {
	return realpath(path, NULL);
}

/* Whole contents of a file, in a malloc block. */
static SKDBool read_file(const char* path, char** data, size_t* length) {
	FILE* const file = fopen(path, "rb");
	if (!file) {
		return false;
	}
	char* bytes = NULL;
	size_t done = 0;
	SKDBool ok = fseek(file, 0, SEEK_END) == 0;
	const long size = ok ? ftell(file) : -1;
	ok = ok && size >= 0 && size < 0x40000000 && fseek(file, 0, SEEK_SET) == 0;
	if (ok) {
		bytes = (char*)malloc((size_t)size + 1);
		ok = bytes != NULL;
	}
	if (ok) {
		done = fread(bytes, 1, (size_t)size, file);
		ok = done == (size_t)size;
	}
	fclose(file);
	if (!ok) {
		free(bytes);
		return false;
	}
	bytes[done] = 0;
	*data = bytes;
	*length = done;
	return true;
}

static char* library_directory(void) {
	Dl_info info;
	if (!dladdr((void*)&library_directory, &info) || !info.dli_fname) {
		return NULL;
	}
	char* const path = realpath(info.dli_fname, NULL);
	if (!path) {
		return NULL;
	}
	char* const slash = strrchr(path, '/');
	if (!slash) {
		free(path);
		return NULL;
	}
	*slash = 0;
	return path;
}

/* Path and module name order, case-sensitive elsewhere */
#define path_compare strcmp

#endif

/* Imported modules: compiled once per file contents and shared by every importer */

typedef struct Unit Unit;

typedef struct UnitList {
	Unit** items;
	size_t count;
	size_t capacity;
} UnitList;

typedef struct Imports {
	UnitList direct;  /* in import order, borrowed from closure */
	UnitList closure; /* direct imports and everything they import, each holding a reference */
} Imports;

struct Unit {
	Work*      work;
	SKDIRModule ir;
	SKDBool    hasIr;
	char*      name;
	char*      path;
	SKDBool    isMemory; /* given as source text, not read from a file */
	SKDDigest  hash;
	Imports    imports;
	long       refs;
};

typedef struct Search {
	const char* const* directories;
	int                count;
	const char* const* moduleNames; /* searched first */
	const char* const* moduleSources;
	int                moduleCount;
	const char*        libraryDirectory; /* searched last */
} Search;

/* The files being compiled, innermost first, to catch an import cycle */
typedef struct Chain Chain;

struct Chain {
	const char*  path;
	const Chain* parent;
};

/* Recursive, as a release under the lock can reach another release */
#ifdef _WIN32
static CRITICAL_SECTION cache_lock;

static void cache_enter(void) {
	EnterCriticalSection(&cache_lock);
}

static void cache_leave(void) {
	LeaveCriticalSection(&cache_lock);
}
#else
static pthread_mutex_t cache_lock = PTHREAD_RECURSIVE_MUTEX_INITIALIZER_NP;

static void cache_enter(void) {
	pthread_mutex_lock(&cache_lock);
}

static void cache_leave(void) {
	pthread_mutex_unlock(&cache_lock);
}
#endif

static Unit**           cache_items;
static size_t           cache_count;
static size_t           cache_capacity;

static SKDStatus unit_resolve(Work* work, SKDString name, SKDDiagnostic at, const Search* search,
	const Chain* chain, Unit** out);

static SKDBool list_push(UnitList* list, Unit* unit) {
	if (list->count == list->capacity) {
		const size_t capacity = list->capacity ? list->capacity * 2 : 8;
		Unit** const grown = (Unit**)realloc(list->items, capacity * sizeof(Unit*));
		if (!grown) {
			return false;
		}
		list->items = grown;
		list->capacity = capacity;
	}
	list->items[list->count++] = unit;
	return true;
}

static void unit_release(Unit* unit);

static void unit_retain(Unit* unit) {
	cache_enter();
	unit->refs++;
	cache_leave();
}

static void imports_fini(Imports* imports) {
	for (size_t i = 0; i < imports->closure.count; i++) {
		unit_release(imports->closure.items[i]);
	}
	free(imports->closure.items);
	free(imports->direct.items);
}

static void unit_destroy(Unit* unit) {
	for (size_t i = 0; i < cache_count; i++) {
		if (cache_items[i] == unit) {
			cache_items[i] = cache_items[--cache_count];
			break;
		}
	}
	if (unit->hasIr) {
		skd_ir_module_fini(&unit->ir);
	}
	imports_fini(&unit->imports);
	work_destroy(unit->work);
	free(unit->name);
	free(unit->path);
	free(unit);
}

static void unit_release(Unit* unit) {
	cache_enter();
	if (--unit->refs == 0) {
		unit_destroy(unit);
	}
	cache_leave();
}

/* Adds a unit to a closure, failing when another file has the same module name */
static SKDBool closure_include(Work* work, UnitList* closure, Unit* unit) {
	for (size_t i = 0; i < closure->count; i++) {
		Unit* const other = closure->items[i];
		if (other == unit) {
			return true;
		}
		if (path_compare(other->name, unit->name) == 0) {
			skd_report(&work->context, skd_diagnostic_bare(SKD_STATUS_INVALID),
				"module '{}' is imported from both {} and {}", shim_string(unit->name),
				shim_string(other->path), shim_string(unit->path));
			return false;
		}
	}
	if (!list_push(closure, unit)) {
		skd_raise(&work->context, SKD_STATUS_OOM);
		return false;
	}
	unit_retain(unit);
	return true;
}

static SKDStatus imports_add(Work* work, Imports* imports, SKDString name, SKDDiagnostic at,
	const Search* search, const Chain* chain)
{
	Unit* unit = NULL;
	const SKDStatus status = unit_resolve(work, name, at, search, chain, &unit);
	if (status != SKD_STATUS_OK) {
		return status;
	}
	SKDBool ok = closure_include(work, &imports->closure, unit);
	for (size_t i = 0; ok && i < unit->imports.closure.count; i++) {
		ok = closure_include(work, &imports->closure, unit->imports.closure.items[i]);
	}
	if (ok) {
		ok = list_push(&imports->direct, unit);
	}
	unit_release(unit);
	if (ok && imports->closure.count > SHIM_MAX_MODULES) {
		skd_report(&work->context, at, "there are too many imports");
		return SKD_STATUS_INVALID;
	}
	return ok ? SKD_STATUS_OK : SKD_STATUS_INVALID;
}

static SKDStatus imports_add_ast(Work* work, Imports* imports, const BTOAST* ast, const Search* search,
	const Chain* chain)
{
	const BTOASTNodes declarations = bto_ast_children(ast->root);
	for skd_slice_each(BTOASTNode* const, element, declarations) {
		const BTOASTNode* const declaration = *element;
		if (declaration->kind != BTO_AST_IMPORT) {
			continue;
		}
		const SKDDiagnostic at = bto_ast_diagnostic(ast, SKD_STATUS_NOT_FOUND, declaration->location[0]);
		const SKDStatus status = imports_add(work, imports, bto_ast_ref(declaration)->name, at, search, chain);
		if (status != SKD_STATUS_OK) {
			return status;
		}
	}
	return SKD_STATUS_OK;
}

/* Parses and analyses a source into an initialized module, collecting its imports */
static SKDStatus source_build(Work* work, SKDIRModule* module, const char* source, size_t length,
	const char* name, const Search* search, const Chain* chain, Imports* imports)
{
	SKDContext* const ctx = &work->context;
	const SKDAllocator* const heap = &work->allocator;
	BTOAST tree;
	BTOParser parser;
	work->file = shim_string(name);
	bto_ast_init(&tree, ctx);
	SKDUint8* const text = (SKDUint8*)skd_alloc(SKD_NULLPTR, heap, length ? length : 1, 16, false);
	if (!text) {
		return SKD_STATUS_OOM;
	}
	memcpy(text, source, length);
	bto_parse_init(&parser, &tree);
	const SKDStatus parsed = bto_parse(&parser, work->file, skd_string_make(text, length), ctx);
	SKDStatus status = parsed;
	if (tree.root) {
		const Chain link = { name, chain };
		status = imports_add_ast(work, imports, &tree, search, &link);
	}
	if (status == SKD_STATUS_OK) {
		const SKDIRModule* given[SHIM_MAX_MODULES];
		for (size_t i = 0; i < imports->closure.count; i++) {
			given[i] = &imports->closure.items[i]->ir;
		}
		const SKDIRModules modules = { given, imports->closure.count };
		const BTOSemaOptions limits = bto_sema_default_options();
		status = bto_sema(&tree, modules, module, &limits, ctx);
		status = parsed != SKD_STATUS_OK ? parsed : status;
	}
	bto_ast_fini(&tree);
	skd_free(heap, text, length ? length : 1, 16);
	return status;
}

/* Reads a precompiled module into an initialized module, collecting its imports */
static SKDStatus bytecode_build(Work* work, SKDIRModule* module, const char* data, size_t length,
	const char* path, const Search* search, const Chain* chain, Imports* imports)
{
	SKDContext* const ctx = &work->context;
	work->file = shim_string(path);
	SKDUint8* const copy = (SKDUint8*)skd_alloc(ctx, &module->arena.allocator, length ? length : 1, 16, false);
	if (!copy) {
		return SKD_STATUS_OOM;
	}
	memcpy(copy, data, length);
	SKDStatus status = skd_ir_image_read(module, skd_string_make(copy, length), ctx);
	if (status == SKD_STATUS_OK) {
		status = skd_ir_verify(module, ctx);
	}
	const Chain link = { path, chain };
	for skd_slice_each(const SKDString, name, module->imports) {
		if (status != SKD_STATUS_OK) {
			break;
		}
		status = imports_add(work, imports, *name, skd_diagnostic_bare(SKD_STATUS_NOT_FOUND), search, &link);
	}
	return status;
}

/* The module source given by name, which has no file. */
static SKDBool module_find_memory(const Search* search, SKDString name, char** path, char** data, size_t* length) {
	for (int i = 0; i < search->moduleCount; i++) {
		if (!skd_string_equal(name, shim_string(search->moduleNames[i]))) {
			continue;
		}
		char candidate[1024];
		snprintf(candidate, sizeof candidate, "<memory>/%s.bento", search->moduleNames[i]);
		*path = copy_string(candidate);
		*length = strlen(search->moduleSources[i]);
		*data = copy_bytes(search->moduleSources[i], *length);
		return true;
	}
	return false;
}

/* The module given by name, then the first name.bento and name.sbc of each search directory. */
static SKDBool module_find(const Search* search, SKDString name, char** path, char** data, size_t* length,
	SKDBool* isSource, SKDBool* isMemory)
{
	static const char* const extensions[] = { ".bento", ".sbc" };
	*isMemory = module_find_memory(search, name, path, data, length);
	if (*isMemory) {
		*isSource = true;
		return true;
	}
	const int count = search->count + (search->libraryDirectory ? 1 : 0);
	for (int d = 0; d < count; d++) {
		const char* const directory = d < search->count ? search->directories[d] : search->libraryDirectory;
		for (int e = 0; e < 2; e++) {
			char candidate[1024];
			snprintf(candidate, sizeof candidate, "%s/%.*s%s", directory, (int)skd_string_length(name),
				(const char*)skd_slice_data(name), extensions[e]);
			char* const full = full_path(candidate);
			if (full && read_file(full, data, length)) {
				*path = full;
				*isSource = e == 0;
				return true;
			}
			free(full);
		}
	}
	return false;
}

static SKDDigest digest_of(const char* data, size_t length) {
	SKDHashState state;
	skd_hash_begin(&state, SKD_HASH_SHA256);
	skd_hash_update(&state, data, length);
	return skd_hash_final(&state);
}

/* A cached unit is current when each module it imports still resolves to the unit it was built with. */
static SKDBool unit_current(Work* work, const Unit* unit, const Search* search, const Chain* chain) {
	const size_t mark = work->diagLength;
	for (size_t i = 0; i < unit->imports.direct.count; i++) {
		const Unit* const direct = unit->imports.direct.items[i];
		Unit* resolved = NULL;
		const SKDStatus status = unit_resolve(work, shim_string(direct->name),
			skd_diagnostic_bare(SKD_STATUS_NOT_FOUND), search, chain, &resolved);
		const SKDBool same = status == SKD_STATUS_OK && resolved == direct;
		if (resolved) {
			unit_release(resolved);
		}
		if (!same) {
			work->diagLength = mark;
			if (work->diag) {
				work->diag[mark] = 0;
			}
			return false;
		}
	}
	return true;
}

static SKDStatus unit_resolve_locked(Work* work, SKDString name, SKDDiagnostic at, const Search* search,
	const Chain* chain, Unit** out)
{
	char* path = NULL;
	char* data = NULL;
	size_t length = 0;
	SKDBool isSource = false;
	SKDBool isMemory = false;
	SKDStatus status = SKD_STATUS_OK;
	if (!module_find(search, name, &path, &data, &length, &isSource, &isMemory)) {
		skd_report(&work->context, at, "can't find module '{}' as {}.bento or {}.sbc along the search paths",
			name, name, name);
		return SKD_STATUS_NOT_FOUND;
	}
	for (const Chain* link = chain; link; link = link->parent) {
		if (path_compare(link->path, path) == 0) {
			skd_report(&work->context, at, "module '{}' imports itself", name);
			status = SKD_STATUS_INVALID;
			goto done;
		}
	}
	const SKDDigest hash = digest_of(data, length);
	for (size_t i = 0; i < cache_count; i++) {
		Unit* const cached = cache_items[i];
		if (path_compare(cached->path, path) == 0 && memcmp(cached->hash.bytes, hash.bytes, sizeof hash.bytes) == 0
		 && unit_current(work, cached, search, chain))
		{
			cached->refs++;
			*out = cached;
			goto done;
		}
	}

	Unit* const unit = (Unit*)calloc(1, sizeof(Unit));
	if (!unit) {
		status = SKD_STATUS_OOM;
		goto done;
	}
	unit->refs = 1;
	unit->name = copy_skd_string(name);
	unit->path = path;
	unit->isMemory = isMemory;
	path = NULL;
	unit->hash = hash;
	unit->work = work_create();
	if (!unit->work) {
		status = SKD_STATUS_OOM;
	} else {
		skd_ir_module_init(&unit->ir, &unit->work->context);
		unit->hasIr = true;
		status = isSource
			? source_build(unit->work, &unit->ir, data, length, unit->path, search, chain, &unit->imports)
			: bytecode_build(unit->work, &unit->ir, data, length, unit->path, search, chain, &unit->imports);
	}
	if (status == SKD_STATUS_OK && !skd_string_equal(unit->ir.name, name)) {
		skd_report(&work->context, at, "{} contains module '{}', not '{}'", shim_string(unit->path),
			unit->ir.name, name);
		status = SKD_STATUS_INVALID;
	}
	if (status == SKD_STATUS_OK && cache_count == cache_capacity) {
		const size_t capacity = cache_capacity ? cache_capacity * 2 : 16;
		Unit** const grown = (Unit**)realloc(cache_items, capacity * sizeof(Unit*));
		if (grown) {
			cache_items = grown;
			cache_capacity = capacity;
		} else {
			status = SKD_STATUS_OOM;
		}
	}
	if (status != SKD_STATUS_OK) {
		if (unit->work && unit->work->diagLength != 0) {
			diag_append(work, unit->work->diag, unit->work->diagLength);
		}
		unit_destroy(unit);
	} else {
		cache_items[cache_count++] = unit;
		*out = unit;
	}
done:
	free(path);
	free(data);
	return status;
}

static SKDStatus unit_resolve(Work* work, SKDString name, SKDDiagnostic at, const Search* search,
	const Chain* chain, Unit** out)
{
	*out = NULL;
	cache_enter();
	const SKDStatus status = unit_resolve_locked(work, name, at, search, chain, out);
	cache_leave();
	return status;
}

/* Modules */

struct skd_shim_module {
	Work*                work;
	Imports              imports;
	SKDIRModule          program;
	SKDIRModule          linked;
	const SKDIRModule*   active;
	SKDBool              hasProgram;
	SKDBool              hasLinked;
	char*                fileName;
	char**               paths;
	int                  pathCount;
	char**               pool;
	size_t               poolLength;
	size_t               poolCapacity;
	skd_shim_global*     globals;
	int                  globalCount;
	skd_shim_member*     members;
	int                  memberCount;
	skd_shim_entry*      entries;
	int                  entryCount;
	skd_shim_feature_field* features;
	int                  featureCount;
};

static void pool_add(skd_shim_module* module, char* pointer) {
	if (module->poolLength == module->poolCapacity) {
		module->poolCapacity = module->poolCapacity ? module->poolCapacity * 2 : 64;
		module->pool = (char**)realloc(module->pool, module->poolCapacity * sizeof(char*));
	}
	module->pool[module->poolLength++] = pointer;
}

static const char* pool_copy(skd_shim_module* module, const char* data, size_t length) {
	char* const copy = copy_bytes(data, length);
	pool_add(module, copy);
	return copy;
}

static const char* pool_string(skd_shim_module* module, SKDString text) {
	return pool_copy(module, (const char*)skd_slice_data(text), skd_string_length(text));
}

static const char* pool_type(skd_shim_module* module, const SKDType* type) {
	Work* const work = module->work;
	SKDBufferStream buffer;
	SKDString text;
	skd_buffer_stream_init(&buffer, NULL, &work->allocator);
	skd_type_print(&buffer.stream, type);
	const char* result = "";
	if (skd_buffer_stream_result(&buffer, &text) == SKD_STATUS_OK) {
		result = pool_string(module, text);
	}
	skd_buffer_stream_fini(&buffer);
	return result;
}

static SKDBool is_resource_bind(int kind) {
	return kind == SKD_IR_BIND_CONSTANT;
}

static void reflect_build(skd_shim_module* module) {
	const SKDIRModule* const ir = module->active;
	const SKDLength total = skd_slice_length(ir->globals);
	int memberCapacity = 0;
	for (SKDLength i = 0; i < total; i++) {
		const SKDIRGlobal* const global = skd_slice_load(ir->globals, i);
		if (!is_resource_bind(global->binding.kind)) {
			continue;
		}
		const SKDType* const type = skd_type_unarray(skd_type_nonref(global->symbol.type));
		if (type->kind == SKD_TYPE_KIND_STRUCT) {
			memberCapacity += (int)skd_type_name_count(type);
		}
	}
	module->globals = (skd_shim_global*)calloc(total + 1, sizeof(skd_shim_global));
	module->members = (skd_shim_member*)calloc((size_t)memberCapacity + 1, sizeof(skd_shim_member));
	for (SKDLength i = 0; i < total; i++) {
		const SKDIRGlobal* const global = skd_slice_load(ir->globals, i);
		if (!is_resource_bind(global->binding.kind)) {
			continue;
		}
		skd_shim_global* const out = &module->globals[module->globalCount++];
		const SKDType* const declared = skd_type_nonref(global->symbol.type);
		const SKDType* const type = skd_type_unarray(declared);
		out->name = pool_string(module, global->symbol.name);
		out->binding = global->binding.number;
		out->typeSize = declared->size;
		out->firstMember = (uint32_t)module->memberCount;
		if (type->kind != SKD_TYPE_KIND_STRUCT) {
			continue;
		}
		const SKDLength count = skd_type_name_count(type);
		for (SKDLength m = 0; m < count; m++) {
			const SKDType* const memberType = skd_type_member(type, m);
			skd_shim_member* const member = &module->members[module->memberCount++];
			member->name = pool_string(module, skd_type_name(type, m));
			member->typeName = pool_type(module, memberType);
			member->offset = type->as.structure.offsets ? type->as.structure.offsets[m] : 0;
		}
		out->memberCount = (uint32_t)count;
	}
}

/* The entry points of the program with a body, in declaration order */
static void entries_build(skd_shim_module* module) {
	const SKDIRFunctions functions = module->active->functions;
	module->entries = (skd_shim_entry*)calloc(skd_slice_length(functions) + 1, sizeof(skd_shim_entry));
	for skd_slice_each(SKDIRFunction* const, elem, functions) {
		const SKDIRFunction* const fn = *elem;
		if (fn->stage == SKD_IR_STAGE_NONE || !skd_ir_body(fn)) {
			continue;
		}
		skd_shim_entry* const out = &module->entries[module->entryCount++];
		out->name = pool_string(module, fn->symbol.name);
		out->stage = (int32_t)fn->stage;
	}
}

/* The fields of every feature block of the program, in declaration order */
static SKDStatus features_build(skd_shim_module* module) {
	const SKDIRModule* const ir = module->active;
	const SKDLength total = skd_slice_length(ir->globals);
	SKDLength capacity = 0;
	for (SKDLength i = 0; i < total; i++) {
		const SKDType* const type = skd_slice_load(ir->globals, i)->symbol.type;
		if (skd_type_is_feature(type)) {
			capacity += skd_type_name_count(type);
		}
	}
	module->features = (skd_shim_feature_field*)calloc(capacity + 1, sizeof(skd_shim_feature_field));
	for (SKDLength i = 0; i < total; i++) {
		const SKDIRGlobal* const global = skd_slice_load(ir->globals, i);
		const SKDType* const type = global->symbol.type;
		if (!skd_type_is_feature(type)) {
			continue;
		}
		const char* const feature = pool_string(module, global->symbol.name);
		const SKDLength count = skd_type_name_count(type);
		for (SKDLength m = 0; m < count; m++) {
			const SKDType* const memberType = skd_type_member(type, m);
			skd_shim_feature_field* const out = &module->features[module->featureCount++];
			out->feature = feature;
			out->name = pool_string(module, skd_type_name(type, m));
			if (memberType->kind == SKD_TYPE_KIND_DOMAIN) {
				const SKDRanges ranges = memberType->as.domain.ranges;
				if (skd_type_scalar_of(memberType).kind == SKD_SCALAR_KIND_FLOAT || skd_slice_length(ranges) != 1) {
					skd_report(&module->work->context, skd_diagnostic_bare(SKD_STATUS_INVALID),
						"feature '{}.{}' must be an integer domain with one range", shim_string(feature),
						skd_type_name(type, m));
					return SKD_STATUS_INVALID;
				}
				const SKDRange range = skd_slice_load(ranges, 0);
				out->kind = SKD_SHIM_FEATURE_DOMAIN;
				out->low = (uint32_t)range.low;
				out->max = (uint32_t)range.high;
			} else if (skd_type_scalar_of(memberType).kind == SKD_SCALAR_KIND_BOOL) {
				out->kind = SKD_SHIM_FEATURE_BOOLEAN;
				out->max = 1;
			} else {
				out->kind = SKD_SHIM_FEATURE_OTHER;
			}
		}
	}
	return SKD_STATUS_OK;
}

/* The module file, then each imported file, without repeats */
static void dependencies_build(skd_shim_module* module) {
	const size_t count = module->imports.closure.count + 1;
	module->paths = (char**)calloc(count, sizeof(char*));
	module->paths[module->pathCount++] = copy_string(module->fileName);
	for (size_t i = 0; i < module->imports.closure.count; i++) {
		const Unit* const unit = module->imports.closure.items[i];
		if (!unit->isMemory) {
			module->paths[module->pathCount++] = copy_string(unit->path);
		}
	}
}

void skd_shim_module_free(skd_shim_module* module) {
	if (!module) {
		return;
	}
	if (module->hasLinked) {
		skd_ir_module_fini(&module->linked);
	}
	if (module->hasProgram) {
		skd_ir_module_fini(&module->program);
	}
	imports_fini(&module->imports);
	work_destroy(module->work);
	for (size_t i = 0; i < module->poolLength; i++) {
		free(module->pool[i]);
	}
	for (int i = 0; i < module->pathCount; i++) {
		free(module->paths[i]);
	}
	free(module->paths);
	free(module->pool);
	free(module->globals);
	free(module->members);
	free(module->entries);
	free(module->features);
	free(module->fileName);
	free(module);
}

/* Joins the program and the modules it imports, other than std, into one program. */
static SKDStatus program_link(skd_shim_module* module) {
	const SKDIRModule* given[SHIM_MAX_MODULES + 1];
	SKDLength count = 0;
	given[count++] = &module->program;
	for (size_t i = 0; i < module->imports.closure.count; i++) {
		const Unit* const unit = module->imports.closure.items[i];
		if (strcmp(unit->name, "std") != 0) {
			given[count++] = &unit->ir;
		}
	}
	module->active = &module->program;
	if (count == 1) {
		return SKD_STATUS_OK;
	}
	SKDContext* const ctx = &module->work->context;
	const SKDEvalOptions eval = skd_eval_default_options();
	skd_ir_module_init(&module->linked, ctx);
	module->hasLinked = true;
	module->work->file = skd_string_make(SKD_NULLPTR, 0);
	SKDStatus status = skd_link(&module->linked, given, count, &eval, ctx);
	if (status == SKD_STATUS_OK) {
		status = skd_ir_verify(&module->linked, ctx);
	}
	module->active = &module->linked;
	return status;
}

skd_shim_module* skd_shim_compile(const char* source, size_t length, const char* fileName,
	const char* const* includeDirs, int includeDirCount,
	const char* const* moduleNames, const char* const* moduleSources, int moduleCount, char** errorOut)
{
	*errorOut = NULL;
	skd_shim_module* const module = (skd_shim_module*)calloc(1, sizeof(skd_shim_module));
	Work* const work = work_create();
	if (!module || !work) {
		work_destroy(work);
		free(module);
		*errorOut = copy_string("out of memory\n");
		return NULL;
	}
	char* const libraryDirectory = library_directory();
	const Search search = { includeDirs, includeDirCount, moduleNames, moduleSources, moduleCount, libraryDirectory };
	module->work = work;
	module->fileName = copy_string(fileName);
	skd_ir_module_init(&module->program, &work->context);
	module->hasProgram = true;

	SKDStatus status = source_build(work, &module->program, source, length, module->fileName, &search, NULL,
		&module->imports);
	if (status == SKD_STATUS_OK) {
		status = program_link(module);
	}
	free(libraryDirectory);
	if (status != SKD_STATUS_OK) {
		*errorOut = error_text(work, status);
		skd_shim_module_free(module);
		return NULL;
	}
	reflect_build(module);
	entries_build(module);
	status = features_build(module);
	if (status != SKD_STATUS_OK) {
		*errorOut = error_text(work, status);
		skd_shim_module_free(module);
		return NULL;
	}
	dependencies_build(module);
	return module;
}

/* Feature values, encoded per feature block and instantiated into the module */

typedef struct FeatureField {
	SKDString feature;
	SKDString field;
	SKDString value;
} FeatureField;

typedef struct FeatureFields {
	FeatureField items[SHIM_MAX_FIELDS];
	SKDLength    count;
} FeatureFields;

/* Parses an unsigned integer for a domain field, or true or false for a boolean field. */
static SKDUint64 value_parse(const SKDType* type, SKDString text) {
	SKDUint64 lane = 0;
	if (type->kind == SKD_TYPE_KIND_DOMAIN) {
		skd_const_parse_integer(text, SKD_CONST_RADIX_ANY, &lane);
		return lane;
	}
	return skd_string_equal(text, SKD_STRING("true"));
}

static SKDDiagnostic location_bare(const void* udata, SKDLocation at) {
	(void)udata;
	(void)at;
	return skd_diagnostic_bare(SKD_STATUS_INVALID);
}

static const FeatureField* field_find(const FeatureFields* fields, SKDString feature, SKDString name) {
	for (SKDLength i = 0; i < fields->count; i++) {
		const FeatureField* const field = &fields->items[i];
		if (skd_string_equal(field->feature, feature) && skd_string_equal(field->field, name)) {
			return field;
		}
	}
	return SKD_NULLPTR;
}

static SKDBool feature_repeats(const FeatureFields* fields, SKDLength id) {
	const SKDString feature = fields->items[id].feature;
	for (SKDLength i = 0; i < id; i++) {
		if (skd_string_equal(fields->items[i].feature, feature)) {
			return true;
		}
	}
	return false;
}

static const SKDType* feature_type(SKDIRModule* module, SKDContext* ctx, SKDString name) {
	SKDLength cursor = SKD_TABLE_START;
	SKDUint32 id = 0;
	while (skd_ir_find_symbol(module, ctx, name, SKD_IR_SYMBOL_GLOBAL, &cursor, &id)) {
		const SKDType* const type = skd_slice_load(module->globals, id)->symbol.type;
		if (skd_type_is_feature(type)) {
			return type;
		}
	}
	return SKD_NULLPTR;
}

static SKDStatus payload_encode(SKDContext* ctx, SKDArena* scratch, const FeatureFields* fields,
                                const SKDType* type, SKDIRFeature* feature)
{
	const SKDTypes members = skd_type_params(type);
	const SKDLength count = skd_slice_length(members);
	SKDUint8* const bytes = SKD_ALLOC_ARRAY(ctx, &scratch->allocator, SKDUint8, type->size, true);
	SKDUint64* const lanes = SKD_ALLOC_ARRAY(ctx, &scratch->allocator, SKDUint64, count, true);
	SKDLength at = 0;
	if (!bytes || !lanes) {
		return SKD_STATUS_OOM;
	}
	for skd_slice_enumerate(i, members) {
		const SKDType* const member = skd_slice_load(members, i);
		const SKDString name = type->as.structure.names[i];
		const FeatureField* const field = field_find(fields, feature->name, name);
		lanes[i] = value_parse(member, field->value);
	}
	skd_const_store(type, bytes, lanes, &at);
	feature->payload = skd_agg(SKDBytes){ bytes, type->size };
	return SKD_STATUS_OK;
}

static SKDStatus features_instantiate(SKDContext* ctx, SKDIRModule* module, const FeatureFields* fields) {
	SKDArena* const scratch = skd_acquire_scratch(ctx);
	const SKDEvalOptions eval = skd_eval_default_options();
	SKDArray(SKDIRFeature, SHIM_MAX_FIELDS) list;
	SKDIRFeatures features;
	SKDStatus status = SKD_STATUS_INVALID;
	skd_array_init(list);
	for (SKDLength i = 0; i < fields->count; i++) {
		SKDIRFeature feature = { fields->items[i].feature, { SKD_NULLPTR, 0 } };
		if (feature_repeats(fields, i)) {
			continue;
		}
		const SKDType* const type = feature_type(module, ctx, feature.name);
		status = payload_encode(ctx, scratch, fields, type, &feature);
		if (status != SKD_STATUS_OK) {
			goto cleanup;
		}
		skd_array_push(list, feature);
	}
	features = skd_agg(SKDIRFeatures){ skd_array_begin(list), skd_array_length(list) };
	status = skd_ir_instantiate(module, features, &eval, ctx, location_bare, SKD_NULLPTR);
cleanup:
	skd_release_scratch(ctx, scratch);
	return status;
}

/* Attributes and textures of an entry point */

static int32_t scalar_of(const SKDType* type) {
	switch (skd_type_scalar_of(type).kind) {
	case SKD_SCALAR_KIND_FLOAT: return SKD_SHIM_SCALAR_FLOAT;
	case SKD_SCALAR_KIND_SINT: return SKD_SHIM_SCALAR_SINT;
	case SKD_SCALAR_KIND_UINT: return SKD_SHIM_SCALAR_UINT;
	default: return SKD_SHIM_SCALAR_NONE;
	}
}

static skd_shim_input* inputs_build(SKDIRModule* ir, SKDContext* ctx, const SKDAllocator* allocator,
	const char* entryName, int* count)
{
	const SKDString wanted = shim_string(entryName);
	const SKDIRFunction* entry = SKD_NULLPTR;
	SKDLength entryIndex = 0;
	*count = 0;
	for (SKDLength i = 0; i < skd_slice_length(ir->functions); i++) {
		const SKDIRFunction* const fn = skd_slice_load(ir->functions, i);
		if (fn->stage != SKD_IR_STAGE_NONE && skd_ir_body(fn) && skd_string_equal(wanted, fn->symbol.name)) {
			entry = fn;
			entryIndex = i;
		}
	}
	const SKDLength globalCount = skd_slice_length(ir->globals);
	const SKDLength entryCount = entry ? skd_slice_length(entry->inputs) : 0;
	skd_shim_input* const inputs = (skd_shim_input*)calloc(entryCount + globalCount + 1, sizeof(skd_shim_input));
	for (SKDLength i = 0; i < entryCount; i++) {
		const SKDTypes params = skd_type_params(entry->symbol.type);
		const SKDIRBinding binding = skd_slice_load(entry->inputs, i);
		if (binding.kind != SKD_IR_BIND_ATTRIBUTE) {
			continue;
		}
		const SKDType* const declared = skd_type_nonref(skd_slice_load(params, i));
		const SKDType* const type = skd_type_unarray(declared);
		skd_shim_input* const input = &inputs[(*count)++];
		input->kind = SKD_SHIM_INPUT_ATTRIBUTE;
		input->binding = binding.number;
		input->length = declared->kind == SKD_TYPE_KIND_ARRAY ? (uint32_t)skd_type_length(declared) : 1;
		input->scalar = scalar_of(type);
		input->components = skd_type_lanes(type);
	}
	const SKDLength functionCount = skd_slice_length(ir->functions);
	SKDBitset reachedFunctions;
	SKDBitset reachedGlobals;
	skd_bitset_init(ctx, &reachedFunctions, allocator, functionCount);
	skd_bitset_init(ctx, &reachedGlobals, allocator, globalCount);
	if (entry) {
		skd_bitset_mark(&reachedFunctions, entryIndex);
		skd_ir_reach(ir, &reachedFunctions, &reachedGlobals, ctx);
	}
	for (SKDLength i = 0; i < globalCount; i++) {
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
		input->length = declared->kind == SKD_TYPE_KIND_ARRAY ? (uint32_t)skd_type_length(declared) : 1;
		input->dimensions = type->as.image.dimensions;
		input->layered = type->as.image.layered;
		input->multisampled = type->as.image.multisampled;
	}
	skd_bitset_fini(&reachedGlobals);
	skd_bitset_fini(&reachedFunctions);
	return inputs;
}

/* Generate */

/* Context of the generate calls of a thread */
#ifdef _WIN32
static __declspec(thread) Work* thread_work;

static void thread_work_free(void) {
	work_destroy(thread_work);
	thread_work = NULL;
}

/* DllMain frees the work when its thread ends */
static void thread_work_create(void) {
	thread_work = work_create();
}
#else
static _Thread_local Work* thread_work;
static pthread_key_t       thread_key;
static pthread_once_t      thread_key_once = PTHREAD_ONCE_INIT;

static void thread_work_exit(void* work) {
	work_destroy((Work*)work);
	thread_work = NULL;
}

static void thread_key_create(void) {
	pthread_key_create(&thread_key, thread_work_exit);
}

static void thread_work_free(void) {
	work_destroy(thread_work);
	thread_work = NULL;
	pthread_setspecific(thread_key, NULL);
}

/* The key destructor frees the work when its thread ends */
static void thread_work_create(void) {
	pthread_once(&thread_key_once, thread_key_create);
	thread_work = work_create();
	pthread_setspecific(thread_key, thread_work);
}
#endif

int skd_shim_generate(const skd_shim_module* module, const char* entry,
	const char* const* featureNames, const char* const* featureValues, int featureCount, uint32_t glOptions,
	uint32_t** spirvOut, size_t* wordCountOut, skd_shim_input** inputsOut, int* inputCountOut,
	char** errorOut)
{
	*spirvOut = NULL;
	*wordCountOut = 0;
	*inputsOut = NULL;
	*inputCountOut = 0;
	*errorOut = NULL;
	if (!thread_work) {
		thread_work_create();
	}
	Work* const work = thread_work;
	if (!work) {
		*errorOut = copy_string("out of memory\n");
		return 1;
	}
	work->diagLength = 0;
	if (work->diag) {
		work->diag[0] = 0;
	}
	SKDContext* const ctx = &work->context;
	FeatureFields* const fields = (FeatureFields*)calloc(1, sizeof(FeatureFields));
	SKDIRModule clone;
	SKDBufferStream code;
	SKDString bytes;
	SKDStatus status = SKD_STATUS_OK;
	work->file = shim_string(module->fileName);
	for (int i = 0; i < featureCount && status == SKD_STATUS_OK; i++) {
		const SKDString name = shim_string(featureNames[i]);
		if (fields->count == SHIM_MAX_FIELDS) {
			skd_report(ctx, skd_diagnostic_bare(SKD_STATUS_INVALID), "too many features");
			status = SKD_STATUS_INVALID;
			break;
		}
		const SKDLength dot = skd_string_index(name, '.');
		FeatureField* const field = &fields->items[fields->count];
		field->feature = skd_string_slice(name, 0, dot);
		field->field = skd_string_drop(name, dot + 1);
		field->value = shim_string(featureValues[i]);
		if (dot == 0 || skd_string_length(field->field) == 0 || skd_string_length(field->value) == 0) {
			skd_report(ctx, skd_diagnostic_bare(SKD_STATUS_INVALID), "bad feature '{}'", name);
			status = SKD_STATUS_INVALID;
		}
		fields->count++;
	}
	skd_ir_module_init(&clone, ctx);
	if (status == SKD_STATUS_OK) {
		status = skd_ir_module_clone(&clone, module->active, ctx);
	}
	if (status == SKD_STATUS_OK && fields->count != 0) {
		status = features_instantiate(ctx, &clone, fields);
	}
	skd_buffer_stream_init(&code, SKD_NULLPTR, &work->allocator);
	skd_shim_input* inputs = NULL;
	int inputCount = 0;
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
		/* Read the inputs after generation so only the textures reachable from the entry are listed */
		inputs = inputs_build(&clone, ctx, &work->allocator, entry, &inputCount);
		status = skd_buffer_stream_result(&code, &bytes);
	}
	if (status == SKD_STATUS_OK) {
		const size_t size = skd_string_length(bytes);
		uint32_t* const words = (uint32_t*)malloc(size ? size : 4);
		memcpy(words, skd_slice_data(bytes), size);
		*spirvOut = words;
		*wordCountOut = size / 4;
		*inputsOut = inputs;
		*inputCountOut = inputCount;
		inputs = NULL;
	} else {
		*errorOut = error_text(work, status);
	}
	free(inputs);
	skd_buffer_stream_fini(&code);
	skd_ir_module_fini(&clone);
	free(fields);
	if (status != SKD_STATUS_OK) {
		/* A failed run can leave scratch arenas acquired, so the next call starts a fresh context */
		thread_work_free();
	}
	return status == SKD_STATUS_OK ? 0 : 1;
}

void skd_shim_reflect(const skd_shim_module* module, const skd_shim_global** globals, int* globalCount,
	const skd_shim_member** members, int* memberCount)
{
	*globals = module->globals;
	*globalCount = module->globalCount;
	*members = module->members;
	*memberCount = module->memberCount;
}

void skd_shim_entries(const skd_shim_module* module, const skd_shim_entry** entries, int* entryCount) {
	*entries = module->entries;
	*entryCount = module->entryCount;
}

void skd_shim_features(const skd_shim_module* module, const skd_shim_feature_field** fields, int* fieldCount) {
	*fields = module->features;
	*fieldCount = module->featureCount;
}

void skd_shim_dependencies(const skd_shim_module* module, const char* const** paths, int* count) {
	*paths = (const char* const*)module->paths;
	*count = module->pathCount;
}

void skd_shim_free(void* pointer) {
	free(pointer);
}

#ifdef _WIN32
BOOL WINAPI DllMain(HINSTANCE instance, DWORD reason, LPVOID reserved) {
	(void)instance;
	switch (reason) {
	case DLL_PROCESS_ATTACH:
		InitializeCriticalSection(&cache_lock);
		break;
	case DLL_THREAD_DETACH:
		thread_work_free();
		break;
	case DLL_PROCESS_DETACH:
		if (!reserved) {
			thread_work_free();
			DeleteCriticalSection(&cache_lock);
		}
		break;
	}
	return TRUE;
}
#endif
