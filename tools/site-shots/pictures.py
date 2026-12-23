"""What shots.py does with a capture once taken: a WebP for the site, kept out of the site where it shows what the
committed one shows, and two captures compared pixel by pixel. On macOS, whose sips reads a PNG's pixels, with libwebp."""
import concurrent.futures
import os
import re
import struct
import subprocess
import sys
import tempfile

# Piped on Windows, each is the ANSI code page otherwise, which has no character for many a word, path or name.
sys.stdout.reconfigure(encoding="utf-8", errors="replace")
sys.stderr.reconfigure(encoding="utf-8", errors="backslashreplace")
# About 100-150 KB a picture at 2400x1500: this quality, or the most bytes when a busy one would take more.
QUALITY, MOST = 82, 150_000
# Two of the site's pictures are looked at in cells this many pixels a side, whose mean colours even out what WebP leaves round letters.
CELL = 8
# A cell shows another thing once a channel's mean moved by more than this of 255; WebP alone moves one by up to 13.
MOVED = 16
# The patch of a capture a running program's figure moves in, about a word's size.
PATCH = (48, 24)


def encoded(png, webp):
    """A capture as a WebP, at the quality above or at the most bytes."""
    subprocess.run(["cwebp", "-quiet", "-q", str(QUALITY), "-m", "6", png, "-o", webp], check=True)
    if os.path.getsize(webp) > MOST:
        subprocess.run(["cwebp", "-quiet", "-size", str(MOST), "-pass", "10", "-m", "6", png, "-o", webp], check=True)


def animated(frames, webp):
    """Frames as one animated picture, each a picture of its own, so it is whole wherever a viewer joins, encoded beside the others."""
    with tempfile.TemporaryDirectory() as folder:
        each = [os.path.join(folder, f"{number}.webp") for number in range(len(frames))]
        with concurrent.futures.ThreadPoolExecutor(max_workers=4) as pool:
            for made in [pool.submit(subprocess.run, ["cwebp", "-quiet", "-q", "78", "-m", "6", frame, "-o", out], check=True) for frame, out in zip(frames, each)]:
                made.result()
        subprocess.run(["webpmux", *(word for frame in each for word in ("-frame", frame, "+1800+0+0+0-b")), "-loop", "0", "-o", webp], check=True, capture_output=True)


def lossless(png, webp):
    subprocess.run(["cwebp", "-quiet", "-lossless", "-z", "9", png, "-o", webp], check=True)


def cells(webp, folder):
    """A WebP's width and height in cells and each cell's mean colour, three bytes each."""
    with open(webp, "rb") as f:
        head = f.read(30)
    if head[12:16] == b"VP8X":
        width, height = (int.from_bytes(head[at:at + 3], "little") + 1 for at in (24, 27))
    else:
        width, height = (size & 0x3FFF for size in struct.unpack("<HH", head[26:30]))
    across, down = width // CELL, height // CELL
    out = os.path.join(folder, "cells.ppm")
    subprocess.run(["dwebp", "-quiet", webp, "-scale", str(across), str(down), "-ppm", "-o", out], check=True)
    with open(out, "rb") as f:
        return across, down, f.read()[-across * down * 3:]


def frames(webp, folder):
    """An animated picture's frames, each a WebP of its own in folder; a still picture itself."""
    with open(webp, "rb") as f:
        head = f.read(30)
    if head[12:16] != b"VP8X" or not head[20] & 0x02:
        return [webp]
    said = subprocess.run(["webpmux", "-info", webp], check=True, capture_output=True, text=True).stdout
    count = int(re.search(r"Number of frames: (\d+)", said).group(1))
    each = [os.path.join(folder, f"{number + 1}.webp") for number in range(count)]
    for number, frame in enumerate(each):
        subprocess.run(["webpmux", "-get", "frame", str(number + 1), webp, "-o", frame], check=True, capture_output=True)
    return each


def shown_apart(new, old, moving=()):
    """Where two of the site's pictures show another thing outside the moving boxes (x, y, width, height in pixels): None where no
    eye tells them apart, else the share of the picture that differs and its box, an animated one's in the frame it differs in
    most."""
    with tempfile.TemporaryDirectory() as first, tempfile.TemporaryDirectory() as second:
        ours, theirs = frames(new, first), frames(old, second)
        if len(ours) != len(theirs):
            return still_apart(ours[0], theirs[0], moving) or (1.0, None)
        return max(filter(None, (still_apart(our, their, moving) for our, their in zip(ours, theirs))), default=None, key=lambda apart: apart[0])


def still_apart(new, old, moving):
    """Where two still pictures show another thing, as shown_apart says it."""
    with tempfile.TemporaryDirectory() as folder:
        (across, down, first), (was_across, was_down, second) = cells(new, folder), cells(old, folder)
    if (across, down) != (was_across, was_down):
        return 1.0, (0, 0, across * CELL, down * CELL)
    places = {(at // 3 % across, at // 3 // across) for at, (a, b) in enumerate(zip(first, second)) if abs(a - b) > MOVED}
    places = [(x, y) for x, y in places if not any(left <= x * CELL < left + width and top <= y * CELL < top + height for left, top, width, height in moving)]
    return boxed(places, across * down, CELL) if places else None


def boxed(places, whole, unit):
    left, top = min(x for x, _ in places), min(y for _, y in places)
    right, bottom = max(x for x, _ in places) + 1, max(y for _, y in places) + 1
    return len(places) / whole, (left * unit, top * unit, (right - left) * unit, (bottom - top) * unit)


def pixels(png):
    """A capture's width, height and pixels, a row after another, four bytes each."""
    with tempfile.TemporaryDirectory() as folder:
        out = os.path.join(folder, "pixels.bmp")
        subprocess.run(["sips", "-s", "format", "bmp", png, "--out", out], check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        with open(out, "rb") as f:
            data = f.read()
    start, = struct.unpack("<I", data[10:14])
    width, height = struct.unpack("<ii", data[18:26])
    depth, = struct.unpack("<H", data[28:30])
    size = depth // 8
    stride = (width * size + 3) // 4 * 4
    rows = [data[start + row * stride:start + row * stride + width * size] for row in range(abs(height))]
    return width, abs(height), size, rows if height < 0 else rows[::-1]


def places_apart(first, second):
    """Every pixel (x, y) in which two captures differ; every one of the larger where their sizes do."""
    (width, height, size, one), (other_width, other_height, _, other) = pixels(first), pixels(second)
    if (width, height) != (other_width, other_height):
        return [(x, y) for y in range(max(height, other_height)) for x in range(max(width, other_width))]
    places = []
    for y, (a, b) in enumerate(zip(one, other)):
        if a != b:
            apart = (int.from_bytes(a, "little") ^ int.from_bytes(b, "little")).to_bytes(len(a), "little")
            whole = 0
            for channel in range(size):
                whole |= int.from_bytes(apart[channel::size], "little")
            places += [(x, y) for x, value in enumerate(whole.to_bytes(width, "little")) if value]
    return places


def patches(places):
    """The patches of a capture, each about a word's size, that hold any of the pixels given, and those beside them."""
    held = {(x // PATCH[0], y // PATCH[1]) for x, y in places}
    return {(x + right, y + down) for x, y in held for right in (-1, 0, 1) for down in (-1, 0, 1)}


def grouped(places):
    """The boxes the pixels given stand in, a box for each group of patches beside one another, as shots.py writes them: X,Y,WIDTH,HEIGHT
    in half a capture's pixels, from the top."""
    left, boxes = {(x // PATCH[0], y // PATCH[1]) for x, y in places}, []
    while left:
        group, reached = [], [left.pop()]
        while reached:
            x, y = reached.pop()
            group.append((x, y))
            beside = {(x + right, y + down) for right in (-1, 0, 1) for down in (-1, 0, 1)} & left
            left -= beside
            reached += beside
        across, down = [x for x, _ in group], [y for _, y in group]
        boxes.append((min(down) * PATCH[1] // 2, min(across) * PATCH[0] // 2, (max(across) - min(across) + 1) * PATCH[0] // 2, (max(down) - min(down) + 1) * PATCH[1] // 2))
    return [f"{x},{y},{width},{height}" for y, x, width, height in sorted(boxes)]


def differing(first, second, moving=frozenset()):
    """The pixels in which two captures differ outside the moving patches: how many, and their box (x, y, width, height); None
    where there are none."""
    places = [(x, y) for x, y in places_apart(first, second) if (x // PATCH[0], y // PATCH[1]) not in moving]
    return (len(places), boxed(places, 1, 1)[1]) if places else None
