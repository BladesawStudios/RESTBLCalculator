import gzip
import json
import os
import re
import struct
import sys
import time
from multiprocessing import Pool

if sys.version_info < (3, 14):
    sys.exit("This needs Python 3.14 or newer (python.org/downloads).")

from compression import zstd

try:
    from xxhash import xxh64_intdigest
except ImportError:
    xxh64_intdigest = None

USAGE = """usage: python collect-version.py <update romfs> [<base game romfs>]

Point it at the romfs folder of the game update, or of a full dump with the update applied. If that folder has no
Pack/ZsDic.pack.zs, give the base game's romfs as well. It writes restbl-<game>-<version>.json.gz to this folder:
file names, checksums and the update's resource sizes, no game files.

Run "python -m pip install xxhash" first; without it, a full dump takes most of an hour instead of a few minutes."""

P1, P2, P3, P4, P5 = 0x9E3779B185EBCA87, 0xC2B2AE3D27D4EB4F, 0x165667B19E3779F9, 0x85EBCA77C2B2AE63, 0x27D4EB2F165667C5
M = (1 << 64) - 1
ZSTD_MAGIC = b"\x28\xb5\x2f\xfd"


def rotl(x, r):
    return ((x << r) | (x >> (64 - r))) & M


def merge(acc, v):
    v = (rotl((v * P2) & M, 31) * P1) & M
    return ((acc ^ v) * P1 + P4) & M


def xxh64(data):
    n = len(data)
    view = memoryview(data)
    end = n - n % 32
    if n >= 32:
        v1, v2, v3, v4 = (P1 + P2) & M, P2, 0, (-P1) & M
        for a, b, c, d in struct.iter_unpack("<4Q", view[:end]):
            v1 = (v1 + a * P2) & M
            v1 = (((v1 << 31) | (v1 >> 33)) * P1) & M
            v2 = (v2 + b * P2) & M
            v2 = (((v2 << 31) | (v2 >> 33)) * P1) & M
            v3 = (v3 + c * P2) & M
            v3 = (((v3 << 31) | (v3 >> 33)) * P1) & M
            v4 = (v4 + d * P2) & M
            v4 = (((v4 << 31) | (v4 >> 33)) * P1) & M
        h = (rotl(v1, 1) + rotl(v2, 7) + rotl(v3, 12) + rotl(v4, 18)) & M
        for v in (v1, v2, v3, v4):
            h = merge(h, v)
    else:
        h = P5
    h = (h + n) & M
    i = end
    while i + 8 <= n:
        (k,) = struct.unpack_from("<Q", data, i)
        h = (rotl(h ^ ((rotl((k * P2) & M, 31) * P1) & M), 27) * P1 + P4) & M
        i += 8
    if i + 4 <= n:
        (k,) = struct.unpack_from("<I", data, i)
        h = (rotl(h ^ ((k * P1) & M), 23) * P2 + P3) & M
        i += 4
    while i < n:
        h = (rotl(h ^ ((data[i] * P5) & M), 11) * P1) & M
        i += 1
    h = ((h ^ (h >> 33)) * P2) & M
    h = ((h ^ (h >> 29)) * P3) & M
    return h ^ (h >> 32)


def read_sarc(data):
    if data[:4] != b"SARC":
        raise ValueError("not a SARC")
    e = "<" if data[6:8] == b"\xff\xfe" else ">"
    (data_start,) = struct.unpack_from(e + "I", data, 0x0C)
    header = struct.unpack_from(e + "H", data, 4)[0]
    (count,) = struct.unpack_from(e + "H", data, header + 6)
    nodes = header + 12
    names = nodes + count * 16 + 8
    for i in range(count):
        name_hash, attr, start, stop = struct.unpack_from(e + "4I", data, nodes + i * 16)
        if attr >> 24:
            at = names + (attr & 0xFFFFFF) * 4
            name = data[at:data.index(b"\0", at)].decode("utf-8")
        else:
            name = f"0x{name_hash:08X}"
        yield name, data[data_start + start:data_start + stop]


DICTS = {}
BY_NAME = {}


def load_dictionaries(pack_path):
    with open(pack_path, "rb") as f:
        sarc = zstd.decompress(f.read())
    for name, data in read_sarc(sarc):
        if not name.endswith(".zsdic"):
            continue
        d = zstd.ZstdDict(bytes(data))
        (dict_id,) = struct.unpack_from("<I", data, 4)
        DICTS[dict_id] = d
        BY_NAME[name] = d


def frame_dict_id(data):
    descriptor = data[4]
    at = 5 if descriptor & 0x20 else 6
    size = (0, 1, 2, 4)[descriptor & 3]
    return int.from_bytes(data[at:at + size], "little") if size else 0


def decompress(data, path):
    if data[:4] != ZSTD_MAGIC:
        return data
    dict_id = frame_dict_id(data)
    if dict_id in DICTS:
        return zstd.decompress(data, zstd_dict=DICTS[dict_id])
    name = path.rsplit("/", 1)[-1]
    tries = ["bcett.byml.zsdic"] if name.endswith(".bcett.byml.zs") else ["pack.zsdic"] if name.endswith(".pack.zs") else []
    for dict_name in tries + ["zs.zsdic", "pack.zsdic", None]:
        try:
            return zstd.decompress(data, zstd_dict=BY_NAME[dict_name]) if dict_name else zstd.decompress(data)
        except (zstd.ZstdError, KeyError):
            pass
    raise ValueError(f"couldn't decompress {path}")


def opens(path):
    name = path[:-3] if path.endswith(".zs") else path
    return name.endswith(".pack") and name != "Pack/ZsDic.pack"


def checksums(key, path, raw, out):
    plain = decompress(raw, path)
    out.append((key, f"{(xxh64_intdigest or xxh64)(plain):016x}"))
    if opens(path):
        for name, data in read_sarc(plain):
            checksums(f"{key}/{name}", name, bytes(data), out)


def worker_init(pack_path):
    load_dictionaries(pack_path)


def work(item):
    rel, full = item
    out = []
    try:
        with open(full, "rb") as f:
            checksums(rel, rel, f.read(), out)
        return out, None
    except Exception as error:
        return out, f"{rel}: {error}"


def read_table(path):
    with open(path, "rb") as f:
        data = decompress(f.read(), path)
    if data[:6] != b"RESTBL":
        raise ValueError(f"{path} isn't a RESTBL")
    name_size, hash_count, name_count = struct.unpack_from("<3I", data, 10)
    pos = 22
    hashes = {}
    for _ in range(hash_count):
        h, size = struct.unpack_from("<2I", data, pos)
        hashes[str(h)] = size
        pos += 8
    names = {}
    for _ in range(name_count):
        raw = data[pos:pos + name_size]
        names[raw.split(b"\0", 1)[0].decode("utf-8")] = struct.unpack_from("<I", data, pos + name_size)[0]
        pos += name_size + 4
    return hashes, names


def main():
    folders = [a for a in sys.argv[1:] if not a.startswith("-")]
    if not 1 <= len(folders) <= 2 or not all(os.path.isdir(f) for f in folders):
        sys.exit(USAGE)

    root = folders[0]
    pack = next((p for f in folders if os.path.isfile(p := os.path.join(f, "Pack", "ZsDic.pack.zs"))), None)
    if pack is None:
        sys.exit("No Pack/ZsDic.pack.zs in the folders given; add the base game's romfs.\n\n" + USAGE)
    load_dictionaries(pack)

    files = []
    for directory, _, names in os.walk(root):
        for name in names:
            full = os.path.join(directory, name)
            files.append((os.path.relpath(full, root).replace("\\", "/"), full))

    if xxh64_intdigest is None and len(files) > 20000:
        sys.exit(f"{root} is a full dump, which takes most of an hour without xxhash. Run \"python -m pip install xxhash\" and try again.")

    tables = sorted((rel for rel, _ in files if re.match(r"System/Resource/ResourceSizeTable\.Product\.\d+\..*rsizetable\.zs$", rel)),
                    key=lambda rel: int(re.search(r"Product\.(\d+)", rel).group(1)))
    if not tables:
        sys.exit(f"No System/Resource/ResourceSizeTable.Product.*.rsizetable.zs in {root}; is that the update's romfs?")
    table = tables[-1]
    version = int(re.search(r"Product\.(\d+)", table).group(1))
    game = "oot" if "Nin_Ounce" in table else "totk"
    version_name = ".".join(str(version))
    print(f"Found the {game} {version_name} table; checksumming {len(files)} files.")

    sizes = {rel: os.path.getsize(full) for rel, full in files}
    files.sort(key=lambda f: -sizes[f[0]])
    results, failures = {}, []
    started = time.time()
    with Pool(initializer=worker_init, initargs=(pack,)) as pool:
        for done, (out, failure) in enumerate(pool.imap_unordered(work, files, chunksize=4), 1):
            results.update(out)
            if failure:
                failures.append(failure)
            if done % 200 == 0 or done == len(files):
                print(f"\r{done}/{len(files)} files, {time.time() - started:.0f}s", end="", flush=True)
    print()
    if failures:
        sys.exit(f"{len(failures)} files couldn't be read, such as {sorted(failures)[0]}")

    hashes, names = read_table(os.path.join(root, table))
    output = f"restbl-{game}-{version_name}.json.gz"
    with gzip.open(output, "wt", encoding="utf-8") as f:
        json.dump({"Game": game, "Version": version, "Hash Table": hashes, "Collision Table": names,
                   "Files": dict(sorted(results.items()))}, f, separators=(",", ":"))
    print(f"Wrote {os.path.abspath(output)} ({len(results)} checksums). Send that file back.")


if __name__ == "__main__":
    main()
