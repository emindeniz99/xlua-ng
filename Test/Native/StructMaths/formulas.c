/* UnityEngine's formulas as its C# writes them, for samples.c. struct_maths_samples.py compiles this file with and without
 * fused multiplications and additions. */
#include <math.h>
#include "formulas.h"

static float dot2(const float *a, const float *b) { return a[0] * b[0] + a[1] * b[1]; }
static float dot3(const float *a, const float *b) { return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]; }
static float dot4(const float *a, const float *b) { return a[0] * b[0] + a[1] * b[1] + a[2] * b[2] + a[3] * b[3]; }
static float dot(const float *a, const float *b, int n) { return n == 2 ? dot2(a, b) : n == 3 ? dot3(a, b) : dot4(a, b); }

void formula(int op, int n, const float *a, const float *b, float *out) {
	float d[4];
	int i;
	switch (op) {
		case DOT: out[0] = dot(a, b, n); break;
		case SQUARE: out[0] = dot(a, a, n); break;
		case LENGTH: out[0] = (float)sqrt((double)dot(a, a, n)); break;
		case DISTANCE: case EQ:
			for (i = 0; i < n; i++) d[i] = a[i] - b[i];
			out[0] = dot(d, d, n);
			out[0] = op == EQ ? (float)(out[0] < 9.99999944E-11f) : (float)sqrt((double)out[0]);
			break;
		case SAME: out[0] = (float)(dot4(a, b) > 0.999999f); break;
		case CROSS:
			out[0] = a[1] * b[2] - a[2] * b[1];
			out[1] = a[2] * b[0] - a[0] * b[2];
			out[2] = a[0] * b[1] - a[1] * b[0];
			break;
		case TURN_Q:
			out[0] = a[3] * b[0] + a[0] * b[3] + a[1] * b[2] - a[2] * b[1];
			out[1] = a[3] * b[1] + a[1] * b[3] + a[2] * b[0] - a[0] * b[2];
			out[2] = a[3] * b[2] + a[2] * b[3] + a[0] * b[1] - a[1] * b[0];
			out[3] = a[3] * b[3] - a[0] * b[0] - a[1] * b[1] - a[2] * b[2];
			break;
		default: {
			float x = a[0] * 2.0f, y = a[1] * 2.0f, z = a[2] * 2.0f;
			float xx = a[0] * x, yy = a[1] * y, zz = a[2] * z, xy = a[0] * y, xz = a[0] * z, yz = a[1] * z;
			float wx = a[3] * x, wy = a[3] * y, wz = a[3] * z;
			out[0] = (1.0f - (yy + zz)) * b[0] + (xy - wz) * b[1] + (xz + wy) * b[2];
			out[1] = (xy + wz) * b[0] + (1.0f - (xx + zz)) * b[1] + (yz - wx) * b[2];
			out[2] = (xz - wy) * b[0] + (yz + wx) * b[1] + (1.0f - (xx + yy)) * b[2];
		}
	}
}
