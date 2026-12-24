/* The operations of xlua_struct_maths that add products, each with n floats. */
enum { DOT, SQUARE, LENGTH, DISTANCE, EQ, SAME, CROSS, TURN_Q, TURN_V };
void formula(int op, int n, const float *a, const float *b, float *out);
