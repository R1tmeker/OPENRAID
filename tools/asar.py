#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Minimal ASAR reader used to inspect a locally installed Raid OS build.

Only for personal interoperability / asset inspection.  Extracted game
imagery stays out of the repository (data/ is gitignored).
"""
import json
import os
import struct
import sys


class Asar:
    def __init__(self, path):
        self.path = path
        self.f = open(path, "rb")
        head = self.f.read(8)
        if len(head) != 8:
            raise ValueError("not an asar archive")
        self.header_size = struct.unpack("<I", head[4:8])[0]
        self.f.seek(8)
        raw = self.f.read(self.header_size)
        length = struct.unpack("<I", raw[4:8])[0]
        self.header = json.loads(raw[8:8 + length].decode("utf-8"))
        self.base = 8 + self.header_size

    def walk(self, node=None, prefix=""):
        if node is None:
            node = self.header["files"]
        for name, entry in node.items():
            path = prefix + "/" + name if prefix else name
            if "files" in entry:
                for item in self.walk(entry["files"], path):
                    yield item
            else:
                yield path, entry

    def read(self, entry):
        self.f.seek(self.base + int(entry["offset"]))
        return self.f.read(int(entry["size"]))

    def extract(self, entry, dest):
        os.makedirs(os.path.dirname(dest), exist_ok=True)
        with open(dest, "wb") as out:
            out.write(self.read(entry))


def main():
    path = sys.argv[1] if len(sys.argv) > 1 else r"C:\Program Files\RaidOS\resources\app.asar"
    mode = sys.argv[2] if len(sys.argv) > 2 else "list"
    a = Asar(path)
    files = list(a.walk())
    print("files:", len(files))
    if mode == "list":
        exts = {}
        for p, e in files:
            ext = os.path.splitext(p)[1].lower()
            exts[ext] = exts.get(ext, 0) + 1
        for ext, n in sorted(exts.items(), key=lambda x: -x[1])[:40]:
            print("%6d %s" % (n, ext or "(none)"))
        print("--- top dirs ---")
        tops = {}
        for p, e in files:
            top = p.split("/")[0]
            tops[top] = tops.get(top, 0) + 1
        for t, n in sorted(tops.items(), key=lambda x: -x[1])[:40]:
            print("%6d %s" % (n, t))
        print("--- image samples ---")
        shown = 0
        for p, e in files:
            if os.path.splitext(p)[1].lower() in (".png", ".jpg", ".jpeg", ".webp", ".svg", ".gif", ".ico"):
                print(p, e.get("size"))
                shown += 1
                if shown >= 80:
                    break
    elif mode == "grep":
        needle = sys.argv[3].lower()
        for p, e in files:
            if needle in p.lower():
                print(p, e.get("size"))


if __name__ == "__main__":
    main()
