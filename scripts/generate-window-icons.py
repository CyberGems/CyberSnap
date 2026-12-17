#!/usr/bin/env python3
"""Regenerate the CyberSnap .ico files from high-resolution PNG artwork.

Usage (from the repository root):
    python scripts/generate-window-icons.py <source-directory>

The source directory must contain one PNG per icon name (About.png,
Trimmer.png, CyberSnap.png, ...), ideally 1024x1024 with transparency.

Every size Windows can ask for is embedded as its own frame: 16, 20, 24, 32,
40, 48, 64, 96 and 128 as 32-bit DIB frames (what GDI+ reads for the tray icon
and window chrome) and 256 as PNG. A single scaled frame makes the tray icon
blurry at 125/150/175% display scaling.
"""

import io
import os
import struct
import sys

from PIL import Image

SIZES = [16, 20, 24, 32, 40, 48, 64, 96, 128]
PNG_SIZE = 256

# Icon name -> destination file.
TARGETS = {
    "About": "src/CyberSnap/Assets/Icons/About.ico",
    "Achievements": "src/CyberSnap/Assets/Icons/Achievements.ico",
    "ColorPicker": "src/CyberSnap/Assets/Icons/ColorPicker.ico",
    "Configuration": "src/CyberSnap/Assets/Icons/Configuration.ico",
    "CyberSnap": "src/CyberSnap/Assets/Icons/CyberSnap.ico",
    "Editor": "src/CyberSnap/Assets/Icons/Editor.ico",
    "Gallery": "src/CyberSnap/Assets/Icons/Gallery.ico",
    "OCR": "src/CyberSnap/Assets/Icons/OCR.ico",
    "Preview": "src/CyberSnap/Assets/Icons/Preview.ico",
    "QR": "src/CyberSnap/Assets/Icons/QR.ico",
    "Trimmer": "src/CyberSnap/Assets/Icons/Trimmer.ico",
}
# The executable and installer icon shares the main artwork.
EXTRA_TARGETS = {
    "CyberSnap": "src/CyberSnap/CyberSnap.ico",
}


def dib_frame(image: Image.Image, size: int) -> bytes:
    """32-bit BGRA DIB frame with its 1-bit AND mask, as GDI+ expects."""
    frame = image.resize((size, size), Image.Resampling.LANCZOS)
    pixels = frame.load()

    header = struct.pack(
        "<IiiHHIIiiII", 40, size, size * 2, 1, 32, 0, 0, 0, 0, 0, 0)
    rows = []
    for y in range(size - 1, -1, -1):  # bottom-up
        row = bytearray()
        for x in range(size):
            r, g, b, a = pixels[x, y]
            row += bytes((b, g, r, a))
        rows.append(bytes(row))

    mask_stride = ((size + 31) // 32) * 4
    mask = bytearray()
    for y in range(size - 1, -1, -1):
        row = bytearray(mask_stride)
        for x in range(size):
            if pixels[x, y][3] == 0:
                row[x // 8] |= 1 << (7 - (x % 8))
        mask.extend(row)
    return header + b"".join(rows) + bytes(mask)


def png_frame(image: Image.Image, size: int) -> bytes:
    buffer = io.BytesIO()
    image.resize((size, size), Image.Resampling.LANCZOS).save(buffer, format="PNG")
    return buffer.getvalue()


def build_ico(image: Image.Image) -> bytes:
    frames = [(size, dib_frame(image, size)) for size in SIZES]
    frames.append((PNG_SIZE, png_frame(image, PNG_SIZE)))

    out = bytearray(struct.pack("<HHH", 0, 1, len(frames)))
    offset = 6 + 16 * len(frames)
    for size, data in frames:
        dimension = 0 if size == 256 else size
        out += struct.pack("<BBBBHHII", dimension, dimension, 0, 0, 1, 32, len(data), offset)
        offset += len(data)
    for _, data in frames:
        out += data
    return bytes(out)


def main() -> int:
    if len(sys.argv) != 2:
        print(__doc__)
        return 2
    source = sys.argv[1]

    written = 0
    # A list, not a merged dict: the same artwork feeds several destinations.
    for name, destination in list(TARGETS.items()) + list(EXTRA_TARGETS.items()):
        path = os.path.join(source, name + ".png")
        if not os.path.exists(path):
            print(f"missing source: {path}")
            return 1
        with Image.open(path) as image:
            data = build_ico(image.convert("RGBA"))
        with open(destination, "wb") as file:
            file.write(data)
        written += 1
        print(f"wrote {destination} ({len(data)} bytes)")

    print(f"{written} icon(s) written")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
