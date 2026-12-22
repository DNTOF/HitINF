#!/usr/bin/env python3
# Copyright (C) 2026 DNT_OF
# SPDX-License-Identifier: Apache-2.0
"""Confirm HitINF.dll has no hard assembly reference to SLDataAPI."""

from __future__ import annotations

import struct
import sys
from pathlib import Path


def u16(data: bytes, off: int) -> int:
    return struct.unpack_from("<H", data, off)[0]


def u32(data: bytes, off: int) -> int:
    return struct.unpack_from("<I", data, off)[0]


def assembly_refs(path: Path) -> list[str]:
    data = path.read_bytes()
    e_lfanew = u32(data, 0x3C)
    magic = u16(data, e_lfanew + 24)
    if magic != 0x10B:
        raise SystemExit(f"{path} is not a PE32 assembly")

    cli_rva = u32(data, e_lfanew + 24 + 208)
    num_sections = u16(data, e_lfanew + 6)
    opt_size = u16(data, e_lfanew + 20)
    sec_off = e_lfanew + 24 + opt_size
    sections = []
    for i in range(num_sections):
        off = sec_off + i * 40
        va = u32(data, off + 12)
        vsize = u32(data, off + 8)
        raw_size = u32(data, off + 16)
        raw_ptr = u32(data, off + 20)
        sections.append((va, max(vsize, raw_size), raw_ptr))

    def rva_to_off(rva: int) -> int:
        for va, size, ptr in sections:
            if va <= rva < va + size:
                return ptr + (rva - va)
        raise SystemExit(f"unable to map RVA {rva:#x}")

    cli_off = rva_to_off(cli_rva)
    meta_off = rva_to_off(u32(data, cli_off + 8))
    if data[meta_off : meta_off + 4] != b"BSJB":
        raise SystemExit("missing CLI metadata header")

    ver_len = u32(data, meta_off + 12)
    flags_off = meta_off + 16 + ((ver_len + 3) & ~3)
    stream_count = u16(data, flags_off + 2)
    cursor = flags_off + 4
    streams: dict[str, tuple[int, int]] = {}
    for _ in range(stream_count):
        offset = u32(data, cursor)
        size = u32(data, cursor + 4)
        cursor += 8
        name = b""
        while data[cursor] != 0:
            name += bytes([data[cursor]])
            cursor += 1
        cursor = (cursor + 4) & ~3
        streams[name.decode()] = (meta_off + offset, size)

    tilde_off, _ = streams["#~"]
    strings_off, _ = streams["#Strings"]
    heap_sizes = data[tilde_off + 6]
    valid = struct.unpack_from("<Q", data, tilde_off + 8)[0]
    cursor = tilde_off + 24
    row_counts: dict[int, int] = {}
    for table_id in range(64):
        if valid & (1 << table_id):
            row_counts[table_id] = u32(data, cursor)
            cursor += 4

    str_idx = 4 if heap_sizes & 1 else 2
    guid_idx = 4 if heap_sizes & 2 else 2
    blob_idx = 4 if heap_sizes & 4 else 2

    def simple_idx(table_id: int) -> int:
        return 4 if row_counts.get(table_id, 0) >= 65536 else 2

    def coded_size(tag_bits: int, tables: list[int]) -> int:
        max_rows = max((row_counts.get(table_id, 0) for table_id in tables), default=0)
        return 4 if max_rows >= (1 << (16 - tag_bits)) else 2

    def table_size(table_id: int) -> int:
        if table_id == 0x00:
            return 2 + str_idx + guid_idx * 3
        if table_id == 0x01:
            return coded_size(2, [0x00, 0x1A, 0x23, 0x01]) + str_idx + str_idx
        if table_id == 0x02:
            return 4 + str_idx + str_idx + coded_size(2, [0x02, 0x01, 0x1B]) + simple_idx(0x04) + simple_idx(0x06)
        if table_id == 0x04:
            return 2 + str_idx + blob_idx
        if table_id == 0x06:
            return 4 + 2 + 2 + str_idx + blob_idx + simple_idx(0x08)
        if table_id == 0x08:
            return 2 + 2 + str_idx
        if table_id == 0x09:
            return simple_idx(0x02) + coded_size(2, [0x02, 0x01, 0x1B])
        if table_id == 0x0A:
            return coded_size(3, [0x02, 0x01, 0x1A, 0x06, 0x1B]) + str_idx + blob_idx
        if table_id == 0x0B:
            return 2 + coded_size(2, [0x04, 0x08, 0x17]) + blob_idx
        if table_id == 0x0C:
            return (
                coded_size(
                    5,
                    [0x06, 0x04, 0x01, 0x02, 0x08, 0x09, 0x0A, 0x00, 0x0E, 0x17, 0x14, 0x11, 0x1A, 0x1B, 0x20, 0x23, 0x26, 0x27, 0x28, 0x2A, 0x2C, 0x2B],
                )
                + coded_size(3, [0x06, 0x0A])
                + blob_idx
            )
        if table_id == 0x0D:
            return coded_size(1, [0x04, 0x08]) + blob_idx
        if table_id == 0x0E:
            return 2 + coded_size(2, [0x02, 0x06, 0x20]) + blob_idx
        if table_id == 0x0F:
            return 2 + 4 + simple_idx(0x02)
        if table_id == 0x10:
            return 4 + simple_idx(0x04)
        if table_id == 0x11:
            return blob_idx
        if table_id == 0x12:
            return simple_idx(0x02) + simple_idx(0x14)
        if table_id == 0x14:
            return 2 + str_idx + coded_size(2, [0x02, 0x01, 0x1B])
        if table_id == 0x15:
            return simple_idx(0x02) + simple_idx(0x17)
        if table_id == 0x17:
            return 2 + str_idx + blob_idx
        if table_id == 0x18:
            return 2 + simple_idx(0x06) + coded_size(1, [0x14, 0x17])
        if table_id == 0x19:
            return simple_idx(0x02) + coded_size(1, [0x06, 0x0A]) + coded_size(1, [0x06, 0x0A])
        if table_id == 0x1A:
            return str_idx
        if table_id == 0x1B:
            return blob_idx
        if table_id == 0x1C:
            return 2 + coded_size(1, [0x04, 0x06]) + str_idx + simple_idx(0x1A)
        if table_id == 0x1D:
            return 4 + simple_idx(0x04)
        if table_id == 0x20:
            return 4 + 8 + 4 + blob_idx + str_idx + str_idx
        if table_id == 0x23:
            return 8 + 4 + blob_idx + str_idx + str_idx + blob_idx
        raise SystemExit(f"unsupported metadata table {table_id:#x}")

    offset = cursor
    for table_id in range(0x23):
        if table_id in row_counts:
            offset += table_size(table_id) * row_counts[table_id]

    if 0x23 not in row_counts:
        return []

    refs: list[str] = []
    row_size = table_size(0x23)
    for i in range(row_counts[0x23]):
        row = offset + i * row_size
        name_off = row + 8 + 4 + blob_idx
        idx = u16(data, name_off) if str_idx == 2 else u32(data, name_off)
        chars = b""
        pos = strings_off + idx
        while data[pos] != 0:
            chars += bytes([data[pos]])
            pos += 1
        refs.append(chars.decode())
    return refs


def main() -> int:
    dll = Path(sys.argv[1] if len(sys.argv) > 1 else "HitINF/bin/Release/net48/HitINF.dll")
    if not dll.is_file():
        raise SystemExit(f"missing assembly: {dll}")
    refs = assembly_refs(dll)
    print("AssemblyRefs:")
    for name in refs:
        print(f"  {name}")
    if any(name.lower() == "sldataapi" for name in refs):
        raise SystemExit("HitINF.dll contains a hard assembly reference to SLDataAPI")
    print("HitINF.dll has no hard SLDataAPI assembly reference.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
