// Looks for a missing write barrier in a program with Unity's incremental collector (il2cpp_linux.py --gc-check).
//
// The linker sends the barrier and the allocations of libil2cpp through the functions here (--wrap). The collector starts
// and moves on at random allocations, in steps of about ten pages, so that the program always writes to a heap
// that is marked in part. At the end of each mark phase, with all threads stopped, every marked object is searched:
//
// 1. What it refers to must be marked too. If not, the collector would free an object that is in use.
// 2. Each reference in it must be one that a barrier has seen in this place. Every store with a barrier is noted in a
//    shadow of the heap. This finds a missing barrier also where another one marked the same page, or where the
//    collector was not marking. It needs IL2CPP_ENABLE_STRICT_WRITE_BARRIERS, or a copy of a struct has one barrier.
//
// Environment: GC_SEED (default 1), GC_PERIOD (default 200): one of so many allocations moves the collector;
// GC_EVERY (default 1): search at the end of every so manieth cycle; GC_DROP=N: leave out one of N barriers, which has to be
// noticed; GC_SLOTS=0: only the first search. The program ends with exit code 97 when something was found,
// and when it has not searched at all.
#include "il2cpp-config.h"
#include "il2cpp-object-internals.h"
#include "il2cpp-class-internals.h"
#include <gc.h>
#include <gc_mark.h>
#include <atomic>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <ctime>
#include <mutex>
#include <sys/mman.h>
#include <sys/uio.h>
#include <unistd.h>

#ifndef MAP_FIXED_NOREPLACE
#define MAP_FIXED_NOREPLACE 0x100000
#endif

typedef uintptr_t Word;

static long Setting(const char* name, long standard)
{
    const char* text = getenv(name);
    return text ? atol(text) : standard;
}

static const long s_Period = Setting("GC_PERIOD", 200), s_Every = Setting("GC_EVERY", 1), s_Drop = Setting("GC_DROP", 0);
static const bool s_Slots = Setting("GC_SLOTS", 1) != 0;
static std::atomic<bool> s_Ready, s_Marking, s_HasCandidates;
static std::atomic<long> s_Barriers, s_BarriersInMark, s_Dropped, s_Steps;
static long s_Cycles, s_Split, s_Searches, s_Objects, s_References, s_Unmarked, s_NoBarrier;
static bool s_WasSplit, s_Search;
static const int kUncollectable = 2; // of the collector's UNCOLLECTABLE
static int s_TypedKind = -1, s_VectorKind = -1;

// The shadow: one word per word of the heap, at the same address with one bit changed.
static const Word kShadowBit = (Word)1 << 45, kChunk = (Word)1 << 26;
static std::atomic<uint8_t> s_Mapped[1 << 21];

static Word* Shadow(Word address)
{
    std::atomic<uint8_t>& mapped = s_Mapped[(address >> 26) & ((1 << 21) - 1)];

    if (!mapped.load(std::memory_order_acquire))
    {
        static std::mutex lock;
        std::lock_guard<std::mutex> guard(lock);

        if (!mapped.load(std::memory_order_relaxed))
        {
            void* wanted = (void*)((address & ~(kChunk - 1)) ^ kShadowBit);

            if (mmap(wanted, kChunk, PROT_READ | PROT_WRITE, MAP_PRIVATE | MAP_ANONYMOUS | MAP_NORESERVE | MAP_FIXED_NOREPLACE, -1, 0) != wanted)
            {
                perror("GC_CHECK: no place for the shadow of the heap");
                _exit(98);
            }

            mapped.store(1, std::memory_order_release);
        }
    }

    return (Word*)(address ^ kShadowBit);
}

// What was found, by the place in the class. With the threads stopped nothing here may allocate or take a lock.
struct Finding { const char* what; const Il2CppClass* holder; const Il2CppClass* target; size_t offset; long count; char text[300]; };
static Finding s_Findings[1000];
static int s_FindingCount;

// Whether it is a class: the first word of memory of the runtime can be any number, so the kernel reads there.
static bool IsClass(const Il2CppClass* klass)
{
    static const Il2CppClass* known[1 << 16]; // only used with all threads stopped
    const Il2CppClass*& last = known[((Word)klass >> 4) & 0xFFFF];

    if (last == klass)
        return true;

    Il2CppClass* self = NULL;
    iovec to = { &self, sizeof(self) }, from = { (void*)&klass->klass, sizeof(self) };

    if (process_vm_readv(getpid(), &to, 1, &from, 1, 0) != sizeof(self) || self != klass)
        return false;

    last = klass;
    return true;
}

// NULL for memory of the runtime, and for a freed object, which has the address of the next one in front.
static const Il2CppClass* ClassOf(void* object)
{
    size_t size;
    int kind = GC_get_kind_and_size(object, &size);
    const Il2CppClass* klass = ((Il2CppObject*)object)->klass;

    if (kind == kUncollectable || !klass || GC_base((void*)klass))
        return NULL;

    return IsClass(klass) ? klass : NULL;
}

static void Report(const char* what, const Il2CppClass* holder, size_t offset, const Il2CppClass* target)
{
    for (int i = 0; i < s_FindingCount; i++)
    {
        Finding& f = s_Findings[i];

        if (f.what == what && f.holder == holder && f.target == target && f.offset == offset)
        {
            f.count++;
            return;
        }
    }

    if (s_FindingCount == 1000)
        return;

    // The text now: the runtime frees its classes before the program ends.
    const char* field = "";

    for (const Il2CppClass* k = holder; k && !*field; k = k->parent)
    {
        const Il2CppClass* owner = k->element_class != k ? k->element_class : k;

        if (owner != k && !owner->byval_arg.valuetype)
            break; // an array of references: the place is the element

        // 0x10: static
        for (int j = 0; owner->fields && j < owner->field_count; j++)
            if (!(owner->fields[j].type->attrs & 0x10) && owner->fields[j].offset == (int)(offset + (owner != k ? sizeof(Il2CppObject) : 0)))
                field = owner->fields[j].name;
    }

    Finding& f = s_Findings[s_FindingCount++];
    f = Finding();
    f.what = what; f.holder = holder; f.target = target; f.offset = offset; f.count = 1;
    snprintf(f.text, sizeof(f.text), "%s: %s%s%s at %zu %s -> %s%s%s\n", what,
        holder ? holder->namespaze : "", holder ? "." : "", holder ? holder->name : "memory of the runtime", offset, field,
        target ? target->namespaze : "", target ? "." : "", target ? target->name : "?");
    if (write(2, "GC_CHECK ", 9) < 0 || write(2, f.text, strlen(f.text)) < 0) return;
}

// A thread can be stopped between a store and its barrier. So look again when it had the time to go on.
struct Candidate { Word* slot; Word value; const Il2CppClass* holder; const Il2CppClass* target; size_t offset; };
static Candidate s_Candidates[100000];
static int s_CandidateCount;

static void CheckSlot(void* object, const Il2CppClass* holder, Word* slot, size_t offset, bool managed)
{
    Word value = *slot;
    void* target = value ? GC_base((void*)value) : NULL;

    if (!target || target == object)
        return;

    s_References++;

    if (!GC_is_marked(target))
    {
        s_Unmarked++;
        Report("NOT MARKED", holder, offset, ClassOf(target));
    }

    size_t size;

    if (managed && s_Slots && GC_get_kind_and_size(target, &size) != kUncollectable && // what is never freed needs no barrier
         *Shadow((Word)slot) != value && s_CandidateCount < 100000)
    {
        Candidate c = { slot, value, holder, ClassOf(target), offset };
        s_Candidates[s_CandidateCount++] = c;
    }
}

static bool IsLink(void* cell, int kind)
{
    size_t size;
    void* next = *(void**)cell;
    return next && GC_base(next) == next && GC_get_kind_and_size(next, &size) == kind;
}

static void GC_CALLBACK SearchObject(void* object, size_t bytes, void*)
{
    size_t size;
    int kind = GC_get_kind_and_size(object, &size);
    Word* words = (Word*)object;
    size_t count = bytes / sizeof(Word);

    if (kind == 0)
        return; // no references

    // An object that was not marked once is dead, also when an old address on the stack marks it again before its
    // memory is used: what it refers to can be gone. The shadow of its first word has the last cycle in which it lived.
    if (kind != kUncollectable)
    {
        // Another thread is just making it: the collector clears the rest of a large block after it let go of its lock.
        if (!*(Word*)object)
            return;

        // An address there is what a barrier noted in a larger object at this place, and this is a block that the collector
        // made for itself, past Fresh: see SearchWeakTable.
        Word lived = *Shadow((Word)object);

        if (lived + 1 < (Word)s_Cycles || lived > (Word)s_Cycles)
            return;

        *Shadow((Word)object) = s_Cycles;
    }

    if (!s_Search)
        return;

    s_Objects++;

    const Il2CppClass* klass = ClassOf(object);

    if (!klass)
    {
        // A cell on a free list can be marked, because an old address on the stack points to it. Its first word is the
        // address of the next one, which nobody has to keep.
        for (size_t i = IsLink(object, kind) ? 1 : 0; i < count; i++)
            CheckSlot(object, NULL, words + i, i * sizeof(Word), kind == kUncollectable);
        return;
    }

    if (kind == s_VectorKind)
    {
        const Il2CppArraySize* array = (const Il2CppArraySize*)object;
        Word descriptor = (Word)klass->element_class->gc_desc;
        size_t width = klass->element_size / sizeof(Word);
        Word* element = (Word*)array->vector;

        // The descriptor of a struct is that of the boxed one: two words more in front.
        for (size_t i = 0; i < array->max_length; i++, element += width)
            for (size_t w = 0; w < width; w++)
                if ((descriptor >> (61 - w)) & 1)
                    CheckSlot(object, klass, element + w, w * sizeof(Word), true);
        return;
    }

    Word descriptor = (Word)klass->gc_desc;
    bool bitmap = kind == s_TypedKind && (descriptor & 3) == 1; // else, as an array of references, all of it

    for (size_t i = 2; i < count; i++)
        if (!bitmap || (i < 62 && ((descriptor >> (63 - i)) & 1)))
            CheckSlot(object, klass, words + i, klass->element_class != klass && !bitmap ? 0 : i * sizeof(Word), true);
}

// The tables of all weak references, in finalize.c. The one in use has to be marked with all its entries. SearchObject leaves
// them out: a larger table replaces a full one, and an address on the stack can keep the old one, which refers to entries
// that the collector has given up (GC_clear_mark_bit when the object died).
struct WeakEntry { Word link; WeakEntry* next; Word object; };
struct WeakTable { WeakEntry** head; intptr_t logSize; Word entries; };
extern "C" WeakTable GC_dl_hashtbl, GC_ll_hashtbl;
static long s_WeakEntries;

static void SearchWeakTable(const WeakTable& table)
{
    static bool broken; // the next collection reuses what was not marked, so the chains lead anywhere

    for (size_t i = 0; table.head && !broken && i < (size_t)1 << table.logSize; i++)
    {
        broken = !GC_is_marked(table.head);

        for (WeakEntry* entry = table.head[i]; entry && !broken; entry = entry->next, s_WeakEntries++)
            broken = !GC_is_marked(entry);

        if (broken)
        {
            s_Unmarked++;
            Report("NOT MARKED, though the collector's table of weak references has it", NULL, 0, NULL);
        }
    }
}

static long Now()
{
    timespec t;
    clock_gettime(CLOCK_MONOTONIC, &t);
    return t.tv_sec * 1000000L + t.tv_nsec / 1000;
}

static std::atomic<long> s_NextStart;
static GC_on_collection_event_proc s_Next;

static void OnEvent(GC_EventType type)
{
    if (s_Next)
        s_Next(type);

    if (type == GC_EVENT_MARK_START)
        s_Marking = true;
    else if (type == GC_EVENT_PRE_START_WORLD && s_Marking)
        s_WasSplit = true;
    else if (type == GC_EVENT_MARK_END)
    {
        s_Marking = false;
        s_Cycles++;
        s_Split += s_WasSplit;
        s_WasSplit = false;

        s_Search = s_Cycles % s_Every == 0;
        s_Searches += s_Search;
        long start = Now();
        GC_enumerate_reachable_objects_inner(SearchObject, NULL);

        if (s_Search)
        {
            SearchWeakTable(GC_dl_hashtbl);
            SearchWeakTable(GC_ll_hashtbl);
        }

        s_NextStart = Now() + 3 * (Now() - start); // or a large heap takes hours
        s_HasCandidates = s_CandidateCount > 0;
    }
}

static void Finish()
{
    // No search shows nothing: the program was too short, or GC_EVERY is larger than its number of cycles.
    bool failed = s_Unmarked + s_NoBarrier != 0 || s_Searches == 0;
    fprintf(stderr, "GC_CHECK %s: %ld cycles, %ld of them split, %ld steps; %ld barriers, %ld of them while marking, %ld left out; "
        "%ld searches of %ld objects, %ld references and %ld weak ones: %ld not marked, %ld without a barrier\n",
        failed ? "FAIL" : "PASS", s_Cycles, s_Split, s_Steps.load(), s_Barriers.load(), s_BarriersInMark.load(),
        s_Dropped.load(), s_Searches, s_Objects, s_References, s_WeakEntries, s_Unmarked, s_NoBarrier);

    for (int i = 0; i < s_FindingCount; i++)
        fprintf(stderr, "GC_CHECK %8ld times %s", s_Findings[i].count, s_Findings[i].text);

    fflush(NULL);

    if (failed)
        _exit(97);
}

static void Move()
{
    if (!s_Ready)
        return;

    if (s_HasCandidates.load(std::memory_order_relaxed))
    {
        static std::mutex lock;

        if (lock.try_lock())
        {
            for (int i = 0, wait = 0; i < s_CandidateCount; i++)
            {
                Candidate& c = s_Candidates[i];

                for (; wait < 50 && *(volatile Word*)c.slot == c.value && *(volatile Word*)Shadow((Word)c.slot) != c.value; wait++)
                    usleep(1000);

                if (*(volatile Word*)c.slot == c.value && *(volatile Word*)Shadow((Word)c.slot) != c.value)
                {
                    s_NoBarrier++;
                    *Shadow((Word)c.slot) = c.value; // once is enough
                    Report("NO BARRIER", c.holder, c.offset, c.target);
                }
            }

            s_CandidateCount = 0;
            s_HasCandidates = false;
            lock.unlock();
        }
    }

    static std::atomic<long> threads;
    static thread_local Word random = (Word)(Setting("GC_SEED", 1) * 1000 + ++threads) * 0x9E3779B97F4A7C15u;
    random ^= random << 13;
    random ^= random >> 7;
    random ^= random << 17;

    if (random % s_Period == 0 && !s_HasCandidates)
    {
        s_Steps++;

        if (s_Marking)
            GC_collect_a_little();
        else if ((random >> 32) % 4 == 0 && Now() > s_NextStart)
            GC_start_incremental_collection();
    }
}

static void* Fresh(void* object, size_t size)
{
    // The object can lie in several chunks of the shadow.
    for (Word at = (Word)object, end = at + size; object && at < end;)
    {
        Word next = (at | (kChunk - 1)) + 1;
        memset(Shadow(at), 0, (next < end ? next : end) - at);
        at = next;
    }

    if (object)
        *Shadow((Word)object) = s_Cycles;

    return object;
}

extern "C"
{
    void __real_GC_end_stubborn_change(const void*);
    void* __real_GC_malloc(size_t);
    void* __real_GC_malloc_uncollectable(size_t);
    void* __real_GC_gcj_malloc(size_t, void*);
    void* __real_GC_gcj_vector_malloc(size_t, void*);
    void __real_GC_set_on_collection_event(GC_on_collection_event_proc);

    void __wrap_GC_end_stubborn_change(const void* place)
    {
        Word value = *(volatile Word*)place;
        long number = ++s_Barriers;

        if (s_Drop && value && number % s_Drop == 0 && s_Ready && GC_base((void*)place) && GC_base((void*)value))
        {
            s_Dropped++;
            return;
        }

        if (s_Marking.load(std::memory_order_relaxed))
            s_BarriersInMark++;

        // Another thread can store here at the same time. The last one to look notes what is there.
        std::atomic<Word>& slot = *(std::atomic<Word>*)place;

        while (s_Slots)
        {
            Word seen = slot;
            *(std::atomic<Word>*)Shadow((Word)place) = seen;

            if (slot == seen)
                break;
        }

        __real_GC_end_stubborn_change(place);
    }

    void* __wrap_GC_malloc(size_t size) { Move(); return Fresh(__real_GC_malloc(size), size); }
    void* __wrap_GC_malloc_uncollectable(size_t size) { return Fresh(__real_GC_malloc_uncollectable(size), size); }

    void* __wrap_GC_gcj_malloc(size_t size, void* klass)
    {
        Move();
        void* object = Fresh(__real_GC_gcj_malloc(size, klass), size);
        size_t whole;
        if (s_TypedKind < 0) s_TypedKind = GC_get_kind_and_size(object, &whole);
        return object;
    }

    void* __wrap_GC_gcj_vector_malloc(size_t size, void* klass)
    {
        Move();
        void* object = Fresh(__real_GC_gcj_vector_malloc(size, klass), size);
        size_t whole;
        if (s_VectorKind < 0) s_VectorKind = GC_get_kind_and_size(object, &whole);
        return object;
    }

    // libil2cpp calls it once, when it sets the collector up.
    void __wrap_GC_set_on_collection_event(GC_on_collection_event_proc next)
    {
        s_Next = next;
        GC_set_time_limit(0);
        __real_GC_set_on_collection_event(OnEvent);
        atexit(Finish);
        s_Ready = true;
    }
}
