/* A sampling profiler for one Mono process (run.py): a timer signal records where
 * the thread runs and the top of its stack. sampler_stop names each place through
 * mono_pmip (C#) or dladdr (a library and an offset in it). For a place in a
 * library it also names the C# method it runs for, the first on
 * the stack, and the first of xLua's. */
#define _GNU_SOURCE
#include <dlfcn.h>
#include <signal.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/time.h>
#include <ucontext.h>

#define SAMPLES 8192
#define WORDS 256
static void *samples[SAMPLES], *stacks[SAMPLES][WORDS];
static volatile int count;

static void on_signal(int s, siginfo_t *info, void *context) {
	int i = count;
	(void)s;
	(void)info;
	if (i < SAMPLES) {
		greg_t *r = ((ucontext_t *)context)->uc_mcontext.gregs;
		samples[i] = (void *)r[REG_RIP];
		memcpy(stacks[i], (void *)r[REG_RSP], sizeof(stacks[i]));
		count = i + 1;
	}
}

static void timer(int us) {
	struct itimerval t = {{0, us}, {0, us}};
	setitimer(ITIMER_PROF, &t, NULL);
}

void sampler_start(void) {
	struct sigaction a = {0};
	a.sa_sigaction = on_signal;
	a.sa_flags = SA_SIGINFO | SA_RESTART | SA_ONSTACK;
	sigaction(SIGPROF, &a, NULL);
	count = 0;
	timer(997);
}

void sampler_stop(const char *label) {
	char *(*pmip)(void *) = (char *(*)(void *))dlsym(RTLD_DEFAULT, "mono_pmip");
	int i;
	timer(0);
	for (i = 0; i < count; i++) {
		char *name = pmip(samples[i]), *caller = NULL, *xlua = NULL;
		int w;
		Dl_info d;
		for (w = 0; name == NULL && caller == NULL && w < WORDS; w++) caller = pmip(stacks[i][w]);
		for (w = 0; xlua == NULL && w < WORDS; w++) {
			xlua = pmip(stacks[i][w]);
			if (xlua != NULL && strstr(xlua, "XLua.") == NULL) {
				free(xlua);
				xlua = NULL;
			}
		}
		if (name != NULL) printf("S\t%s\tC#\t%s\t%s\n", label, name, xlua ? xlua : "");
		else if (dladdr(samples[i], &d) && d.dli_fname != NULL)
			printf("S\t%s\t%s\t%lx\t%s\t%s\t%s\n", label, d.dli_fname, (unsigned long)((char *)samples[i] - (char *)d.dli_fbase),
			d.dli_sname ? d.dli_sname : "?", caller ? caller : "?", xlua ? xlua : "");
		else printf("S\t%s\t?\t?\n", label);
		free(name);
		free(caller);
		free(xlua);
	}
	fflush(stdout);
}
