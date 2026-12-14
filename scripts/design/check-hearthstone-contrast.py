#!/usr/bin/env python3
"""Check both Field Journal palettes in the shipped USS, including disabled text."""
from pathlib import Path
import re


def lin(c):
    c /= 255
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4

def lum(h):
    h = h.lstrip("#")
    r, g, b = (int(h[i:i+2], 16) for i in (0, 2, 4))
    return 0.2126 * lin(r) + 0.7152 * lin(g) + 0.0722 * lin(b)

def ratio(fg, bg):
    a, b = lum(fg), lum(bg)
    hi, lo = max(a, b), min(a, b)
    return (hi + 0.05) / (lo + 0.05)


def palette(uss, selector):
    block = re.search(re.escape(selector) + r"\s*\{([^}]*)\}", uss)
    if not block:
        raise ValueError(f"Missing {selector}")
    return dict(re.findall(r"--hs-([\w-]+):\s*(#[a-fA-F0-9]{6});", block[1]))


def main():
    path = Path(__file__).resolve().parents[2] / "Assets/Blockiverse/UI/Styles/Tokens.uss"
    uss = path.read_text(encoding="utf-8")
    pairs = [(fg, bg)
             for fg in ("ink", "ink-soft", "dim", "accent", "moss-text", "oxide-text", "ochre-text")
             for bg in ("panel", "control", "chip", "pressed", "hover")]
    pairs += [("on-accent", "accent"), ("disabled", "muted"), ("ink", "selection")]
    failed = False
    for name, selector in (("Light", ":root"), ("Dark", ".journal-dark")):
        colors = palette(uss, selector)
        readings = [(ratio(colors[f], colors[s]), f, s) for f, s in pairs]
        minimum, ink, paper = min(readings)
        print(f"{name} | {len(pairs)} text pairs | lowest {minimum:.2f}:1 ({ink} on {paper})")
        for value, fg, bg in readings:
            if value < 4.5:
                failed = True
                print(f"FAIL {fg} on {bg} = {value:.2f}:1")
        for meter in ("health", "stamina"):
            if ratio(colors[meter], colors["chip"]) < 3:
                failed = True
                print(f"FAIL {meter} meter below 3:1 on chip")
    return int(failed)


if __name__ == "__main__":
    raise SystemExit(main())
