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

# Google Sans Flex from google/fonts/ofl/googlesansflex (OFL), saved as
# build-tools/GoogleSansFlex.ttf. Only digit outlines ship with the watch.
roboto = TTFont(root / "assets/fonts/RobotoFlex-latin.woff2")
google = TTFont(root / "build-tools/GoogleSansFlex.ttf")
profiles = [
    (roboto, lambda t: dict(wght=565+260*t,wdth=90+24*t,opsz=38+32*t)),
    (google, lambda t: dict(wght=500+235*t,wdth=96+5*t,opsz=48,ROND=0)),
    (google, lambda t: dict(wght=625+235*t,wdth=93+12*t,opsz=40,ROND=100)),
    (roboto, lambda t: dict(wght=710+250*t,wdth=43+16*t,opsz=96)),
]
result = bytearray()
for font,axes in profiles:
    scale=2048/font['head'].unitsPerEm
    instances=[font.getGlyphSet(location=axes(i/4)) for i in range(5)]
    for char in "0123456789:":
        for step,glyphs in enumerate(instances):
            glyph=glyphs[font.getBestCmap()[ord(char)]]
            pen=Outline(glyphs)
            glyph.draw(pen)
            if not step:
                types=pen.types
                result.extend(struct.pack("<H",len(types)))
                result.extend(types)
            assert types==pen.types
            result.extend(struct.pack("<H",round(glyph.width*scale)))
            result.extend(struct.pack("<%dh" % len(pen.xy),*(round(v*scale) for v in pen.xy)))
(root / "assets/fonts/Clock.bin").write_bytes(result)
print(len(profiles), "clock styles,",len(result),"bytes")
