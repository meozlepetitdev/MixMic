"""Regenerate the embedded clock outlines with fonttools and brotli (build-time only)."""
import sys
import struct
from pathlib import Path
root = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(root / "build-tools/fontgen"))
from fontTools.ttLib import TTFont
from fontTools.pens.basePen import BasePen

class Outline(BasePen):
    def __init__(self, glyphs):
        super().__init__(glyphs)
        self.types, self.xy = [], []

    def add(self, kind, point):
        self.types.append(kind)
        self.xy.extend(round(v) for v in point)

    def _moveTo(self, p):
        self.add(0, p)

    def _lineTo(self, p):
        self.add(1, p)

    def _curveToOne(self, a, b, c):
        for p in (a, b, c):
            self.add(3, p)

    def _closePath(self):
        self.types[-1] |= 128

font = TTFont(root / "assets/fonts/RobotoFlex-latin.woff2")
assert {"wght","wdth","opsz"} <= {a.axisTag for a in font["fvar"].axes}
result = bytearray()
for char in "0123456789:":
    for step in range(5):
        t = step / 4
        glyphs = font.getGlyphSet(location={"wght":565+260*t,"wdth":90+24*t,"opsz":38+32*t})
        glyph = glyphs[font.getBestCmap()[ord(char)]]
        pen = Outline(glyphs)
        glyph.draw(pen)
        if not step:
            types = pen.types
            result.extend(struct.pack("<H",len(types)))
            result.extend(types)
        assert types == pen.types
        result.extend(struct.pack("<H",round(glyph.width)))
        result.extend(struct.pack("<%dh" % len(pen.xy),*pen.xy))
(root / "assets/fonts/Clock.bin").write_bytes(result)
print("11 Roboto Flex glyphs, 5 axis positions each,", len(result), "bytes")
