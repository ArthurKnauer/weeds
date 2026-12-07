"""Tests for rgp_code_objects. Run from the project root:

    python3 -m unittest discover tools
"""
import struct
import unittest

import rgp_code_objects as rco


def elf(sections):
    """A minimal ELF64 with the given {name: bytes} sections, as RADV embeds them."""
    names = b"\0" + b"".join(n.encode() + b"\0" for n in [".strtab", *sections])
    blobs = [names, *sections.values()]
    offsets, pos = [], 64
    for b in blobs:
        offsets.append(pos)
        pos += len(b)
    shoff = pos
    header = bytearray(b"\x7fELF\x02\x01\x01" + bytes(9))
    header += struct.pack("<HHIQQQIHHHHHH", 1, 224, 1, 0, 0, shoff, 0, 64, 0, 0, 64, len(blobs) + 1, 1)
    out = header + b"".join(blobs) + bytes(64)  # null section header
    name_off = 1
    for k, b in enumerate(blobs):
        name = ".strtab" if k == 0 else list(sections)[k - 1]
        out += struct.pack("<IIQQQQIIQQ", name_off, 3 if k == 0 else 1, 0, 0, offsets[k], len(b), 0, 0, 1, 0)
        name_off += len(name) + 1
    return bytes(out)


def note(desc):
    return struct.pack("<III", 7, len(desc), 32) + b"AMDGPU\0\0" + desc


class MsgpackTests(unittest.TestCase):
    def test_pal_metadata_shapes(self):
        # {"a": [1, -1, 300, "x"], "b": {"c": 70000, "d": true}}
        data = bytes([0x82, 0xA1, 0x61, 0x94, 0x01, 0xFF, 0xCD, 0x01, 0x2C, 0xA1, 0x78,
                      0xA1, 0x62, 0x82, 0xA1, 0x63, 0xCE, 0x00, 0x01, 0x11, 0x70, 0xA1, 0x64, 0xC3])
        value, end = rco.msgpack(data)
        self.assertEqual(value, {"a": [1, -1, 300, "x"], "b": {"c": 70000, "d": True}})
        self.assertEqual(end, len(data))


class CodeObjectTests(unittest.TestCase):
    def test_finds_each_elf_and_its_metadata(self):
        meta = bytes([0x81, 0xA1, 0x76, 0x10])  # {"v": 16}
        one = elf({".text": b"\x01\x02\x03\x04", ".note": note(meta)})
        two = elf({".text": b"\xAA" * 8, ".note": note(meta)})
        objects = list(rco.code_objects(b"junk" + one + b"gap" + two + b"tail"))
        self.assertEqual([o[".text"] for o in objects], [b"\x01\x02\x03\x04", b"\xAA" * 8])
        self.assertEqual(rco.metadata(objects[0][".note"]), {"v": 16})


if __name__ == "__main__":
    unittest.main()
