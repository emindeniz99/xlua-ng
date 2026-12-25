"""The instructions of one round of a loop, by function: gdb steps through them (../2026-12-25-inherited-members.md).

    AT=SYMBOL [SKIP=50000] gdb -batch -x step.py --args PROGRAM ARGUMENTS...

It stops at the function SYMBOL, which each round calls once, after SKIP rounds, and steps until it is there again.
"""
import collections
import os

import gdb

gdb.execute("set pagination off")
gdb.execute("set confirm off")
gdb.execute("set breakpoint pending on")
gdb.execute("handle SIGPWR SIGXCPU SIG34 SIG35 SIG36 nostop noprint pass")
at=os.environ["AT"]
skip=int(os.environ.get("SKIP","50000"))
b=gdb.Breakpoint(at)
b.ignore_count=skip
gdb.execute("run",to_string=True)
gdb.execute("set scheduler-locking on")
b.enabled=False
start=int(gdb.parse_and_eval("$pc"))
order=[]
c=collections.Counter()
names={}
def name(pc):
    s=gdb.execute("info symbol %d"%pc,to_string=True)
    s=s.split(" in section")[0]
    return s.split(" + ")[0]
total=0
last=None
for turn in range(4000):
    pc=int(gdb.parse_and_eval("$pc"))
    if pc==start and total: break
    n=names.get(pc) or names.setdefault(pc,name(pc))
    c[n]+=1
    total+=1
    if n!=last: order.append([n,0]); last=n
    order[-1][1]+=1
    gdb.execute("stepi",to_string=True)
print("TOTAL",total)
for n,k in c.most_common(): print("%5d  %s"%(k,n[:110]))
print("PATH"," > ".join("%s:%d"%(n[:40],k) for n,k in order))
gdb.execute("kill")
