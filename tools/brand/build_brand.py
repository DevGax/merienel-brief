"""
Genera los recursos de marca de MERIENEL BRIEF (docs/BRAND_IDENTITY.md):
logotipo tipográfico, monograma, favicons e iconos de la web app.

Los textos se convierten a trazos a partir de las fuentes OFL del proyecto (Newsreader, Inter),
así la marca no depende de que la fuente se haya cargado.

Uso (desde la raíz del repositorio, con `npm ci` hecho en frontend/):
    python -m venv .venv-brand && .venv-brand/Scripts/pip install fonttools brotli pillow
    .venv-brand/Scripts/python tools/brand/build_brand.py

Salida: frontend/public/brand/*.svg, frontend/public/favicon.svg, frontend/public/*.png, favicon.ico
"""

from __future__ import annotations

import io
import math
from dataclasses import dataclass
from pathlib import Path

from fontTools.pens.svgPathPen import SVGPathPen
from fontTools.pens.transformPen import TransformPen
from fontTools.ttLib import TTFont
from fontTools.varLib import instancer
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[2]
FONTS = ROOT / "frontend" / "node_modules" / "@fontsource-variable"
PUBLIC = ROOT / "frontend" / "public"
BRAND = PUBLIC / "brand"

INK = "#1C1B19"
PAPER = "#F6F1E7"
ACCENT = "#A8341C"
INK_DARK = "#ECE6D8"
PAPER_DARK = "#14130F"
ACCENT_DARK = "#E2735A"

# Sector de 60°: de las 12 a las 2 en la esfera (diez minutos = un sexto de hora).
SECTOR_START_DEG = -90.0
SECTOR_END_DEG = -30.0


@dataclass
class Face:
    font: TTFont
    upm: int

    @classmethod
    def load(cls, path: Path, axes: dict[str, float]) -> "Face":
        font = TTFont(str(path))
        font = instancer.instantiateVariableFont(font, axes)
        return cls(font, font["head"].unitsPerEm)

    def glyph(self, char: str) -> tuple[str, int]:
        name = self.font.getBestCmap()[ord(char)]
        return name, self.font["hmtx"][name][0]

    def text_path(self, text: str, size: float, x: float, baseline: float, tracking_em: float = 0.0) -> tuple[str, float]:
        """Devuelve (path d, anchura) de `text` a `size` px, con tracking en em."""
        glyphs = self.font.getGlyphSet()
        scale = size / self.upm
        parts: list[str] = []
        cursor = x
        for i, char in enumerate(text):
            name, advance = self.glyph(char)
            pen = SVGPathPen(glyphs, ntos=lambda v: f"{v:.2f}".rstrip("0").rstrip("."))
            glyphs[name].draw(TransformPen(pen, (scale, 0, 0, -scale, cursor, baseline)))
            parts.append(pen.getCommands())
            cursor += advance * scale
            if i < len(text) - 1:
                cursor += tracking_em * size
        return " ".join(parts), cursor - x

    def bounds(self, char: str) -> tuple[int, int, int, int]:
        from fontTools.pens.boundsPen import BoundsPen

        glyphs = self.font.getGlyphSet()
        pen = BoundsPen(glyphs)
        glyphs[self.glyph(char)[0]].draw(pen)
        return pen.bounds  # xMin, yMin, xMax, yMax en unidades de fuente

    def to_ttf_bytes(self) -> bytes:
        buf = io.BytesIO()
        self.font.flavor = None
        self.font.save(buf)
        return buf.getvalue()


def sector_path(cx: float, cy: float, r: float) -> str:
    a0, a1 = math.radians(SECTOR_START_DEG), math.radians(SECTOR_END_DEG)
    x0, y0 = cx + r * math.cos(a0), cy + r * math.sin(a0)
    x1, y1 = cx + r * math.cos(a1), cy + r * math.sin(a1)
    return f"M{cx:.2f} {cy:.2f} L{x0:.2f} {y0:.2f} A{r:.2f} {r:.2f} 0 0 1 {x1:.2f} {y1:.2f} Z"


def monogram_svg(serif: Face, *, size: int = 96, title: str = "MERIENEL BRIEF", themed: bool = False, with_m: bool = True, with_sector: bool = True) -> str:
    c = size / 2
    r = size * 0.44
    stroke = max(1.5, size / 48)
    parts = []
    if with_m:
        m_size = size * 0.62
        x_min, _, x_max, y_max = serif.bounds("M")
        scale = m_size / serif.upm
        width = (x_max - x_min) * scale
        cap = y_max * scale
        x = c - width / 2 - x_min * scale
        baseline = c + cap / 2
        m_path, _ = serif.text_path("M", m_size, x, baseline)
        parts.append(f'<path class="ink" d="{m_path}"/>')
    sector = sector_path(c, c, r)
    style = (
        f".ink{{fill:{INK}}}.ring{{fill:none;stroke:{INK}}}.accent{{fill:{ACCENT}}}"
        f"@media (prefers-color-scheme: dark){{.ink{{fill:{INK_DARK}}}.ring{{stroke:{INK_DARK}}}.accent{{fill:{ACCENT_DARK}}}}}"
        if themed
        else ".ink{fill:currentColor}.ring{fill:none;stroke:currentColor}.accent{fill:var(--c-accent," + ACCENT + ")}"
    )
    return (
        f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {size} {size}" role="img" aria-label="{title}">'
        f"<title>{title}</title><style>{style}</style>"
        + (f'<path class="accent" d="{sector}"/>' if with_sector else "")
        + f'<circle class="ring" cx="{c}" cy="{c}" r="{r:.2f}" stroke-width="{stroke:.2f}"/>'
        + "".join(parts)
        + "</svg>\n"
    )


def wordmark_svg(serif: Face, sans: Face) -> str:
    """Mancheta: MERIENEL en serif con tracking, BRIEF en sans espaciada entre filetes."""
    name_size, brief_size = 64.0, 14.0
    pad = 4.0
    name_path, name_w = serif.text_path("MERIENEL", name_size, pad, 0, tracking_em=0.08)
    _, _, _, cap_units = serif.bounds("M")
    cap = cap_units * name_size / serif.upm
    baseline = pad + cap
    name_path, name_w = serif.text_path("MERIENEL", name_size, pad, baseline, tracking_em=0.08)

    brief_probe, brief_w = sans.text_path("BRIEF", brief_size, 0, 0, tracking_em=0.32)
    _, _, _, brief_cap_units = sans.bounds("B")
    brief_cap = brief_cap_units * brief_size / sans.upm
    gap = 14.0
    brief_baseline = baseline + gap + brief_cap
    brief_x = pad + (name_w - brief_w) / 2
    brief_path, _ = sans.text_path("BRIEF", brief_size, brief_x, brief_baseline, tracking_em=0.32)
    rule_y = brief_baseline - brief_cap / 2
    rule_gap = 12.0
    width = name_w + pad * 2
    height = brief_baseline + pad + 2
    return (
        f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {width:.2f} {height:.2f}" role="img" aria-label="MERIENEL BRIEF">'
        "<title>MERIENEL BRIEF</title>"
        f'<path fill="currentColor" d="{name_path}"/>'
        f'<path fill="currentColor" opacity="0.8" d="{brief_path}"/>'
        f'<path stroke="currentColor" stroke-width="1" opacity="0.6" d="M{pad:.2f} {rule_y:.2f} H{brief_x - rule_gap:.2f} M{brief_x + brief_w + rule_gap:.2f} {rule_y:.2f} H{pad + name_w:.2f}"/>'
        "</svg>\n"
    )


def wordmark_compact_svg(serif: Face, sans: Face) -> str:
    """Versión horizontal para navegación: MERIENEL serif + BRIEF sans pequeño."""
    name_size, brief_size = 28.0, 10.0
    _, _, _, cap_units = serif.bounds("M")
    cap = cap_units * name_size / serif.upm
    baseline = 2 + cap
    name_path, name_w = serif.text_path("MERIENEL", name_size, 0, baseline, tracking_em=0.06)
    brief_path, brief_w = sans.text_path("BRIEF", brief_size, name_w + 10, baseline, tracking_em=0.3)
    width = name_w + 10 + brief_w + 2
    return (
        f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {width:.2f} {baseline + 3:.2f}" role="img" aria-label="MERIENEL BRIEF">'
        "<title>MERIENEL BRIEF</title>"
        f'<path fill="currentColor" d="{name_path}"/>'
        f'<path fill="currentColor" opacity="0.75" d="{brief_path}"/>'
        "</svg>\n"
    )


def raster_icon(serif: Face, px: int, *, with_m: bool, padding: float = 0.0) -> Image.Image:
    """Icono PNG sobre fondo papel, dibujado a 4x y reducido (antialiasing)."""
    s = px * 4
    img = Image.new("RGBA", (s, s), PAPER)
    d = ImageDraw.Draw(img)
    inner = s * (1 - 2 * padding)
    off = s * padding
    c = off + inner / 2
    r = inner * 0.44
    d.pieslice([c - r, c - r, c + r, c + r], SECTOR_START_DEG, SECTOR_END_DEG, fill=ACCENT)
    d.ellipse([c - r, c - r, c + r, c + r], outline=INK, width=max(2, round(inner / 40)))
    if with_m:
        font = ImageFont.truetype(io.BytesIO(serif.to_ttf_bytes()), size=round(inner * 0.62))
        bbox = d.textbbox((0, 0), "M", font=font, anchor="ls")
        w, h = bbox[2] - bbox[0], -bbox[1]
        d.text((c - w / 2 - bbox[0], c + h / 2), "M", font=font, fill=INK, anchor="ls")
    return img.resize((px, px), Image.Resampling.LANCZOS)


def main() -> None:
    serif = Face.load(FONTS / "newsreader" / "files" / "newsreader-latin-standard-normal.woff2", {"wght": 560, "opsz": 72})
    serif_bold = Face.load(FONTS / "newsreader" / "files" / "newsreader-latin-standard-normal.woff2", {"wght": 640, "opsz": 72})
    sans = Face.load(FONTS / "inter" / "files" / "inter-latin-standard-normal.woff2", {"wght": 600, "opsz": 14})

    BRAND.mkdir(parents=True, exist_ok=True)
    (BRAND / "wordmark.svg").write_text(wordmark_svg(serif, sans), encoding="utf-8")
    (BRAND / "wordmark-compact.svg").write_text(wordmark_compact_svg(serif, sans), encoding="utf-8")
    (BRAND / "monogram.svg").write_text(monogram_svg(serif_bold), encoding="utf-8")
    # Variante sin sector para usarla como máscara CSS (el sector se pinta aparte con --c-accent).
    (BRAND / "monogram-mark.svg").write_text(monogram_svg(serif_bold, with_sector=False), encoding="utf-8")
    (PUBLIC / "favicon.svg").write_text(monogram_svg(serif_bold, size=64, themed=True), encoding="utf-8")

    raster_icon(serif_bold, 180, with_m=True, padding=0.08).convert("RGB").save(PUBLIC / "apple-touch-icon.png")
    raster_icon(serif_bold, 192, with_m=True, padding=0.08).save(PUBLIC / "icon-192.png")
    raster_icon(serif_bold, 512, with_m=True, padding=0.08).save(PUBLIC / "icon-512.png")
    # A 16 px se simplifica a círculo + sector (sin "M"), según la guía de marca.
    ico_sizes = [raster_icon(serif_bold, 16, with_m=False), raster_icon(serif_bold, 32, with_m=True), raster_icon(serif_bold, 48, with_m=True)]
    ico_sizes[2].save(PUBLIC / "favicon.ico", sizes=[(16, 16), (32, 32), (48, 48)], append_images=ico_sizes[:2])
    print("Recursos de marca generados en", PUBLIC)


if __name__ == "__main__":
    main()
