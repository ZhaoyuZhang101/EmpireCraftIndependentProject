#!/usr/bin/env python3
"""Generate the 核心像素 HUD theme from the EmpireCraft mod's core admin page.

The mod's core admin page (Terminal/host.html) has a pixel look: a dark green-grey ground,
gold regimeFrame panels with cyan corner gems, flat cards with a 1 px line, and square
buttons with a 2 px dark edge and a lighter top line (green primary, red danger).

This script makes that look the fifth HUD theme, .theme-pixel:
  * Frames/Pixel/*.png: one texture for every Frames/Lacquer texture, same size and the
    same nine-slice margins, drawn in the host.html palette. window.png is cut from the
    mod's regimeFrame.png, so it needs the mod repository.
  * EmpireHudPixelTheme.uss: every .theme-lacquer rule of EmpireHudStyle.uss copied with
    .theme-pixel selectors and Pixel textures, the lacquer colours swapped for host.html's,
    then a few hand rules.

Run again after the lacquer rules change:
  python Tools/HudTheme/make_pixel_theme.py [--mod <EmpireCraft mod repository>]
"""
import argparse
import os
import re

from PIL import Image

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
RES = os.path.join(ROOT, "Assets", "EmpireCraft", "UI", "Resources", "EmpireCraft")
OUT = os.path.join(RES, "Frames", "Pixel")


def hexc(h, a=255):
    h = h.lstrip("#")
    return (int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16), a)


# host.html :root
BG, BAR, PANEL, CARD, CARD2, INPUT = "#161916", "#0e100e", "#242924", "#2d332d", "#353c35", "#111311"
LINE, EDGE = "#3c443b", "#0b0d0b"
TEXT, MUTED, GOLD, GOLD_DIM = "#ece4cf", "#9b957f", "#f0c75a", "#a8873a"
GREEN, GREEN_HI, RED, RED_HI, BTN, BTN_HI = "#4f9442", "#73b862", "#c4483b", "#e06d5d", "#394039", "#4b534a"
CLEAR = (0, 0, 0, 0)


def canvas(w, h, fill=CLEAR):
    return Image.new("RGBA", (w, h), fill if isinstance(fill, tuple) else hexc(fill))


def rect(im, x0, y0, x1, y1, c):
    """Fill [x0, x1) x [y0, y1)."""
    c = c if isinstance(c, tuple) else hexc(c)
    for y in range(max(0, y0), min(im.height, y1)):
        for x in range(max(0, x0), min(im.width, x1)):
            im.putpixel((x, y), c)


def ring(im, inset, width, c):
    w, h = im.size
    rect(im, inset, inset, w - inset, inset + width, c)
    rect(im, inset, h - inset - width, w - inset, h - inset, c)
    rect(im, inset, inset, inset + width, h - inset, c)
    rect(im, w - inset - width, inset, w - inset, h - inset, c)


def flat(w, h, fill, border, bw=1):
    im = canvas(w, h, fill)
    ring(im, 0, bw, border)
    return im


def button(face, hi, edge=EDGE, pressed=False):
    """host.html button: 2 px dark edge, 2 px lighter top line (dark when pressed). 16 px,
    sliced 4/4/4/6 by the lacquer rules."""
    im = canvas(16, 16, face)
    ring(im, 0, 2, edge)
    rect(im, 2, 2, 14, 4, EDGE if pressed else hi)
    return im


def badge(colour):
    im = canvas(10, 10, INPUT)
    ring(im, 0, 1, EDGE)
    ring(im, 1, 1, colour)
    return im


def banner(accent):
    """host.html .grp: bar ground, 1 px line, 3 px accent on the left. 48 x 12, sliced 4."""
    im = flat(48, 12, BAR, LINE)
    rect(im, 0, 0, 3, 12, accent)
    return im


def window(mod):
    """regimeFrame.png (36 px, 8 px border) cut down to 24 px: corners and one 8 px piece of
    each edge, the inside filled with the panel colour as host.html's padding-box does."""
    src = Image.open(os.path.join(mod, "Terminal", "host", "regimeFrame.png")).convert("RGBA")
    im = canvas(24, 24, PANEL)
    for oy, sy in ((0, 0), (8, 14), (16, 28)):
        for ox, sx in ((0, 0), (8, 14), (16, 28)):
            if ox == 8 and oy == 8:
                continue
            im.paste(src.crop((sx, sy, sx + 8, sy + 8)), (ox, oy))
    return im


def textures(mod):
    t = {
        "card": flat(36, 36, CARD, LINE),
        "card_gold": flat(36, 36, CARD2, GOLD_DIM),
        "card_dim": flat(36, 36, PANEL, LINE),
        "btn": button(BTN, BTN_HI),
        "btn_pressed": button(BTN, BTN_HI, pressed=True),
        "btn_gold": button("#7c6428", GOLD_DIM),
        "btn_green": button(GREEN, GREEN_HI),
        "btn_red": button(RED, RED_HI),
        "btn_off": button(CARD, CARD2),
        "badge": badge(GOLD_DIM),
        "badge_c": badge("#4fa3b3"),
        "badge_g": badge(GREEN),
        "badge_o": badge("#c98a3a"),
        "badge_r": badge(RED),
        "banner": banner(GOLD),
        "banner_r": banner(RED_HI),
        "fill": canvas(8, 8, (255, 255, 255, 255)),
        "lead": canvas(6, 2, CLEAR),
        "medal": flat(16, 16, INPUT, EDGE, 2),
        "tile": flat(18, 18, CARD, LINE),
        "tile_on": flat(18, 18, CARD2, GOLD),
        "titlebar": canvas(16, 16, BAR),
        "toast": flat(12, 12, BAR, GOLD_DIM),
        "well": flat(12, 12, INPUT, LINE),
        "window": window(mod),
    }
    rect(t["lead"], 0, 0, 3, 2, LINE)
    ring(t["medal"], 2, 1, GOLD_DIM)
    rect(t["titlebar"], 0, 15, 16, 16, LINE)
    return t


# lacquer colour -> host.html colour, inside the copied rules
COLOURS = {
    "rgb(246, 212, 138)": GOLD, "rgb(127, 216, 234)": GREEN_HI, "rgb(138, 122, 106)": "#7d7865",
    "rgb(242, 230, 212)": TEXT, "rgb(203, 184, 162)": MUTED, "rgb(42, 30, 26)": BAR,
    "rgb(21, 16, 14)": INPUT, "rgb(78, 64, 58)": LINE, "rgb(26, 19, 17)": BG,
    "rgb(255, 243, 200)": "#fff6dc", "rgb(106, 90, 80)": "#6d6858", "rgb(29, 22, 19)": "#283028",
}


def rgb(h):
    r, g, b, _ = hexc(h)
    return f"rgb({r}, {g}, {b})"


HAND = """
/* ---------- hand rules (host.html details the lacquer copy has no counterpart for) ---------- */
.theme-pixel .ec-ch { border-bottom-width: 1px; border-bottom-color: var(--ec-line); }
.theme-pixel .ec-ch-title, .theme-pixel .ec-phead-t, .theme-pixel .ec-hud .ec-win-title { -unity-font-style: normal; }
.theme-pixel .ec-hud .ec-win-title, .theme-pixel .ec-hud .ec-phead-t { text-shadow: 2px 2px 0 rgb(0, 0, 0); }
.theme-pixel .ec-hud .ec-on > .ec-label, .theme-pixel .ec-hud .ec-sel > .ec-label { color: var(--ec-gold); }
.theme-pixel .ec-cat.ec-on, .theme-pixel .ec-cat.ec-sel { border-left-width: 3px; border-left-color: var(--ec-gold); }
"""


def theme_uss():
    src = open(os.path.join(RES, "EmpireHudStyle.uss"), encoding="utf-8-sig").read()
    src = re.sub(r"/\*.*?\*/", "", src, flags=re.S)
    out = [
        "/* 核心像素 pixel theme, generated by Tools/HudTheme/make_pixel_theme.py from the",
        "   .theme-lacquer rules of EmpireHudStyle.uss and the mod's core admin page",
        "   (Terminal/host.html). Edit the script, not this file. */",
        "",
    ]
    for sel, body in re.findall(r"([^{}]+)\{([^{}]*)\}", src):
        sels = [s.strip() for s in sel.split(",") if "theme-lacquer" in s]
        if not sels:
            continue
        sels = [s.replace("theme-lacquer", "theme-pixel") for s in sels]
        body = body.replace("Frames/Lacquer/", "Frames/Pixel/")
        for old, new in COLOURS.items():
            body = body.replace(old, rgb(new))
        decls = "; ".join(d.strip() for d in body.split(";") if d.strip())
        out.append(",\n".join(sels) + " { " + decls + "; }")
    return "\n".join(out) + "\n" + HAND


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--mod", default=os.environ.get("EMPIRECRAFT_MOD_REPO",
                                                    r"D:/Application/Steam/steamapps/common/worldbox/Mods/EmpireCraft"))
    a = ap.parse_args()
    os.makedirs(OUT, exist_ok=True)
    lacquer = os.path.join(RES, "Frames", "Lacquer")
    made = textures(a.mod)
    for name, im in made.items():
        ref = Image.open(os.path.join(lacquer, name + ".png"))
        assert ref.size == im.size, (name, ref.size, im.size)
        im.save(os.path.join(OUT, name + ".png"))
    missing = {f[:-4] for f in os.listdir(lacquer) if f.endswith(".png")} - set(made)
    assert not missing, missing
    with open(os.path.join(RES, "EmpireHudPixelTheme.uss"), "w", encoding="utf-8", newline="\n") as f:
        f.write(theme_uss())
    print(f"{len(made)} textures -> {OUT}; EmpireHudPixelTheme.uss written")


if __name__ == "__main__":
    main()
