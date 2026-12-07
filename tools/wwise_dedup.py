#!/usr/bin/env python3
"""Rebuild libAkUnitySoundEngine.a dropping members that define the same symbols.

The Ak integration .a ships pairs of object members with corrupted names
(e.g. DelayLineLight.o / DelayLineLighu.o) built from the same source file but
not byte-identical. Under -force_load the linker sees both copies and fails
with ~171 duplicate symbols. Dedup key: the sorted set of globally defined
symbols (via nm -gU), keeping the first member for each key.
"""
import os
import subprocess
import sys
import tempfile

src, dst = sys.argv[1], sys.argv[2]
assert os.path.exists(src), src

# List members
out = subprocess.check_output(['ar', 't', src]).decode('latin1')
members = [m for m in out.splitlines() if m.endswith('.o')]
print('members: %d' % len(members))

tmp = tempfile.mkdtemp(prefix='wwise-dedup.')
keymap = {}
kept = []
skipped = []
for m in members:
    fp = os.path.join(tmp, m)
    with open(fp, 'wb') as f:
        subprocess.check_call(['ar', 'p', src, m], stdout=f)
    syms = subprocess.check_output(['nm', '-gU', '--defined-symbols', fp]).decode('latin1')
    defined = sorted(l.split(' ', 2)[-1] for l in syms.splitlines() if l.strip())
    key = tuple(defined)
    if key in keymap:
        skipped.append('%s (same symbols as %s)' % (m, keymap[key]))
    else:
        keymap[key] = m
        kept.append(fp)

print('kept %d, skipped %d duplicate-symbol members' % (len(kept), len(skipped)))
for s in skipped:
    print('  skip ' + s)

if os.path.exists(dst):
    os.remove(dst)
subprocess.check_call(['ar', 'rcS', dst] + kept)
subprocess.check_call(['ranlib', dst])
subprocess.check_call(['rm', '-rf', tmp])
print('rebuilt %s (%d bytes)' % (dst, os.path.getsize(dst)))
