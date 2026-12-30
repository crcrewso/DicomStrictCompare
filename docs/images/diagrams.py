"""Draws the Comparison page's two diagrams. Run after changing this file: python docs/images/diagrams.py"""
from math import hypot, tanh
from pathlib import Path

REFERENCE, EVALUATED, INK, SOFT, FAINT = "#257de0", "#f47230", "#191919", "#666666", "#d9d9d9"
STYLE = "font-family:Lato,'Helvetica Neue',Arial,sans-serif;font-size:14px"


def text(x, y, s, anchor="start", colour=INK, extra=""):
    return f'<text x="{x:.1f}" y="{y:.1f}" text-anchor="{anchor}" fill="{colour}" {extra}>{s}</text>'


def line(x1, y1, x2, y2, colour=SOFT, width=1, extra=""):
    return f'<line x1="{x1:.1f}" y1="{y1:.1f}" x2="{x2:.1f}" y2="{y2:.1f}" stroke="{colour}" stroke-width="{width}" {extra}/>'


def dot(x, y, colour, r=5.5):
    return f'<circle cx="{x:.1f}" cy="{y:.1f}" r="{r}" fill="{colour}" stroke="#fff" stroke-width="2"/>'


def cross(x, y, colour):
    return line(x - 5, y - 5, x + 5, y + 5, colour, 3) + line(x - 5, y + 5, x + 5, y - 5, colour, 3)


def curve(points, colour):
    return f'<polyline points="{" ".join(f"{x:.1f},{y:.1f}" for x, y in points)}" fill="none" stroke="{colour}" stroke-width="2.5"/>'


def span(a, b, n=200):
    return [a + (b - a) * i / n for i in range(n + 1)]


def save(name, title, width, height, parts):
    head = f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {width} {height}" width="{width}" height="{height}" role="img" style="{STYLE}">'
    arrow = (f'<defs><marker id="a" viewBox="0 0 8 8" refX="7" refY="4" markerWidth="7" markerHeight="7" orient="auto-start-reverse">'
             f'<path d="M0,0 L8,4 L0,8 z" fill="{INK}"/></marker></defs>')
    body = "\n".join([head, f"<title>{title}</title>", arrow, f'<rect width="{width}" height="{height}" fill="#fff"/>', *parts, "</svg>\n"])
    (Path(__file__).parent / name).write_text(body, encoding="utf-8", newline="\n")


BOLD, BOTH_ENDS = 'font-weight="bold"', 'marker-start="url(#a)" marker-end="url(#a)"'


def strict():
    # Left: the point and the six places. Right: the same test along one axis.
    out = [text(20, 26, "1. Where the reference is read", extra=BOLD), text(330, 26, "2. What passes at r, along one axis", extra=BOLD)]
    cx, cy, arm = 145, 175, 88
    for name, dx, dy in (("x", 1, 0), ("y", 0.62, -0.5), ("z", 0, -1)):
        for sign, word in ((1, "+"), (-1, "−")):
            x, y = cx + sign * dx * arm, cy + sign * dy * arm
            out += [line(cx, cy, x, y, SOFT, 1.5), dot(x, y, REFERENCE)]
            lx, ly = x + sign * (16 if name != "z" else 0), y + (5 if name != "z" else -12 if sign > 0 else 22)
            out.append(text(lx, ly, word + name, "middle"))
    out += [dot(cx, cy, INK), text(cx - 12, cy - 9, "r", "middle", extra='font-style="italic"')]
    out += [line(cx + 3, cy + 16, cx + arm, cy + 16, INK, 1, BOTH_ENDS), text(cx + arm / 2 + 4, cy + 33, "DTA mm", "middle")]

    left, base, per_x, per_dose, r = 350, 296, 17.5, 2.3, 9
    dose = lambda x: 50 * (1 - tanh((x - r) / 6))
    px, py = lambda x: left + x * per_x, lambda d: base - d * per_dose
    allowed, dta, at = 8, 3, px(r)
    low, high = dose(r + dta), dose(r - dta)
    out += [line(left, base, px(22), base), line(left, base, left, py(104)), text(px(22), base + 20, "distance", "end", SOFT)]
    out.append(text(left - 10, py(52), "dose", "middle", SOFT, f'transform="rotate(-90 {left - 10} {py(52):.1f})"'))
    out.append(f'<rect x="{at - 11:.1f}" y="{py(high):.1f}" width="22" height="{(high - low) * per_dose:.1f}" fill="#cce3fd"/>')
    out.append(f'<rect x="{at - 11:.1f}" y="{py(50 + allowed):.1f}" width="22" height="{2 * allowed * per_dose:.1f}" fill="#84b9f3"/>')
    for x, d in ((r - dta, high), (r + dta, low)):
        out += [line(px(x), py(d), at, py(d), REFERENCE, 1.2, 'stroke-dasharray="4 3"'), line(px(x), py(d), px(x), base, FAINT)]
    out += [line(at, py(low), at, base, FAINT), curve([(px(x), py(dose(x))) for x in span(0, 22)], REFERENCE)]
    out += [dot(px(r - dta), py(high), REFERENCE), dot(px(r + dta), py(low), REFERENCE)]
    out += [text(px(r - dta), base + 18, "−DTA", "middle"), text(at, base + 18, "r", "middle", extra='font-style="italic"'), text(px(r + dta), base + 18, "+DTA", "middle")]
    for d, words in ((88, "fails: outside both"), (67, "passes: between the lowest and highest"), (54.5, "passes: within the dose difference")):
        out += [cross(at, py(d), EVALUATED) if d == 88 else dot(at, py(d), EVALUATED), line(at + 9, py(d), at + 26, py(d), SOFT), text(at + 31, py(d) + 5, words)]
    out += [line(20, 348, 44, 348, REFERENCE, 2.5), dot(32, 348, REFERENCE), text(52, 353, "reference dose"),
            dot(178, 348, EVALUATED), cross(196, 348, EVALUATED), text(210, 353, "evaluated dose at r: three examples"),
            '<rect x="452" y="341" width="14" height="14" fill="#84b9f3"/>', text(472, 353, "dose difference"),
            '<rect x="590" y="341" width="14" height="14" fill="#cce3fd"/>', text(610, 353, "lowest to highest")]
    save("strict-test.svg", "The strict test: the six places read in the reference dose, and which evaluated doses pass", 800, 370, out)


def gamma():
    out, unit = [], 66
    for cx, start, heading, verdict in ((190, 0.62, "Passes", "the evaluated dose comes inside the circle"), (570, 1.62, "Fails", "it stays outside")):
        cy = 190
        dose = lambda x: start - 0.42 * x + 0.05 * x * x
        px, py = lambda x: cx + x * unit, lambda d: cy - d * unit
        s = min(span(-2, 2, 4000), key=lambda x: hypot(x, dose(x)))
        value = hypot(s, dose(s))
        out += [text(cx - 170, 26, heading, extra=BOLD), text(cx - 170 + 8 * len(heading) + 8, 26, verdict, colour=SOFT)]
        out += [line(cx - 165, 330, cx + 165, 330), line(cx - 165, 330, cx - 165, 50), text(cx + 165, 350, "distance", "end", SOFT)]
        out.append(text(cx - 175, cy, "dose", "middle", SOFT, f'transform="rotate(-90 {cx - 175} {cy})"'))
        out.append(f'<circle cx="{cx}" cy="{cy}" r="{unit}" fill="#eef5fe" stroke="{REFERENCE}" stroke-width="1.5" stroke-dasharray="5 4"/>')
        out += [line(cx, cy, cx - unit, cy, SOFT), text(cx - unit / 2 - 2, cy + 17, "DTA", "middle")]
        out += [line(cx, cy, cx, cy + unit, SOFT), text(cx + 7, cy + 42, "ΔD")]
        out.append(curve([(px(x), py(dose(x))) for x in span(-2.3, 2.3) if dose(x) < 2.05], EVALUATED))
        out.append(line(cx, cy, px(s), py(dose(s)), INK, 2, 'marker-end="url(#a)"'))
        out += [dot(cx, cy, REFERENCE), dot(px(s), py(dose(s)), EVALUATED)]
        lx, ly = (px(s / 2) + 9, py(dose(s) / 2) + 9) if value < 1 else (px(s) + 12, py(dose(s)) - 8)
        out.append(text(lx, ly, f"γ = {value:.1f}", extra=BOLD))
    out += [dot(28, 380, REFERENCE), text(40, 385, "reference dose at one point"), line(238, 380, 262, 380, EVALUATED, 2.5), text(270, 385, "evaluated dose"),
            dot(392, 380, EVALUATED), text(404, 385, "its nearest place"),
            f'<circle cx="540" cy="380" r="8" fill="#eef5fe" stroke="{REFERENCE}" stroke-width="1.5" stroke-dasharray="4 3"/>', text(554, 385, "γ = 1")]
    save("gamma.svg", "Gamma: the shortest way from the reference point to the evaluated dose, in units of the two criteria", 760, 400, out)


strict()
gamma()
