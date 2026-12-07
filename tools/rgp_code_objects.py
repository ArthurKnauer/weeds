#!/usr/bin/env python3
"""Register counts of the pipelines in an RGP capture, without RGP.

RADV's captures (MESA_VK_TRACE=rgp, see docs/rgp-profiling.md) embed the
compiled code object (an AMD PAL ELF) of every pipeline alive at capture
time: not only those the frame used. Each carries the VGPR/SGPR count,
wave size, LDS and scratch per hardware stage in its msgpack metadata.

The pipelines carry no names, so each is matched to a project .gdshader by
32-bit literals (floats and large integers) that only that shader's
include closure contains, found in each stage's ISA. A match is a hint:
literals Godot's own shaders share give false hits (a score of 2 or 3 can
be chance). For certainty, tag the shaders: multiply something live by a
distinct constant (e.g. `ALBEDO *= 0.9817;`) and look for its float bits.

Usage: tools/rgp_code_objects.py CAPTURE.rgp [--all] [--hits]
  (--all also lists compute pipelines, --hits the matched literals as floats)
"""
import pathlib
import re
import struct
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
# Values the compiler encodes inline or that every shader uses: no evidence.
COMMON_FLOATS = {0.0, 1.0, 0.5, 2.0, 4.0, 0.25, 0.125, 8.0, 0.75, 1.5, 3.0, 10.0}
# Interleaved gradient noise: Godot's scene shader uses it too (shadow
# filtering), so it would tie every lit pipeline to the grass.
COMMON_FLOATS |= {0.06711056, 0.00583715, 52.9829189}


def msgpack(b, i=0):
    """Minimal msgpack decoder (the subset PAL metadata uses): (value, next index)."""
    t = b[i]
    if t <= 0x7F:
        return t, i + 1
    if 0x80 <= t <= 0x8F:
        return _map(b, i + 1, t & 0x0F)
    if 0x90 <= t <= 0x9F:
        return _array(b, i + 1, t & 0x0F)
    if 0xA0 <= t <= 0xBF:
        n = t & 0x1F
        return b[i + 1:i + 1 + n].decode(), i + 1 + n
    if t >= 0xE0:
        return t - 256, i + 1
    if t in (0xC0, 0xC2, 0xC3):
        return {0xC0: None, 0xC2: False, 0xC3: True}[t], i + 1
    scalars = {0xCC: "B", 0xCD: ">H", 0xCE: ">I", 0xCF: ">Q", 0xD0: "b", 0xD1: ">h",
               0xD2: ">i", 0xD3: ">q", 0xCA: ">f", 0xCB: ">d"}
    if t in scalars:
        f = scalars[t]
        return struct.unpack_from(f, b, i + 1)[0], i + 1 + struct.calcsize(f)
    sized = {0xD9: ("B", str), 0xDA: (">H", str), 0xDB: (">I", str),
             0xC4: ("B", bytes), 0xC5: (">H", bytes), 0xC6: (">I", bytes)}
    if t in sized:
        f, kind = sized[t]
        n = struct.unpack_from(f, b, i + 1)[0]
        j = i + 1 + struct.calcsize(f)
        raw = b[j:j + n]
        return (raw.decode() if kind is str else raw), j + n
    if t in (0xDC, 0xDD, 0xDE, 0xDF):
        f = ">H" if t in (0xDC, 0xDE) else ">I"
        n = struct.unpack_from(f, b, i + 1)[0]
        j = i + 1 + struct.calcsize(f)
        return (_array if t in (0xDC, 0xDD) else _map)(b, j, n)
    raise ValueError(f"msgpack type {t:#x} not handled")


def _array(b, i, n):
    out = []
    for _ in range(n):
        v, i = msgpack(b, i)
        out.append(v)
    return out, i


def _map(b, i, n):
    out = {}
    for _ in range(n):
        k, i = msgpack(b, i)
        out[k], i = msgpack(b, i)
    return out, i


def code_objects(data):
    """Each embedded ELF64 as {section name: bytes}."""
    pos = 0
    while (pos := data.find(b"\x7fELF\x02\x01", pos)) >= 0:
        shoff, = struct.unpack_from("<Q", data, pos + 0x28)
        shentsize, shnum, shstrndx = struct.unpack_from("<HHH", data, pos + 0x3A)
        headers = [struct.unpack_from("<IIQQQQIIQQ", data, pos + shoff + k * shentsize) for k in range(shnum)]
        strtab = pos + headers[shstrndx][4]
        name = lambda o: data[strtab + o:data.index(b"\0", strtab + o)].decode()
        sections = {name(h[0]): data[pos + h[4]:pos + h[4] + h[5]] for h in headers if h[1] != 8}  # 8: NOBITS
        yield sections
        end = max([shoff + shentsize * shnum] + [h[4] + h[5] for h in headers if h[1] != 8])
        pos += end


def stage_code(sections):
    """{hardware stage ("gs", "ps", "cs", ...): its ISA bytes}, from the _amdgpu_<stage>_main symbols."""
    symtab, text = sections.get(".symtab", b""), sections.get(".text", b"")
    names = sections.get(".strtab", b"")
    out = {}
    for k in range(0, len(symtab), 24):
        name_off, info, _, shndx, value, size = struct.unpack_from("<IBBHQQ", symtab, k)
        name = names[name_off:names.index(b"\0", name_off)].decode() if name_off else ""
        if m := re.fullmatch(r"_amdgpu_(\w+)_main", name):
            out[m.group(1)] = text[value:value + size]
    return out


def metadata(note):
    namesz, descsz, _ = struct.unpack_from("<III", note, 0)
    off = 12 + (namesz + 3) // 4 * 4
    return msgpack(note[off:off + descsz])[0]


def _closure(path, seen):
    if path in seen or not path.exists():
        return
    seen.add(path)
    for inc in re.findall(r'#include "res://([^"]+)"', path.read_text()):
        _closure(ROOT / inc, seen)


def literal_words(paths):
    """The 32-bit words of a shader's float and large integer literals."""
    out = set()
    for p in paths:
        src = re.sub(r"//.*", "", p.read_text())
        for lit in re.findall(r"(?<![\w.])(\d+\.\d+(?:e[-+]?\d+)?)", src):
            if float(lit) not in COMMON_FLOATS:
                out.add(struct.pack("<f", float(lit)))
        for lit in re.findall(r"(?<![\w.])(0x[0-9a-fA-F]{5,8}|\d{6,10})u?\b", src):
            if int(lit, 0) < 2 ** 32:
                out.add(struct.pack("<I", int(lit, 0)))
    return out


def unique_literals():
    lits = {}
    for s in sorted((ROOT / "shaders").glob("*.gdshader")):
        seen = set()
        _closure(s, seen)
        lits[s.stem] = literal_words(seen)
    return {k: v - set().union(*(lits[o] for o in lits if o != k)) for k, v in lits.items()}


def main(argv):
    if not argv or argv[0].startswith("-"):
        sys.exit(__doc__)
    show_all = "--all" in argv
    verbose = "--hits" in argv
    own = unique_literals()
    print("unique literals per shader:", {k: len(v) for k, v in own.items() if v})
    print(f"{'#':>3} {'stages':<14} {'hw':<4} {'VGPR':>4} {'SGPR':>4} {'wave':>4} {'LDS':>6} {'scratch':>7} {'ISA B':>6}  match (this stage)")
    for n, sec in enumerate(code_objects(pathlib.Path(argv[0]).read_bytes())):
        pipe = metadata(sec[".note"])["amdpal.pipelines"][0]
        api = "+".join(s.strip(".") for s in pipe.get(".shaders", {}))
        if api == "compute" and not show_all:
            continue
        code = stage_code(sec)
        for hw, st in pipe[".hardware_stages"].items():
            isa = code.get(hw.strip("."), b"")
            words = {isa[k:k + 4] for k in range(0, len(isa) - 3, 4)}
            scores = sorted(((len(v & words), k) for k, v in own.items() if v), reverse=True)
            match = ", ".join(f"{k}:{s}" for s, k in scores[:2] if s) or "-"
            print(f"{n:>3} {api:<14} {hw.strip('.'):<4} {st.get('.vgpr_count', '?'):>4} {st.get('.sgpr_count', '?'):>4} "
                  f"{st.get('.wavefront_size', '?'):>4} {st.get('.lds_size', 0):>6} {st.get('.scratch_memory_size', 0):>7} "
                  f"{len(isa):>6}  {match}")
            if verbose:
                for s, k in scores[:2]:
                    hits = sorted(struct.unpack("<f", w)[0] for w in own[k] & words)
                    if s:
                        print(f"      {k}: " + ", ".join(f"{h:.6g}" for h in hits))


if __name__ == "__main__":
    main(sys.argv[1:])
