/* CMake XLUA_SMALL_BLOCKS, on for Android with Lua 5.4 and 5.5, elsewhere off: the blocks of up to 128 bytes that a
 * LuaEnv's Lua state asks for come from pages of the state's own, not from malloc
 * (docs/design/small-blocks.md; the numbers are in docs/research/2026-12-25-small-blocks.md).
 *
 * CMakeLists.txt compiles lauxlib.c with lua_newstate renamed to xlua_small_newstate, so
 * luaL_newstate comes here without a change in Lua's files. States made by
 * xlua_core_newstate (LuaScript, and LuaEnv with LuaOptions) keep their allocator with its
 * limits. LuaJIT has an allocator of its own, and Lua 5.3 relies on shrinking a block never
 * failing, which a pool cannot promise: a block that shrinks to 128 bytes moves into it.
 *
 * One thread uses a state at a time, so nothing here is locked. */
#if defined(__linux__) && !defined(_GNU_SOURCE)
#define _GNU_SOURCE /* MAP_ANONYMOUS, madvise */
#endif
#if defined(__APPLE__) && !defined(_DARWIN_C_SOURCE)
#define _DARWIN_C_SOURCE
#endif
#include <stdint.h>
#include <stdlib.h>
#include <string.h>

#include "lua.h"

#if LUA_VERSION_NUM >= 505
#define SEED_PARAMETER , unsigned int seed
#define SEED_ARGUMENT , seed
#else
#define SEED_PARAMETER
#define SEED_ARGUMENT
#endif

lua_State *xlua_small_newstate(lua_Alloc alloc, void *ud SEED_PARAMETER);

/* xlua.small_blocks() in Lua (xlua.c registers it): the bytes of the pages that the state's
 * pool holds, and the bytes of the blocks that live in them. Nothing for a state whose
 * allocator is another. */
int xlua_small_blocks_usage(lua_State *L);

/* The sanitizers see a use after free or an overrun only in blocks of malloc. */
#if defined(__SANITIZE_ADDRESS__) || defined(__SANITIZE_THREAD__) || defined(__SANITIZE_HWADDRESS__)
#define PLAIN_MALLOC
#elif defined(__has_feature)
#if __has_feature(address_sanitizer) || __has_feature(memory_sanitizer) || __has_feature(thread_sanitizer) || __has_feature(hwaddress_sanitizer)
#define PLAIN_MALLOC
#endif
#endif

#if defined(PLAIN_MALLOC)

lua_State *xlua_small_newstate(lua_Alloc alloc, void *ud SEED_PARAMETER) {
	return lua_newstate(alloc, ud SEED_ARGUMENT);
}

int xlua_small_blocks_usage(lua_State *L) {
	(void)L;
	return 0;
}

#else

#define SMALL 128
#define CLASS_OF(size) (((size) + 15) >> 4) /* 16 bytes apart: malloc's alignment on 64 bits */
#define CLASSES (SMALL / 16 + 1)
#define PAGE ((size_t)16384) /* what Android 15 and Apple's CPUs have, a multiple of the others */
#define CHUNK (sizeof(void *) == 8 ? (size_t)1 << 20 : (size_t)1 << 18)
#define HEADER 64
#define WAITING 16

/* Address space for a chunk, and the memory of its pages. */
#if defined(_WIN32)
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
static void *take_chunk(void) { return VirtualAlloc(NULL, CHUNK, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE); }
static void drop_chunk(void *chunk) { VirtualFree(chunk, 0, MEM_RELEASE); }
/* Tells the system that the content is not needed; the page stays usable. */
static void drop_memory(void *page) { VirtualAlloc(page, PAGE, MEM_RESET, PAGE_READWRITE); }
#else
#include <sys/mman.h>
#include <unistd.h>
#if !defined(MAP_ANONYMOUS)
#define MAP_ANONYMOUS MAP_ANON
#endif
static void *take_chunk(void) {
	void *chunk = mmap(NULL, CHUNK, PROT_READ | PROT_WRITE, MAP_PRIVATE | MAP_ANONYMOUS, -1, 0);
	return chunk == MAP_FAILED ? NULL : chunk;
}
static void drop_chunk(void *chunk) { munmap(chunk, CHUNK); }
static void drop_memory(void *page) {
	/* madvise rounds the length up to the system's pages. Linux on ARM64 can have pages of
	 * 64 KB, where it would clear the neighbours too: there the memory stays. */
	if (sysconf(_SC_PAGESIZE) > (long)PAGE) {
		return;
	}
#if defined(__APPLE__)
	madvise(page, PAGE, MADV_FREE); /* MADV_DONTNEED gives nothing back there */
#else
	madvise(page, PAGE, MADV_DONTNEED);
#endif
}
#endif

typedef struct block {
	struct block *next;
} block;

/* The head of a page: blocks of one class, found from a block by its address. */
typedef struct page {
	struct page *next, *prev; /* the pages of the class that have room */
	block *free;
	uint32_t live, capacity;
	uint32_t fresh; /* blocks from here on were never used */
	uint32_t size, class_;
} page;

_Static_assert(sizeof(page) <= HEADER, "the blocks begin after the head");

typedef struct {
	page *room[CLASSES];
	page **waiting; /* empty pages with their memory */
	page **idle;    /* and without */
	void **chunks;
	size_t waitings, idles, used, chunk_count;
	size_t large; /* the blocks of malloc; the state itself is one, and the last to go */
	int *gone;
} arena;

static void add_room(arena *a, page *p) {
	p->prev = NULL;
	p->next = a->room[p->class_];
	if (p->next != NULL) {
		p->next->prev = p;
	}
	a->room[p->class_] = p;
}

static void remove_room(arena *a, page *p) {
	if (p->prev != NULL) {
		p->prev->next = p->next;
	} else {
		a->room[p->class_] = p->next;
	}
	if (p->next != NULL) {
		p->next->prev = p->prev;
	}
}

static char *first_page(void *chunk) {
	return (char *)chunk + ((PAGE - ((uintptr_t)chunk & (PAGE - 1))) & (PAGE - 1));
}

/* Another chunk, its pages idle: 0 when there is no memory. */
static int add_chunk(arena *a) {
	const size_t pages = (a->chunk_count + 1) * (CHUNK / PAGE);
	void **chunks = (void **)realloc(a->chunks, (a->chunk_count + 1) * sizeof(void *));
	page **waiting, **idle;
	char *chunk, *at;
	if (chunks != NULL) {
		a->chunks = chunks;
	}
	waiting = (page **)realloc(a->waiting, pages * sizeof(page *));
	if (waiting != NULL) {
		a->waiting = waiting;
	}
	idle = (page **)realloc(a->idle, pages * sizeof(page *));
	if (idle != NULL) {
		a->idle = idle;
	}
	chunk = chunks != NULL && waiting != NULL && idle != NULL ? (char *)take_chunk() : NULL;
	if (chunk == NULL) {
		return 0;
	}
	a->chunks[a->chunk_count++] = chunk;
	for (at = first_page(chunk); at + PAGE <= chunk + CHUNK; at += PAGE) {
		a->idle[a->idles++] = (page *)(void *)at;
	}
	return 1;
}

static page *new_page(arena *a, uint32_t class_) {
	page *p;
	if (a->waitings > 0) {
		p = a->waiting[--a->waitings];
	} else if (a->idles > 0 || add_chunk(a)) {
		p = a->idle[--a->idles];
	} else {
		return NULL;
	}
	a->used++;
	p->free = NULL;
	p->live = p->fresh = 0;
	p->class_ = class_;
	p->size = class_ * 16;
	p->capacity = (uint32_t)(PAGE - HEADER) / p->size;
	add_room(a, p);
	return p;
}

static void *get_small(arena *a, size_t size) {
	const uint32_t class_ = (uint32_t)CLASS_OF(size);
	page *p = a->room[class_];
	block *b;
	if (p == NULL && (p = new_page(a, class_)) == NULL) {
		return NULL;
	}
	b = p->free;
	if (b != NULL) {
		p->free = b->next;
	} else {
		b = (block *)(void *)((char *)p + HEADER + (size_t)p->size * p->fresh++);
	}
	if (++p->live == p->capacity) {
		remove_room(a, p);
	}
	return b;
}

/* An empty page waits for any class. A collection empties pages that Lua fills again, so as
 * many wait as are in use; the memory of the others goes back to the system: of two at most,
 * since one page less in use and one more that waits is all that has changed. */
static void empty_page(arena *a, page *p) {
	if (a->room[p->class_] == p && p->next == NULL) {
		return; /* the only one of its class with room */
	}
	remove_room(a, p);
	a->used--;
	a->waiting[a->waitings++] = p;
	while (a->waitings > WAITING + a->used) {
		p = a->waiting[--a->waitings];
		drop_memory(p);
		a->idle[a->idles++] = p;
	}
}

static void put_small(arena *a, void *ptr) {
	page *p = (page *)(void *)((char *)ptr - ((uintptr_t)ptr & (PAGE - 1)));
	block *b = (block *)ptr;
	b->next = p->free;
	p->free = b;
	if (p->live-- == p->capacity) {
		add_room(a, p);
	}
	if (p->live == 0) {
		empty_page(a, p);
	}
}

static void close_arena(arena *a) {
	size_t i;
	for (i = 0; i < a->chunk_count; i++) {
		drop_chunk(a->chunks[i]);
	}
	free(a->chunks);
	free(a->waiting);
	free(a->idle);
	if (a->gone != NULL) {
		*a->gone = 1;
	}
	free(a);
}

static void free_block(arena *a, void *ptr, size_t size) {
	if (size <= SMALL) {
		put_small(a, ptr);
		return;
	}
	free(ptr);
	if (--a->large == 0) {
		close_arena(a);
	}
}

/* The lua_Alloc. osize is the block's size, which finds its place; without a block it is a
 * type. A block that changes sides is copied, also when it shrinks. */
static void *small_alloc(void *ud, void *ptr, size_t osize, size_t nsize) {
	arena *a = (arena *)ud;
	void *to;
	if (nsize == 0) {
		if (ptr != NULL) {
			free_block(a, ptr, osize);
		}
		return NULL;
	}
	if (ptr != NULL) {
		if (osize > SMALL && nsize > SMALL) {
			return realloc(ptr, nsize);
		}
		if (osize <= SMALL && CLASS_OF(osize) == CLASS_OF(nsize)) {
			return ptr;
		}
	}
	to = nsize <= SMALL ? get_small(a, nsize) : malloc(nsize);
	if (to == NULL) {
		return NULL;
	}
	if (nsize > SMALL) {
		a->large++;
	}
	if (ptr != NULL) {
		memcpy(to, ptr, osize < nsize ? osize : nsize);
		free_block(a, ptr, osize);
	}
	return to;
}

int xlua_small_blocks_usage(lua_State *L) {
	void *ud;
	const arena *a;
	size_t i, live = 0;
	if (lua_getallocf(L, &ud) != small_alloc) {
		return 0;
	}
	a = (const arena *)ud;
	for (i = 0; i < a->chunk_count; i++) {
		const char *at = first_page(a->chunks[i]);
		for (; at + PAGE <= (const char *)a->chunks[i] + CHUNK; at += PAGE) {
			const page *p = (const page *)(const void *)at;
			live += (size_t)p->live * p->size; /* 0 in a page that is not in use */
		}
	}
	lua_pushnumber(L, (lua_Number)((a->used + a->waitings) * PAGE));
	lua_pushnumber(L, (lua_Number)live);
	return 2;
}

lua_State *xlua_small_newstate(lua_Alloc alloc, void *ud SEED_PARAMETER) {
	arena *a = (arena *)calloc(1, sizeof(arena));
	lua_State *L;
	int gone = 0;
	(void)alloc;
	(void)ud;
	if (a == NULL) {
		return NULL;
	}
	a->gone = &gone;
	L = lua_newstate(small_alloc, a SEED_ARGUMENT);
	if (L != NULL) {
		a->gone = NULL;
	} else if (!gone) { /* no memory for the state itself */
		close_arena(a);
	}
	return L;
}

#endif
