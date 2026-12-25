/* A trial, not the library's code: pools for Lua's blocks of up to 128 bytes. One pool belongs
 * to one state, which one thread uses at a time, so there is no lock. Larger blocks go to
 * malloc. ../2026-12-25-small-blocks.md has the numbers. */
#define _GNU_SOURCE
#include <stdint.h>
#include <stdlib.h>
#include <string.h>
#include <sys/mman.h>

#define SMALL 128
#define CLASSES (SMALL / 16 + 1)
#define CLASS_OF(n) (((n) + 15) >> 4) /* 16 bytes apart, the alignment that malloc gives */

typedef struct block {
	struct block *next;
} block;

/* "simple": a list of free blocks for each class; what it took stays until the process ends. */
typedef struct {
	block *free[CLASSES];
	char *fresh, *end;
} simple;

static void *simple_get(simple *s, size_t n) {
	const size_t c = CLASS_OF(n), size = c << 4;
	block *b = s->free[c];
	if (b != NULL) {
		s->free[c] = b->next;
		return b;
	}
	if ((size_t)(s->end - s->fresh) < size) {
		char *chunk = (char *)malloc(65536);
		if (chunk == NULL) {
			return NULL;
		}
		s->fresh = chunk;
		s->end = chunk + 65536;
	}
	b = (block *)(void *)s->fresh;
	s->fresh += size;
	return b;
}

static void simple_put(simple *s, void *p, size_t n) {
	block *b = (block *)p;
	b->next = s->free[CLASS_OF(n)];
	s->free[CLASS_OF(n)] = b;
}

/* "arena": pages of 16 KB from chunks of 1 MB. A page has blocks of one class, their free list
 * and their count, found from a block by its address. An empty page waits and then serves any
 * class. Each collection empties pages that Lua fills again, so as many may wait as are in
 * use; beyond that their memory goes back to the system while the addresses stay. */
#define PAGE 16384
#define CHUNK (1 << 20)
#define HEADER 64
#define WAITING 16 /* and one for each page in use */

typedef struct page {
	struct page *next, *prev; /* the pages of the class with room */
	block *free;
	uint32_t live, capacity, fresh, size;
	int class_;
} page;

typedef struct {
	page *room[CLASSES];
	page **waiting; /* empty, with their memory */
	void **idle; /* without */
	size_t waitings, idles, used, chunks;
} arena;

static void add_room(arena *s, page *p) {
	p->prev = NULL;
	p->next = s->room[p->class_];
	if (p->next != NULL) {
		p->next->prev = p;
	}
	s->room[p->class_] = p;
}

static void remove_room(arena *s, page *p) {
	if (p->prev != NULL) {
		p->prev->next = p->next;
	} else {
		s->room[p->class_] = p->next;
	}
	if (p->next != NULL) {
		p->next->prev = p->prev;
	}
}

static __attribute__((noinline)) page *new_page(arena *s, int c) {
	page *p;
	if (s->waitings > 0) {
		p = s->waiting[--s->waitings];
	} else {
		if (s->idles == 0) {
			char *chunk = (char *)mmap(NULL, CHUNK, PROT_READ | PROT_WRITE, MAP_PRIVATE | MAP_ANONYMOUS, -1, 0), *at;
			const size_t bytes = (s->chunks + 1) * (CHUNK / PAGE) * sizeof(void *);
			void **idle;
			page **waiting;
			if (chunk == MAP_FAILED) {
				return NULL;
			}
			idle = (void **)realloc(s->idle, bytes);
			if (idle != NULL) {
				s->idle = idle;
			}
			waiting = (page **)realloc(s->waiting, bytes);
			if (waiting != NULL) {
				s->waiting = waiting;
			}
			if (idle == NULL || waiting == NULL) {
				munmap(chunk, CHUNK);
				return NULL;
			}
			s->chunks++;
			for (at = (char *)(((uintptr_t)chunk + PAGE - 1) & ~(uintptr_t)(PAGE - 1)); at + PAGE <= chunk + CHUNK; at += PAGE) {
				s->idle[s->idles++] = at;
			}
		}
		p = (page *)s->idle[--s->idles];
	}
	s->used++;
	p->free = NULL;
	p->live = p->fresh = 0;
	p->class_ = c;
	p->size = (uint32_t)c << 4;
	p->capacity = (PAGE - HEADER) / p->size;
	add_room(s, p);
	return p;
}

static void *arena_get(arena *s, size_t n) {
	const int c = (int)CLASS_OF(n);
	page *p = s->room[c];
	block *b;
	if (p == NULL && (p = new_page(s, c)) == NULL) {
		return NULL;
	}
	b = p->free;
	if (b != NULL) {
		p->free = b->next;
	} else {
		b = (block *)(void *)((char *)p + HEADER + p->size * p->fresh++);
	}
	if (++p->live == p->capacity) {
		remove_room(s, p);
	}
	return b;
}

static __attribute__((noinline)) void empty_page(arena *s, page *p) {
	int i;
	if (s->room[p->class_] == p && p->next == NULL) {
		return; /* the only one with room: the next block needs it */
	}
	remove_room(s, p);
	s->used--;
	s->waiting[s->waitings++] = p;
	for (i = 0; i < 4 && s->waitings > WAITING + s->used; i++) {
		p = s->waiting[--s->waitings];
		madvise(p, PAGE, MADV_DONTNEED);
		s->idle[s->idles++] = p;
	}
}

static void arena_put(arena *s, void *q) {
	page *p = (page *)((uintptr_t)q & ~(uintptr_t)(PAGE - 1));
	((block *)q)->next = p->free;
	p->free = (block *)q;
	if (p->live-- == p->capacity) {
		add_room(s, p);
	}
	if (p->live == 0) {
		empty_page(s, p);
	}
}

#define ALLOCATOR(name, type, get, put) \
static void *name(void *ud, void *ptr, size_t osize, size_t nsize) { \
	type *s = (type *)ud; \
	void *q; \
	if (ptr == NULL) { \
		return nsize == 0 ? NULL : nsize <= SMALL ? get(s, nsize) : malloc(nsize); \
	} \
	if (nsize != 0) { \
		if (osize > SMALL && nsize > SMALL) { \
			return realloc(ptr, nsize); \
		} \
		if (osize <= SMALL && nsize <= SMALL && CLASS_OF(osize) == CLASS_OF(nsize)) { \
			return ptr; \
		} \
		q = nsize <= SMALL ? get(s, nsize) : malloc(nsize); \
		if (q == NULL) { \
			return NULL; \
		} \
		memcpy(q, ptr, osize < nsize ? osize : nsize); \
	} else { \
		q = NULL; \
	} \
	if (osize <= SMALL) { \
		put; \
	} else { \
		free(ptr); \
	} \
	return q; \
}
ALLOCATOR(simple_alloc, simple, simple_get, simple_put(s, ptr, osize))
ALLOCATOR(arena_alloc, arena, arena_get, arena_put(s, ptr))

static void *malloc_alloc(void *ud, void *ptr, size_t osize, size_t nsize) {
	(void)ud;
	(void)osize;
	if (nsize == 0) {
		free(ptr);
		return NULL;
	}
	return realloc(ptr, nsize);
}
