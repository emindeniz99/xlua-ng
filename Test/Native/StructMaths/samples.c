/* Do the samples of xlua.c (maths_samples) notice a C# that fuses multiplications with additions? For
 * struct_maths_samples.py. C functions stand in for C#'s: first formulas.c as it was compiled, then a model in which each
 * product, and each set of products, is fused by itself. After its first use an operation is either in xlua.c (its
 * metatables are upvalues) or stays with the function. Arguments: "plain" or "fused", what formulas.c was compiled as, and
 * how many operations must differ from the plain ones then. */
#include <dlfcn.h>
#include <math.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "formulas.h"

typedef struct lua_State lua_State;
typedef int (*function)(lua_State *);
extern lua_State *luaL_newstate(void);
extern void lua_createtable(lua_State *, int, int), lua_pushcclosure(lua_State *, function, int), lua_rawset(lua_State *, int);
extern void lua_rawget(lua_State *, int), lua_pushlightuserdata(lua_State *, void *), lua_pushboolean(lua_State *, int);
extern void lua_pushnumber(lua_State *, double), lua_settop(lua_State *, int);
extern int lua_gettop(lua_State *), lua_type(lua_State *, int), luaL_ref(lua_State *, int);
extern const char *lua_pushstring(lua_State *, const char *), *lua_getupvalue(lua_State *, int, int);
extern int xlua_get_registry_index(void);
extern void *xlua_tag(void), *xlua_pushstruct(lua_State *, unsigned int, int), *xlua_tostructbuffer(lua_State *, int, int);
extern void xlua_pushinteger(lua_State *, int), xlua_rawseti(lua_State *, int, int64_t), xlua_rawgeti(lua_State *, int, int64_t), xlua_struct_maths(lua_State *, int, const char *);

static const struct { const char *name, *entry; int op, n, n_b, result, products; } ops[] = {
	{ "Vector2 Dot", "f o2;", DOT, 2, 2, 0, 2 }, { "Vector3 Dot", "f o3;", DOT, 3, 3, 0, 3 }, { "Vector4 Dot", "f o4;", DOT, 4, 4, 0, 4 },
	{ "Vector2 sqrMagnitude", "f q2;", SQUARE, 2, 0, 0, 2 }, { "Vector3 sqrMagnitude", "f q3;", SQUARE, 3, 0, 0, 3 }, { "Vector4 sqrMagnitude", "f q4;", SQUARE, 4, 0, 0, 4 },
	{ "Vector2 magnitude", "f l2;", LENGTH, 2, 0, 0, 2 }, { "Vector3 magnitude", "f l3;", LENGTH, 3, 0, 0, 3 }, { "Vector4 magnitude", "f l4;", LENGTH, 4, 0, 0, 4 },
	{ "Vector2 Distance", "f i2;", DISTANCE, 2, 2, 0, 2 }, { "Vector3 Distance", "f i3;", DISTANCE, 3, 3, 0, 3 }, { "Vector4 Distance", "f i4;", DISTANCE, 4, 4, 0, 4 },
	{ "Vector2 ==", "f e2;", EQ, 2, 2, -1, 2 }, { "Vector3 ==", "f e3;", EQ, 3, 3, -1, 3 }, { "Vector4 ==", "f e4;", EQ, 4, 4, -1, 4 },
	{ "Quaternion ==", "f w4;", SAME, 4, 4, -1, 4 }, { "Vector3 Cross", "f x3;", CROSS, 3, 3, 3, 6 },
	{ "Quaternion * Quaternion", "f t4;", TURN_Q, 4, 4, 4, 16 }, { "Quaternion * Vector3", "f t4;", TURN_V, 4, 3, 3, 27 },
};
enum { OPS = sizeof(ops) / sizeof(ops[0]) };

/* The model: bit k of fused_set is the k-th product, which then rounds only with its addition. */
static uint64_t fused_set;
static int product;

static float two(float a, float b, float c, float d, float sign) {
	const int first = (int)(fused_set >> product) & 1, second = (int)(fused_set >> (product + 1)) & 1;
	float p = a * b, q = c * d;
	product += 2;
	return first ? fmaf(a, b, sign * q) : second ? fmaf(sign * c, d, p) : p + sign * q;
}

static float more(float sum, float a, float b, float sign) {
	const int fused = (int)(fused_set >> product++) & 1;
	float p = a * b;
	return fused ? fmaf(sign * a, b, sum) : sum + sign * p;
}

static float dot(const float *a, const float *b, int n) {
	float sum = two(a[0], b[0], a[1], b[1], 1);
	int i;
	for (i = 2; i < n; i++) sum = more(sum, a[i], b[i], 1);
	return sum;
}

static void model(int op, int n, const float *a, const float *b, float *out) {
	float d[4];
	int i;
	product = 0;
	switch (op) {
		case DOT: out[0] = dot(a, b, n); break;
		case SQUARE: out[0] = dot(a, a, n); break;
		case LENGTH: out[0] = (float)sqrt((double)dot(a, a, n)); break;
		case DISTANCE: case EQ:
			for (i = 0; i < n; i++) d[i] = a[i] - b[i];
			out[0] = dot(d, d, n);
			out[0] = op == EQ ? (float)(out[0] < 9.99999944E-11f) : (float)sqrt((double)out[0]);
			break;
		case SAME: out[0] = (float)(dot(a, b, 4) > 0.999999f); break;
		case CROSS:
			out[0] = two(a[1], b[2], a[2], b[1], -1);
			out[1] = two(a[2], b[0], a[0], b[2], -1);
			out[2] = two(a[0], b[1], a[1], b[0], -1);
			break;
		case TURN_Q:
			out[0] = more(more(two(a[3], b[0], a[0], b[3], 1), a[1], b[2], 1), a[2], b[1], -1);
			out[1] = more(more(two(a[3], b[1], a[1], b[3], 1), a[2], b[0], 1), a[0], b[2], -1);
			out[2] = more(more(two(a[3], b[2], a[2], b[3], 1), a[0], b[1], 1), a[1], b[0], -1);
			out[3] = more(more(two(a[3], b[3], a[0], b[0], -1), a[1], b[1], -1), a[2], b[2], -1);
			break;
		default: {
			float x = a[0] * 2.0f, y = a[1] * 2.0f, z = a[2] * 2.0f, m[3][3];
			m[0][0] = 1.0f - two(a[1], y, a[2], z, 1);
			m[0][1] = two(a[0], y, a[3], z, -1);
			m[0][2] = two(a[0], z, a[3], y, 1);
			m[1][0] = two(a[0], y, a[3], z, 1);
			m[1][1] = 1.0f - two(a[0], x, a[2], z, 1);
			m[1][2] = two(a[1], z, a[3], x, -1);
			m[2][0] = two(a[0], z, a[3], y, -1);
			m[2][1] = two(a[1], z, a[3], x, 1);
			m[2][2] = 1.0f - two(a[0], x, a[1], y, 1);
			for (i = 0; i < 3; i++) out[i] = dot(m[i], b, 3);
		}
	}
}

static int current, metas[5];
static void (*calculate)(int, int, const float *, const float *, float *);

static void push(lua_State *L, const float *values, int n) {
	memcpy((char *)xlua_pushstruct(L, (unsigned int)n * 4, metas[n]) + 8, values, (size_t)n * 4);
}

static int csharp(lua_State *L) {
	float a[4], b[4] = { 0, 0, 0, 0 }, out[4];
	memcpy(a, (char *)xlua_tostructbuffer(L, 1, metas[ops[current].n]) + 8, (size_t)ops[current].n * 4);
	if (ops[current].n_b != 0) memcpy(b, (char *)xlua_tostructbuffer(L, 2, metas[ops[current].n_b]) + 8, (size_t)ops[current].n_b * 4);
	calculate(ops[current].op, ops[current].n, a, b, out);
	if (ops[current].result > 0) push(L, out, ops[current].result);
	else if (ops[current].result == 0) lua_pushnumber(L, out[0]);
	else lua_pushboolean(L, out[0] != 0.0f);
	return 1;
}

/* Whether xlua.c takes the operation over from csharp. */
static int taken(lua_State *L, int (*pcallk)(lua_State *, int, int, int, intptr_t, void *), int (*pcall)(lua_State *, int, int, int)) {
	static const float ones[4] = { 1, 1, 1, 1 };
	const int args = ops[current].n_b != 0 ? 2 : 1;
	int result;
	lua_createtable(L, 0, 1);
	lua_pushstring(L, "f");
	lua_pushcclosure(L, csharp, 0);
	lua_rawset(L, 1);
	xlua_struct_maths(L, 1, ops[current].entry);
	lua_pushstring(L, "f");
	lua_rawget(L, 1);
	push(L, ones, ops[current].n);
	if (args == 2) push(L, ones, ops[current].n_b);
	if ((pcallk != NULL ? pcallk(L, args, 0, 0, 0, NULL) : pcall(L, args, 0, 0)) != 0) {
		printf("%s raises an error\n", ops[current].name);
		exit(1);
	}
	lua_pushstring(L, "f");
	lua_rawget(L, 1);
	result = lua_getupvalue(L, 2, ops[current].op == TURN_V ? 5 : 3) != NULL && lua_type(L, -1) == 5;
	lua_settop(L, 0);
	return result;
}

static uint64_t random_state = 88172645463325252u;

static uint64_t next(void) {
	random_state ^= random_state << 13; random_state ^= random_state >> 7; random_state ^= random_state << 17;
	return random_state;
}

/* Whether formulas.c, as it was compiled, differs from the plain model for any of many numbers. A compiler does not fuse
 * all it may: Clang multiplies a * b + c * d as a vector, and adds afterwards. */
static int differs(void) {
	const int op = ops[current].op, n = ops[current].n;
	int round, i;
	fused_set = 0;
	for (round = 0; round < 1000000; round++) {
		float a[4], b[4], plain[4] = { 0 }, compiled[4] = { 0 };
		double sum = 0, scale;
		for (i = 0; i < 4; i++) {
			a[i] = (float)((double)(next() >> 11) / 4503599627370496.0 - 1);
			b[i] = (float)((double)(next() >> 11) / 4503599627370496.0 - 1);
		}
		if (op == EQ || op == SAME) { /* close to where the answer changes */
			for (i = 0; i < n; i++) sum += op == EQ ? ((double)a[i] - b[i]) * ((double)a[i] - b[i]) : (double)a[i] * b[i];
			if (sum <= 0) continue;
			scale = sqrt((op == EQ ? 9.99999944e-11 : 0.999999) / sum);
			for (i = 0; i < 4; i++) {
				a[i] = (float)(a[i] * scale);
				b[i] = (float)(b[i] * scale);
			}
		}
		model(op, n, a, b, plain);
		formula(op, n, a, b, compiled);
		if (memcmp(plain, compiled, sizeof(plain)) != 0) return 1;
	}
	return 0;
}

int main(int argc, char **argv) {
	lua_State *L = luaL_newstate();
	int (*pcallk)(lua_State *, int, int, int, intptr_t, void *), (*pcall)(lua_State *, int, int, int);
	const int fused = argc > 1 && strcmp(argv[1], "fused") == 0;
	uint64_t sets = 0;
	int failed = 0, different = 0, n;
	*(void **)&pcallk = dlsym(RTLD_DEFAULT, "lua_pcallk");
	*(void **)&pcall = dlsym(RTLD_DEFAULT, "lua_pcall");
	for (n = 2; n <= 4; n++) {
		lua_createtable(L, 0, 0);
		lua_pushlightuserdata(L, xlua_tag());
		lua_pushboolean(L, 1);
		lua_rawset(L, 1);
		metas[n] = luaL_ref(L, xlua_get_registry_index());
		xlua_rawgeti(L, xlua_get_registry_index(), metas[n]);
		xlua_pushinteger(L, metas[n]); /* the type's id */
		xlua_rawseti(L, 1, 1);
		lua_settop(L, 0);
	}
	for (current = 0; current < OPS; current++) {
		const int differ = differs();
		different += differ;
		calculate = formula;
		if (taken(L, pcallk, pcall) == differ) {
			printf("FAILED %s: formulas.c %s, and xlua.c %s\n", ops[current].name, differ ? "calculates otherwise" : "gives the same", differ ? "takes it" : "refuses it");
			failed++;
		}
		if (fused) continue;
		calculate = model;
		fused_set = 0;
		if (!taken(L, pcallk, pcall)) {
			printf("FAILED %s: xlua.c refuses the model without a fused product\n", ops[current].name);
			failed++;
		}
		/* Every set of up to 16 products; of 27 each one, all, and 200000 sets. */
		const uint64_t all = ((uint64_t)1 << ops[current].products) - 1, tries = ops[current].products <= 16 ? all : 200000;
		uint64_t i, unseen = 0, example = 0;
		for (i = 1; i <= tries; i++) {
			if (ops[current].products <= 16) fused_set = i;
			else if (i <= (uint64_t)ops[current].products) fused_set = (uint64_t)1 << (i - 1);
			else {
				fused_set = i == tries ? all : next() & all;
				if (fused_set == 0) continue;
			}
			sets++;
			if (taken(L, pcallk, pcall)) {
				unseen++;
				example = fused_set;
			}
		}
		if (unseen != 0) {
			printf("FAILED %s: %llu sets of fused products pass the samples, such as 0x%llx\n", ops[current].name, (unsigned long long)unseen, (unsigned long long)example);
			failed++;
		}
	}
	if (fused) printf("%d operations, %d differ when compiled so, %d failed\n", OPS, different, failed);
	else printf("%d operations, %llu sets of fused products, %d failed\n", OPS, (unsigned long long)sets, failed);
	if (argc > 2 && different != atoi(argv[2])) {
		printf("FAILED: %s operations should differ\n", argv[2]);
		return 1;
	}
	return failed != 0;
}
