// The engine calls that xLua and its suite make, for il2cpp_linux.py: a program without the engine has no
// icalls. Unity 2021.3 returns strings, Unity 6 fills a span (get_x_Injected).
#define _GNU_SOURCE
#include <dlfcn.h>
#include <stdlib.h>
#include <string.h>

typedef struct { void *begin; int length; } Span;

static void *(*string_new)(const char *);
static void (*add)(const char *, void *);
static char *streaming, *data;

static void span(const char *s, Span *out)
{
    size_t n = strlen(s);
    unsigned short *chars = malloc((n + 1) * 2);
    for (size_t i = 0; i <= n; i++) chars[i] = (unsigned char)s[i];
    out->begin = chars;
    out->length = (int)n;
}

static void *streaming_string(void) { return string_new(streaming); }
static void *data_string(void) { return string_new(data); }
static void streaming_span(Span *out) { span(streaming, out); }
static void data_span(Span *out) { span(data, out); }
static int linux_player(void) { return 13; }
static unsigned char yes(void) { return 1; }
static unsigned char no(void) { return 0; }
// The pointer to the native object is the first field of UnityEngine.Object, after the object header.
static int native_offset(void) { return 8; }
static void create(void **self, void *name) { self[2] = name; }
static void create_span(void **self, Span *name)
{
    char *s = calloc(1, (size_t)name->length + 1);
    for (int i = 0; i < name->length; i++) s[i] = (char)((unsigned short *)name->begin)[i];
    self[2] = s;
}
static void *name(void **self) { return self[2]; }
static void name_span(const char *native, Span *out) { span(native, out); }
static void *nothing(void) { return NULL; }

void xlua_host_register(const char *streaming_assets, const char *data_path)
{
    *(void **)&string_new = dlsym(RTLD_DEFAULT, "il2cpp_string_new");
    *(void **)&add = dlsym(RTLD_DEFAULT, "il2cpp_add_internal_call");
    if (!string_new || !add) abort();
    streaming = strdup(streaming_assets);
    data = strdup(data_path);
    add("UnityEngine.Application::get_streamingAssetsPath()", streaming_string);
    add("UnityEngine.Application::get_persistentDataPath()", data_string);
    add("UnityEngine.Application::get_dataPath()", data_string);
    add("UnityEngine.Application::get_streamingAssetsPath_Injected(UnityEngine.Bindings.ManagedSpanWrapper&)", streaming_span);
    add("UnityEngine.Application::get_persistentDataPath_Injected(UnityEngine.Bindings.ManagedSpanWrapper&)", data_span);
    add("UnityEngine.Application::get_dataPath_Injected(UnityEngine.Bindings.ManagedSpanWrapper&)", data_span);
    add("UnityEngine.Bindings.BindingsAllocator::Free(System.Void*)", free);
    add("UnityEngine.Object::GetOffsetOfInstanceIDInCPlusPlusObject()", native_offset);
    add("UnityEngine.GameObject::Internal_CreateGameObject(UnityEngine.GameObject,System.String)", create);
    add("UnityEngine.GameObject::Internal_CreateGameObject_Injected(UnityEngine.GameObject,UnityEngine.Bindings.ManagedSpanWrapper&)", create_span);
    add("UnityEngine.MonoBehaviour::ConstructorCheck(UnityEngine.MonoBehaviour)", nothing);
    add("UnityEngine.Object::GetName(UnityEngine.Object)", name);
    add("UnityEngine.Object::GetName_Injected(System.IntPtr,UnityEngine.Bindings.ManagedSpanWrapper&)", name_span);
    add("UnityEngine.Application::get_platform()", linux_player);
    add("UnityEngine.Application::get_isPlaying()", yes);
    add("UnityEngine.Debug::get_isDebugBuild()", no);
    add("UnityEngine.Resources::Load(System.String,System.Type)", nothing);
    add("UnityEngine.ResourcesAPIInternal::Load(System.String,System.Type)", nothing);
    add("UnityEngine.ResourcesAPIInternal::Load_Injected(UnityEngine.Bindings.ManagedSpanWrapper&,System.Type)", nothing);
}
