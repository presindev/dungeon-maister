#!/usr/bin/env python3
"""Split the pinned SRD 5.2.1 PDF into heading-level section files.

    python3 tools/knowledge/split_srd.py            # writes knowledge/srd/{sections/,index.json,pages.json}

Reads manuals/SRD_CC_v5.2.1.pdf through poppler's `pdftohtml -xml` (font sizes and
positions), rebuilds two-column reading order geometrically, detects the heading
hierarchy from the heading fonts, and writes one markdown file per section.
Deterministic and re-runnable: the output depends only on the PDF and poppler.
Standard library only.
"""
import hashlib
import html
import json
import os
import re
import shutil
import subprocess
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
PDF = os.path.join(ROOT, "manuals", "SRD_CC_v5.2.1.pdf")
OUT = os.path.join(ROOT, "knowledge", "srd")
PINNED_SHA256 = "8974902d109d6e63672d7c490bde9ccf052410503d9cfa768237154fbc5e3d87"
PACK = "srd521"

HEAD_COLOR = "#88191f"
GUTTER = 445          # x that separates the two text columns (page is 891 wide)
COL_BASE = (95, 470)  # left edge of body text in each column
FOOTER_TOP = 1100

# How deep each chapter is split into separate files (1 = chapter, 2 = 27pt, 3 = 21pt, 4 = 18pt).
# Deeper headings stay inside the file as markdown headings.
CHAPTER_DEPTH = {
    "Legal Information": 1,
    "Playing the Game": 4,
    "Character Creation": 3,
    "Classes": 2,
    "Character Origins": 4,
    "Feats": 4,
    "Equipment": 4,
    "Spells": 4,
    "Rules Glossary": 4,
    "Gameplay Toolbox": 4,
    "Magic Items": 4,
    "Monsters": 3,
    "Monsters A–Z": 3,
    "Animals": 3,
}
SKIP_PAGES = {2, 3, 4}  # table of contents and stat block index (navigation, not rules)
STATBLOCK_CHAPTERS = {"Monsters", "Monsters A–Z", "Animals"}


def find_tool(name):
    for d in os.environ.get("PATH", "").split(os.pathsep) + ["/opt/homebrew/bin", "/usr/local/bin"]:
        p = os.path.join(d, name)
        if os.path.isfile(p) and os.access(p, os.X_OK):
            return p
    sys.exit(f"split_srd: {name} (poppler) not found")


# ---------------------------------------------------------------- parsing

class Frag:
    __slots__ = ("top", "left", "width", "height", "size", "family", "color", "runs", "text")

    @property
    def right(self):
        return self.left + self.width

    @property
    def bottom(self):
        return self.top + self.height


TAG = re.compile(r"<(/?)(b|i|a)(?:\s[^>]*)?>")


def parse_runs(inner):
    """inner xml of a <text> element -> [(text, bold, italic)]"""
    runs, pos, b, i = [], 0, False, False
    for m in TAG.finditer(inner):
        if m.start() > pos:
            runs.append((html.unescape(inner[pos:m.start()]), b, i))
        if m.group(2) == "b":
            b = not m.group(1)
        elif m.group(2) == "i":
            i = not m.group(1)
        pos = m.end()
    if pos < len(inner):
        runs.append((html.unescape(inner[pos:]), b, i))
    return runs


def load_pages(xml):
    fonts, pages = {}, {}
    for pm in re.finditer(r'<page number="(\d+)"[^>]*>(.*?)</page>', xml, re.S):
        num, body = int(pm.group(1)), pm.group(2)
        for fm in re.finditer(r'<fontspec id="(\d+)" size="(\d+)" family="([^"]+)" color="([^"]+)"', body):
            fonts[fm.group(1)] = (int(fm.group(2)), fm.group(3).split("+")[-1], fm.group(4))
        frags = []
        for tm in re.finditer(
                r'<text top="(-?\d+)" left="(-?\d+)" width="(\d+)" height="(\d+)" font="(\d+)">(.*?)</text>',
                body, re.S):
            f = Frag()
            f.top, f.left, f.width, f.height = (int(tm.group(k)) for k in (1, 2, 3, 4))
            f.size, f.family, f.color = fonts[tm.group(5)]
            f.runs = parse_runs(tm.group(6))
            f.text = "".join(r[0] for r in f.runs)
            if f.top >= FOOTER_TOP or not f.text.strip():
                continue
            frags.append(f)
        pages[num] = frags
    return pages


# ---------------------------------------------------------------- geometry

def is_tablefont(f):
    return f.family.startswith("GillSans") and f.color == "#231f20" and f.size <= 17


def spanning_bands(frags):
    """Vertical bands occupied by elements that span both columns (wide tables)."""
    bands = []
    for f in frags:
        if is_tablefont(f) and ((f.left < 440 and f.right > 472) or 436 <= f.left < 466):
            bands.append([f.top - 2, f.bottom + 2])
    if not bands:
        return []
    changed = True
    while changed:
        changed = False
        bands.sort()
        merged = [bands[0]]
        for b in bands[1:]:
            if b[0] <= merged[-1][1] + 24:
                merged[-1][1] = max(merged[-1][1], b[1])
            else:
                merged.append(b)
        bands = merged
        for f in frags:
            if not is_tablefont(f):
                continue
            for b in bands:
                if f.top < b[0] and f.bottom >= b[0] - 24:
                    b[0] = f.top
                    changed = True
                elif f.bottom > b[1] and f.top <= b[1] + 24:
                    b[1] = f.bottom
                    changed = True
    return bands


def to_lines(frags):
    """Cluster fragments into text lines (shared top or baseline), left to right."""
    lines = []
    for f in sorted(frags, key=lambda f: (f.top, f.left)):
        for ln in reversed(lines[-4:]):
            g = ln[0]
            if abs(f.top - g.top) <= 4 or abs(f.bottom - g.bottom) <= 3:
                ln.append(f)
                break
        else:
            lines.append([f])
    for ln in lines:
        ln.sort(key=lambda f: f.left)
    lines.sort(key=lambda ln: (min(f.top for f in ln), ln[0].left))
    return lines


def page_regions(num, frags):
    """Yield (kind, lines) in reading order; kind is 'col0', 'col1' or 'span'."""
    if num == 1:
        yield "col0", to_lines(frags)
        return
    bands = spanning_bands(frags)

    def band_of(f):
        for k, b in enumerate(bands):
            if f.top >= b[0] and f.bottom <= b[1]:
                return k
        return None

    cuts = [0] + [b[0] for b in bands] + [10 ** 6]
    spans = {k: [] for k in range(len(bands))}
    segs = {k: ([], []) for k in range(len(bands) + 1)}
    for f in frags:
        k = band_of(f)
        if k is not None:
            spans[k].append(f)
            continue
        seg = max(j for j in range(len(cuts) - 1) if f.top >= cuts[j] or j == 0)
        segs[seg][0 if f.left < GUTTER else 1].append(f)
    for k in range(len(bands) + 1):
        if segs[k][0]:
            yield "col0", to_lines(segs[k][0])
        if segs[k][1]:
            yield "col1", to_lines(segs[k][1])
        if k < len(bands) and spans[k]:
            yield "span", to_lines(spans[k])


# ---------------------------------------------------------------- text rendering

def smart_title(s):
    out = " ".join(w[:1].upper() + w[1:].lower() for w in s.split(" "))
    return re.sub(r"\b(Of|The|And|A|An|In|To|For|With|Or|At|By|On)\b", lambda m: m.group(1).lower(), out[:1].upper() + out[1:])


def render_frags(frags, markup=True):
    """Join fragments of one line (or one table cell) into markdown text."""
    runs = []
    prev = None
    for f in frags:
        if prev is not None and f.left - prev.right > 3 and runs and not runs[-1][0].endswith(" ") \
                and not f.text.startswith(" "):
            runs.append((" ", False, False))
        runs.extend(f.runs)
        prev = f
    merged = []
    for t, b, i in runs:
        if not t.strip():
            b, i = (merged[-1][1], merged[-1][2]) if merged else (False, False)
        if merged and merged[-1][1] == b and merged[-1][2] == i:
            merged[-1][0] += t
        else:
            merged.append([t, b, i])
    out = []
    for t, b, i in merged:
        core = t.strip()
        if not core or not markup:
            out.append(t)
            continue
        mark = ("**" if b else "") + ("*" if i else "")
        lead = t[: len(t) - len(t.lstrip())]
        trail = t[len(t.rstrip()):]
        out.append(lead + mark + core + mark[::-1] + trail)
    s = re.sub(r"[ \t\u00a0]+", " ", "".join(out)).strip()
    if any("SC700" in f.family for f in frags) or (
            any(f.size == 12 and f.family == "GillSans" for f in frags) and any(f.size == 17 for f in frags)):
        s = smart_title(s.replace("*", ""))
    return s


VOCAB = set()
HYPH = set()


def build_vocab(pages):
    for frags in pages.values():
        for f in frags:
            words = re.findall(r"[A-Za-z]+(?:-[A-Za-z]+)*", f.text)
            if f.text.rstrip().endswith("-") and words:
                words = words[:-1]
            for w in words:
                if "-" in w:
                    HYPH.add(w.lower())
                else:
                    VOCAB.add(w.lower())


def _dehyph(m):
    a, b = m.group(1), m.group(2)
    if (a + b).lower() in VOCAB:
        return a + b
    if (a + "-" + b).lower() in HYPH:
        return a + "-" + b
    if b[:1].isupper():
        return a + "-" + b
    return a + b


def join_lines(lines):
    """Join physical lines into one paragraph, undoing line-break hyphenation."""
    s = "\n".join(l for l in lines if l)
    s = re.sub(r"(\*{1,3})\n\1(?=\S)", "\n", s)
    s = re.sub(r"([A-Za-z]+)-\n([A-Za-z]+)", _dehyph, s)
    s = re.sub(r"\s*\n\s*", " ", s)
    return s.strip()


def plain(md):
    return md.replace("*", "")


# ---------------------------------------------------------------- tables

def cells_of(line):
    cells, cur = [], [line[0]]
    for f in line[1:]:
        if f.left - cur[-1].right > 1:
            cells.append(cur)
            cur = [f]
        else:
            cur.append(f)
    cells.append(cur)
    return [(c[0].left, c[-1].right, render_frags(c, markup=False)) for c in cells]


def render_table(lines):
    """lines: table-font lines (header first). Returns markdown table text."""
    def all_bold(ln):
        return all(b or not t.strip() for f in ln for t, b, _ in f.runs)

    n_head = 0
    while n_head < len(lines) and all_bold(lines[n_head]) and n_head < 3:
        n_head += 1
    if n_head == 0:
        n_head = 1
    cols = []  # [left, right, text]
    for ln in lines[:n_head]:
        for l, r, t in cells_of(ln):
            for c in cols:
                if l < c[1] and r > c[0] or abs((l + r) / 2 - (c[0] + c[1]) / 2) < 14:
                    c[0], c[1], c[2] = min(c[0], l), max(c[1], r), (c[2] + " " + t).strip()
                    break
            else:
                cols.append([l, r, t])
    cols.sort()
    body_cells = [cells_of(ln) for ln in lines[n_head:]]
    if body_cells and max(len(c) for c in body_cells) > len(cols):
        # the header was extracted as fewer fragments than there are columns:
        # derive the columns from the body cells' left edges instead
        heads, cols = cols, []
        for l, r, _ in sorted(c for row in body_cells for c in row):
            if cols and l - cols[-1][0] <= 14:
                cols[-1][1] = max(cols[-1][1], r)
            else:
                cols.append([l, r, ""])
        for h in heads:
            k = max((j for j, c in enumerate(cols) if c[0] <= h[0] + 14), default=0)
            cols[k][2] = (cols[k][2] + " " + h[2]).strip()

    def col_index(l, r):
        best, bd = 0, 10 ** 9
        for k, c in enumerate(cols):
            d = min(abs(l - c[0]), abs((l + r) / 2 - (c[0] + c[1]) / 2))
            if l < c[1] and r > c[0]:
                d = min(d, 6)
            if d < bd:
                best, bd = k, d
        return best

    rows, prev_top = [], None
    tops = [min(f.top for f in ln) for ln in lines[n_head:]]
    max_pitch = max([b - a for a, b in zip(tops, tops[1:])] or [0])
    for ln in lines[n_head:]:
        row = [""] * len(cols)
        for l, r, t in cells_of(ln):
            k = col_index(l, r)
            row[k] = (row[k] + " " + t).strip()
        top = min(f.top for f in ln)
        if rows and prev_top is not None and top - prev_top <= 20 and max_pitch >= top - prev_top + 2:
            rows[-1] = [(a + " " + b).strip() for a, b in zip(rows[-1], row)]
        else:
            rows.append(row)
        prev_top = top
    esc = lambda s: s.replace("|", "\\|")
    out = ["| " + " | ".join(esc(c[2]) for c in cols) + " |", "|" + "---|" * len(cols)]
    out += ["| " + " | ".join(esc(c) for c in r) + " |" for r in rows]
    return "\n".join(out)


# ---------------------------------------------------------------- block stream

def heading_level(f, chapter):
    if f.color != HEAD_COLOR or not f.family.startswith("GillSans-SemiBold"):
        return None
    if f.size == 23:
        return 3 if chapter in STATBLOCK_CHAPTERS else 5
    return {39: 1, 27: 2, 21: 3, 18: 4}.get(f.size)


class Builder:
    def __init__(self):
        self.blocks = []       # (kind, page, payload...)  kinds: head, para, table
        self.para = None       # {"lines": [...], "page": n, "list": bool, "quote": bool}
        self.chapter = None
        self.page_lines = {}
        self.deferred = []     # tables/sidebars met mid-paragraph, emitted after it

    def flush(self):
        if self.para and self.para["lines"]:
            text = join_lines(self.para["lines"])
            if self.para["quote"]:
                text = "> " + text
            if text.strip(" >"):
                self.blocks.append(("para", self.para["page"], text, self.para.get("end", self.para["page"])))
        self.para = None
        self.blocks.extend(self.deferred)
        self.deferred = []

    def start(self, page, line, lst=False, quote=False):
        self.flush()
        self.para = {"lines": [line], "page": page, "list": lst, "quote": quote}

    def add(self, page, line, new, lst=False, quote=False):
        if new or self.para is None or self.para["quote"] != quote:
            self.start(page, line, lst, quote)
        else:
            self.para["lines"].append(line)

    def feed_page(self, num, frags):
        plines = self.page_lines.setdefault(num, [])
        for kind, lines in page_regions(num, frags):
            base = COL_BASE[1] if kind == "col1" else COL_BASE[0]
            k = 0
            prev_bottom = None
            cur_right = 10 ** 6
            while k < len(lines):
                ln = lines[k]
                f0 = ln[0]
                top = min(f.top for f in ln)
                gap = None if prev_bottom is None else top - prev_bottom
                prev_bottom = max(f.bottom for f in ln)
                prev_right, cur_right = cur_right, max(f.right for f in ln)
                lvl = heading_level(f0, self.chapter)
                # ---- headings (merge wrapped heading lines)
                if lvl:
                    parts = [render_frags(ln, markup=False)]
                    while k + 1 < len(lines):
                        nx = lines[k + 1]
                        if heading_level(nx[0], self.chapter) == lvl and nx[0].size == f0.size \
                                and min(f.top for f in nx) - top < f0.size * 1.6 and lvl != 3 \
                                or (heading_level(nx[0], self.chapter) == lvl and lvl in (1, 2, 4)
                                    and min(f.top for f in nx) - min(f.top for f in lines[k]) < f0.size * 1.6):
                            parts.append(render_frags(nx, markup=False))
                            k += 1
                        else:
                            break
                    title = re.sub(r"\s+", " ", " ".join(parts)).strip()
                    self.flush()
                    if lvl == 1:
                        self.chapter = title
                    self.blocks.append(("head", num, lvl, title))
                    plines.append(title)
                    k += 1
                    continue
                # ---- tables and sidebars (sans-serif black text)
                if all(is_tablefont(f) for f in ln):
                    j = k
                    while j < len(lines) and all(is_tablefont(f) for f in lines[j]) \
                            and not (j > k and lines[j][0].size == 16) \
                            and not (j > k and min(f.top for f in lines[j]) - max(f.bottom for f in lines[j - 1]) > 30):
                        j += 1
                    block = lines[k:j]
                    mid = self.para is not None and not self.para["quote"] and not re.search(
                        r"[.:!?”)*]$", self.para["lines"][-1].rstrip())
                    if mid:
                        keep, self.blocks = self.blocks, []
                        self.emit_sans(num, block, base, kind, plines)
                        self.deferred.extend(self.blocks)
                        self.blocks = keep
                    else:
                        self.flush()
                        self.emit_sans(num, block, base, kind, plines)
                    prev_bottom = max(f.bottom for f in block[-1])
                    k = j
                    continue
                text = render_frags(ln)
                plines.append(plain(text))
                rel = f0.left - base
                first = f0.text.lstrip()
                # ---- stat block lines
                if f0.family.startswith("Optima") or f0.color in ("#4a0508", "#5a5757", "#8b8989") \
                        or (f0.color == HEAD_COLOR):
                    if f0.color == HEAD_COLOR:
                        self.start(num, "**" + plain(text) + "**")
                        self.flush()
                    elif f0.family.startswith("Optima") and f0.color == "#231f20" \
                            and not f0.runs[0][1] and self.para is not None \
                            and not self.para["quote"]:
                        self.para["lines"].append(text); self.para["end"] = num
                    else:
                        self.start(num, text)
                    k += 1
                    continue
                # ---- body text
                is_item = first.startswith("•") or (f0.runs[0][1] and re.match(r"\d+: ", first))
                indented = f0.text[:1].isspace()
                if is_item:
                    self.start(num, ("- " + text.lstrip("• ").strip()) if first.startswith("•") else text, lst=True)
                elif rel >= 9 and self.para is not None and not self.para["quote"]:
                    self.para["lines"].append(text); self.para["end"] = num
                    self.para["hang"] = True
                elif indented or self.para is None or self.para["quote"] or self.para["list"] \
                        or self.para.get("hang") or (gap is not None and gap > 9) \
                        or (f0.runs[0][1] and (f0.size == 14 or prev_right < base + 290)):
                    self.start(num, text)
                else:
                    self.para["lines"].append(text); self.para["end"] = num
                k += 1
        # paragraphs may continue on the next page; keep self.para open

    def emit_sans(self, num, block, base, kind, plines):
        first = block[0]
        title = None
        if first[0].size == 16:
            title = render_frags(first, markup=False)
            block = block[1:]
            plines.append(title)
        def all_bold(ln):
            return all(b or not t.strip() for f in ln for t, b, _ in f.runs)
        smallcaps = bool(block) and any(f.size == 17 for f in block[0])
        is_table = bool(block) and not smallcaps and (title is not None or kind == "span" or
                                                      (all_bold(block[0]) and len(cells_of(block[0])) > 1))
        if title:
            self.blocks.append(("para", num, "**Table: " + title + "**"))
        if not block:
            return
        if is_table:
            # trailing footnote lines (12pt) are prose
            body = [ln for ln in block if not all(f.size == 12 for f in ln)]
            notes = [ln for ln in block if all(f.size == 12 for f in ln)]
            if body:
                md = render_table(body)
                self.blocks.append(("table", num, md))
                plines.extend(l for l in plain(md).split("\n") if not l.startswith("|---"))
            if notes:
                txt = join_lines([render_frags(ln, markup=False) for ln in notes])
                self.blocks.append(("para", num, txt))
                plines.append(txt)
            return
        # sidebar: small-caps title line(s), then prose
        k = 0
        if smallcaps:
            t = []
            while k < len(block) and any(f.size == 17 for f in block[k]):
                t.append(render_frags(block[k], markup=False))
                k += 1
            title_txt = smart_title(" ".join(t))
            self.blocks.append(("para", num, "> **" + title_txt + "**"))
            plines.append(title_txt)
        para = []
        prev = None
        q = "> " if smallcaps else ""
        for ln in block[k:]:
            text = render_frags(ln)
            plines.append(plain(text))
            rel = ln[0].left - min(f[0].left for f in block[k:])
            starts = text.startswith("•") or (prev is not None and 8 <= rel <= 14) \
                or (prev is not None and min(f.top for f in ln) - max(f.bottom for f in prev) > 8) \
                or (not smallcaps and text.startswith("**"))
            if starts and para:
                self.blocks.append(("para", num, q + join_lines(para)))
                para = []
            para.append(("- " + text.lstrip("• ")) if text.startswith("•") else text)
            prev = ln
        if para:
            self.blocks.append(("para", num, q + join_lines(para)))


# ---------------------------------------------------------------- sections

def slug(s):
    s = s.lower().replace("’", "").replace("'", "")
    s = re.sub(r"[^a-z0-9]+", "-", s).strip("-")
    return s or "x"


def build_sections(blocks):
    sections, stack, used = [], [], set()
    cur = None
    chapter_depth = 1
    for b in blocks:
        if b[0] == "head":
            _, page, lvl, title = b
            if lvl == 1:
                chapter_depth = CHAPTER_DEPTH.get(title, 2)
            if lvl <= chapter_depth:
                while stack and stack[-1][0] >= lvl:
                    stack.pop()
                stack.append((lvl, title))
                path = [t for _, t in stack]
                sid = PACK + ":sec." + ".".join(slug(t) for t in path)
                n = 2
                base_id = sid
                while sid in used:
                    sid = f"{base_id}-{n}"
                    n += 1
                used.add(sid)
                cur = {"id": sid, "title": title, "heading_path": path, "level": lvl,
                       "pdf_page_start": page, "pdf_page_end": page, "body": []}
                sections.append(cur)
            elif cur is not None:
                cur["body"].append((page, "#" * min(lvl + 1, 6) + " " + title))
                cur["pdf_page_end"] = max(cur["pdf_page_end"], page)
            continue
        if cur is None:
            continue
        cur["body"].append((b[1], b[2]))
        if len(b) > 3:
            cur["pdf_page_end"] = max(cur["pdf_page_end"], b[3])
    rehome_tables(sections)
    for s in sections:
        for page, _ in s["body"]:
            s["pdf_page_end"] = max(s["pdf_page_end"], page)
        s["body"] = [t for _, t in s["body"]]
    by_path = {tuple(s["heading_path"]): s for s in sections}
    for s in sections:
        s["children"] = []
    for s in sections:
        parent = by_path.get(tuple(s["heading_path"][:-1]))
        s["parent"] = parent["id"] if parent and parent is not s else None
        if s["parent"]:
            parent["children"].append(s["id"])
    return sections


def rehome_tables(sections):
    """A titled table is laid out where it fits on the page, which may be under a later
    heading. Move it to the nearest section on a neighbouring page whose text refers to
    it by name ("the Travel Terrain table"), unless its own section does."""
    texts = [" ".join(t for _, t in s["body"]) for s in sections]
    for si, s in enumerate(sections):
        k = 0
        while k < len(s["body"]):
            page, text = s["body"][k]
            m = re.match(r"\*\*Table: (.+)\*\*$", text)
            if not m:
                k += 1
                continue
            ref = m.group(1) + " table"
            n = 2 if k + 1 < len(s["body"]) and s["body"][k + 1][1].startswith("|") else 1
            while k + n < len(s["body"]) and s["body"][k + n][1].startswith("*") \
                    and not s["body"][k + n][1].startswith("**"):
                n += 1
            if ref in texts[si]:
                k += n
                continue
            best = None
            for d in sorted(range(-40, 41), key=abs):
                j = si + d
                if d == 0 or j < 0 or j >= len(sections):
                    continue
                o = sections[j]
                if ref in texts[j] and o["pdf_page_start"] - 1 <= page <= max(
                        [o["pdf_page_start"]] + [p for p, _ in o["body"]]) + 1:
                    best = o
                    break
            if best is None:
                k += n
                continue
            best["body"].extend(s["body"][k:k + n])
            del s["body"][k:k + n]


def yaml_str(s):
    return json.dumps(s, ensure_ascii=False)


def write_outputs(sections, page_lines, sha, tool_version):
    sec_dir = os.path.join(OUT, "sections")
    if os.path.isdir(sec_dir):
        shutil.rmtree(sec_dir)
    os.makedirs(sec_dir)
    index = []
    for s in sections:
        fname = s["id"].split(":", 1)[1][len("sec."):] + ".md"
        body = "\n\n".join(s["body"]).strip()
        fm = ["---",
              f"id: {s['id']}",
              f"title: {yaml_str(s['title'])}",
              "heading_path: [" + ", ".join(yaml_str(t) for t in s["heading_path"]) + "]",
              f"pdf_page_start: {s['pdf_page_start']}",
              f"pdf_page_end: {s['pdf_page_end']}",
              "source: SRD_CC_v5.2.1.pdf",
              f"sha256: {sha}",
              "license: CC-BY-4.0",
              "---", "",
              "# " + s["title"], "", ""]
        text = "\n".join(fm) + (body + "\n" if body else "")
        if s["children"]:
            text += "\n" if body else ""
            text += "Subsections: " + "; ".join(s["children"]) + "\n"
        with open(os.path.join(sec_dir, fname), "w", encoding="utf-8") as fh:
            fh.write(text)
        index.append({"id": s["id"], "title": s["title"], "heading_path": s["heading_path"],
                      "file": "sections/" + fname, "pdf_page_start": s["pdf_page_start"],
                      "pdf_page_end": s["pdf_page_end"], "parent": s["parent"],
                      "children": s["children"], "chars": len(body)})
    with open(os.path.join(OUT, "index.json"), "w", encoding="utf-8") as fh:
        json.dump({"pack": PACK, "source": "manuals/SRD_CC_v5.2.1.pdf", "sha256": sha,
                   "license": "CC-BY-4.0", "extractor": "pdftohtml -xml (poppler " + tool_version + ")",
                   "generated_by": "tools/knowledge/split_srd.py", "section_count": len(index),
                   "sections": index}, fh, ensure_ascii=False, indent=1)
        fh.write("\n")
    pages = {str(p): join_lines(lines) for p, lines in sorted(page_lines.items())}
    with open(os.path.join(OUT, "pages.json"), "w", encoding="utf-8") as fh:
        json.dump({"source": "manuals/SRD_CC_v5.2.1.pdf", "sha256": sha,
                   "note": "Reading-order plain text per PDF page (printed page number = PDF page number). "
                           "Used to verify rule-card anchor quotes.", "pages": pages},
                  fh, ensure_ascii=False, indent=0)
        fh.write("\n")


def main():
    with open(PDF, "rb") as fh:
        sha = hashlib.sha256(fh.read()).hexdigest()
    if sha != PINNED_SHA256:
        sys.exit(f"split_srd: {PDF} sha256 {sha} does not match the pinned {PINNED_SHA256}")
    tool = find_tool("pdftohtml")
    ver = subprocess.run([tool, "-v"], capture_output=True, text=True).stderr.split("\n")[0].split()[-1]
    xml = subprocess.run([tool, "-xml", "-i", "-q", "-stdout", PDF], capture_output=True, check=True).stdout
    pages = load_pages(xml.decode("utf-8"))
    build_vocab(pages)
    b = Builder()
    for num in sorted(pages):
        if num in SKIP_PAGES:
            b.flush()
            b.page_lines[num] = [render_frags(ln, markup=False) for ln in to_lines(pages[num])]
            continue
        b.feed_page(num, pages[num])
    b.flush()
    sections = build_sections(b.blocks)
    write_outputs(sections, b.page_lines, sha, ver)
    print(f"split_srd: {len(pages)} pages -> {len(sections)} sections in {os.path.relpath(OUT, ROOT)}/sections")


if __name__ == "__main__":
    main()
