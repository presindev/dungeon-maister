#!/usr/bin/env python3
"""Validate the rule cards and compile them for the game.

    python3 tools/knowledge/build_cards.py            # validate + write knowledge/rules/build/{cards.json,report.md}
    python3 tools/knowledge/build_cards.py --check    # validate only; also fails if build/cards.json is stale
    python3 tools/knowledge/build_cards.py --find "verbatim words from the SRD"   # locate page + section id

Fails loudly (exit 1) on: bad front matter, unknown intents or scene tags, dangling `requires`,
routing entries that name missing cards, anchors whose quote is not a verbatim (whitespace- and
typography-normalised) substring of the cited PDF page and of the cited section, rulings that
target nothing. Standard library only. Run tools/knowledge/split_srd.py first.
"""
import hashlib
import json
import os
import re
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SRD = os.path.join(ROOT, "knowledge", "srd")
RULES = os.path.join(ROOT, "knowledge", "rules")
CARDS = os.path.join(RULES, "cards")
BUILD = os.path.join(RULES, "build")
ID_RE = re.compile(r"^srd521:([a-z]+)\.([a-z0-9]+(?:-[a-z0-9]+)*)$")
SECTIONS = [("## Rule", "rule"), ("## The DM decides", "dm_decides"),
            ("## The engine resolves", "engine_resolves"), ("## Common mistakes", "common_mistakes")]
TIERS = ["campaign_house", "expert", "srd_text", "research_provisional"]
SLOTS = ["rule", "dm_decides", "engine_resolves", "common_mistakes", "note", "disable", "new_card"]
MAX_RULE_WORDS = 120
TOKEN_SOFT_MAX = 260   # report only


def norm(s):
    """Normalisation under which an anchor quote must be a substring of the source text."""
    s = s.replace("’", "'").replace("‘", "'").replace("“", '"').replace("”", '"')
    s = s.replace("−", "-").replace("–", "-").replace("\u00a0", " ")
    s = re.sub(r"[*|>#]", " ", s)
    return re.sub(r"\s+", " ", s).strip()


def est_tokens(s):
    return (len(s) + 3) // 4


def load_srd():
    with open(os.path.join(SRD, "index.json"), encoding="utf-8") as fh:
        index = json.load(fh)
    with open(os.path.join(SRD, "pages.json"), encoding="utf-8") as fh:
        pages = {int(k): norm(v) for k, v in json.load(fh)["pages"].items()}
    return index, pages


_section_cache = {}


def section_text(sec):
    if sec["id"] not in _section_cache:
        with open(os.path.join(SRD, sec["file"]), encoding="utf-8") as fh:
            text = fh.read()
        _section_cache[sec["id"]] = norm(text.split("\n---\n", 1)[1])
    return _section_cache[sec["id"]]


def find_quote(quote, index, pages, page=None):
    """-> [(page, section_id)] where the quote occurs."""
    q = norm(quote)
    hits = []
    for p in ([page] if page else sorted(pages)):
        if q in pages.get(p, ""):
            secs = [s for s in index["sections"]
                    if s["pdf_page_start"] <= p <= s["pdf_page_end"] and q in section_text(s)]
            secs.sort(key=lambda s: len(section_text(s)))
            hits.append((p, secs[0]["id"] if secs else None))
    return hits


def parse_scalar(v):
    v = v.strip()
    if v.startswith('"'):
        return json.loads(v)
    if v.startswith("["):
        inner = v[1:-1].strip()
        return [x.strip() for x in inner.split(",") if x.strip()] if inner else []
    if re.fullmatch(r"-?\d+", v):
        return int(v)
    return v


def parse_card(path):
    with open(path, encoding="utf-8") as fh:
        text = fh.read()
    if not text.startswith("---\n") or "\n---\n" not in text[4:]:
        raise ValueError("missing front matter")
    fm_text, body = text[4:].split("\n---\n", 1)
    fm, cur_list, cur_item = {}, None, None
    for raw in fm_text.split("\n"):
        if not raw.strip() or raw.lstrip().startswith("#"):
            continue
        m = re.match(r"^([a-z_]+):\s*(.*)$", raw)
        if m:
            key, val = m.group(1), m.group(2)
            if val == "":
                cur_list = fm.setdefault(key, [])
            else:
                fm[key] = parse_scalar(val)
                cur_list = None
            cur_item = None
            continue
        m = re.match(r"^\s+(-\s+)?([a-z_]+):\s*(.*)$", raw)
        if m and cur_list is not None:
            if m.group(1):
                cur_item = {}
                cur_list.append(cur_item)
            if cur_item is None:
                raise ValueError(f"bad front matter line: {raw!r}")
            cur_item[m.group(2)] = parse_scalar(m.group(3))
            continue
        raise ValueError(f"bad front matter line: {raw!r}")
    parts = {}
    heads = [h for h, _ in SECTIONS]
    cur = None
    for line in body.split("\n"):
        if line.strip() in heads:
            cur = dict(SECTIONS)[line.strip()]
            parts[cur] = []
        elif line.startswith("## "):
            raise ValueError(f"unexpected section heading {line!r}")
        elif cur:
            parts[cur].append(line)
    for k in list(parts):
        parts[k] = re.sub(r"[ \t]*\n[ \t]*", "\n", "\n".join(parts[k])).strip()
    return fm, parts


def sources_hash(paths):
    h = hashlib.sha256()
    for p in sorted(paths):
        h.update(os.path.basename(p).encode())
        with open(p, "rb") as fh:
            h.update(hashlib.sha256(fh.read().replace(b"\r\n", b"\n")).digest())
    return h.hexdigest()


def main(argv):
    index, pages = load_srd()
    sec_by_id = {s["id"]: s for s in index["sections"]}
    if "--find" in argv:
        q = argv[argv.index("--find") + 1]
        hits = find_quote(q, index, pages)
        for p, sid in hits:
            print(f"page {p}  {sid}")
        if not hits:
            print("not found (quotes must not cross a page break or a section boundary)")
        return 0 if hits else 1

    errors, warnings = [], []
    with open(os.path.join(RULES, "intents.json"), encoding="utf-8") as fh:
        intents_doc = json.load(fh)
    with open(os.path.join(RULES, "routing.json"), encoding="utf-8") as fh:
        routing = json.load(fh)
    intents = {i["id"] for i in intents_doc["intents"]}
    scene_tags = {t["id"] for t in intents_doc["scene_tags"]}

    card_paths = sorted(os.path.join(CARDS, f) for f in os.listdir(CARDS) if f.endswith(".md"))
    cards, n_anchors = {}, 0
    for path in card_paths:
        name = os.path.basename(path)
        try:
            fm, parts = parse_card(path)
        except ValueError as e:
            errors.append(f"{name}: {e}")
            continue
        cid = fm.get("id", "")
        m = ID_RE.match(cid)
        if not m:
            errors.append(f"{name}: bad id {cid!r}")
            continue
        if name != f"{m.group(1)}.{m.group(2)}.md":
            errors.append(f"{name}: file name must be {m.group(1)}.{m.group(2)}.md for id {cid}")
        if cid in cards:
            errors.append(f"{name}: duplicate id {cid}")
        for key in ("title", "intents", "requires", "anchors", "provenance"):
            if key not in fm:
                errors.append(f"{name}: missing front matter key {key!r}")
        for i in fm.get("intents", []):
            if i not in intents:
                errors.append(f"{name}: unknown intent {i!r} (closed list: knowledge/rules/intents.json)")
        for t in fm.get("tags", []):
            if t not in scene_tags:
                errors.append(f"{name}: unknown scene tag {t!r}")
        for _, key in SECTIONS:
            if not parts.get(key):
                errors.append(f"{name}: empty or missing section {key!r}")
        words = len(parts.get("rule", "").split())
        if words > MAX_RULE_WORDS:
            errors.append(f"{name}: Rule section has {words} words (max {MAX_RULE_WORDS})")
        anchors = []
        if not fm.get("anchors"):
            errors.append(f"{name}: at least one anchor is required")
        for a in fm.get("anchors") or []:
            n_anchors += 1
            sid, page, quote = a.get("section"), a.get("page"), a.get("quote", "")
            if sid not in sec_by_id:
                errors.append(f"{name}: anchor section {sid!r} does not exist")
                continue
            sec = sec_by_id[sid]
            if not isinstance(page, int) or not sec["pdf_page_start"] <= page <= sec["pdf_page_end"]:
                errors.append(f"{name}: anchor page {page} outside section {sid} "
                              f"({sec['pdf_page_start']}-{sec['pdf_page_end']})")
                continue
            if len(norm(quote)) < 12:
                errors.append(f"{name}: anchor quote too short: {quote!r}")
            elif norm(quote) not in pages.get(page, ""):
                errors.append(f"{name}: quote not found verbatim on PDF page {page}: {quote!r}")
            elif norm(quote) not in section_text(sec):
                errors.append(f"{name}: quote is on page {page} but not in section {sid}: {quote!r}")
            anchors.append({"section_id": sid, "pdf_page": page, "quote": quote})
        text = "\n".join(parts.get(k, "") for _, k in SECTIONS)
        card = {"id": cid, "title": fm.get("title", ""), "kind": m.group(1),
                "intents": fm.get("intents", []), "tags": fm.get("tags", []),
                "requires": fm.get("requires", []), "aliases": fm.get("aliases", []),
                "anchors": anchors, "provenance": fm.get("provenance", ""),
                "status": fm.get("status", "draft")}
        for _, k in SECTIONS:
            card[k] = parts.get(k, "")
        card["tokens"] = est_tokens(card["title"] + text) + 12
        if card["tokens"] > TOKEN_SOFT_MAX:
            warnings.append(f"{name}: about {card['tokens']} tokens (soft max {TOKEN_SOFT_MAX})")
        if card["provenance"] != "srd-text":
            errors.append(f"{name}: provenance must be srd-text (other guidance belongs in rulings/)")
        cards[cid] = card

    for cid, c in cards.items():
        for r in c["requires"]:
            if r not in cards:
                errors.append(f"{cid}: requires dangling id {r!r}")
            elif r == cid:
                errors.append(f"{cid}: requires itself")
    routed = set()
    for key, route in routing.get("intents", {}).items():
        if key not in intents:
            errors.append(f"routing.json: intent {key!r} is not in the closed list")
        for cid in route.get("always", []) + route.get("also", []):
            if cid not in cards:
                errors.append(f"routing.json: intents.{key} names missing card {cid!r}")
            routed.add(cid)
    for key in sorted(intents - set(routing.get("intents", {}))):
        errors.append(f"routing.json: intent {key!r} has no routing entry")
    for key, ids in routing.get("scene_tags", {}).items():
        if key not in scene_tags:
            errors.append(f"routing.json: scene tag {key!r} is not in the closed list")
        for cid in ids:
            if cid not in cards:
                errors.append(f"routing.json: scene_tags.{key} names missing card {cid!r}")
            routed.add(cid)
    for cid, c in cards.items():
        for i in c["intents"]:
            route = routing.get("intents", {}).get(i, {})
            if cid not in route.get("always", []) + route.get("also", []):
                errors.append(f"{cid}: lists intent {i!r} but routing.json does not route that intent to it")
    fallback = routing.get("miss_fallback")
    for cid in [fallback] + routing.get("miss_fallback_also", []):
        if cid not in cards:
            errors.append(f"routing.json: miss fallback {cid!r} is not a card")
    unrouted = sorted(set(cards) - routed)

    rulings = []
    rdir = os.path.join(RULES, "rulings")
    seen = set()
    for f in sorted(os.listdir(rdir)):
        if not f.endswith(".json"):
            continue
        with open(os.path.join(rdir, f), encoding="utf-8") as fh:
            doc = json.load(fh)
        for r in doc.get("rulings", []):
            rid = r.get("id", "?")
            for key in ("id", "target", "tier", "slot", "text", "author", "date"):
                if key not in r:
                    errors.append(f"rulings/{f}: {rid}: missing {key!r}")
            if rid in seen:
                errors.append(f"rulings/{f}: duplicate ruling id {rid}")
            seen.add(rid)
            if r.get("tier") not in TIERS:
                errors.append(f"rulings/{f}: {rid}: tier must be one of {TIERS}")
            if r.get("slot") not in SLOTS:
                errors.append(f"rulings/{f}: {rid}: slot must be one of {SLOTS}")
            if r.get("slot") != "new_card" and r.get("target") not in cards:
                errors.append(f"rulings/{f}: {rid}: target {r.get('target')!r} is not a card")
            rulings.append((f, r))
    for f, r in rulings:
        if r.get("replaces") and r["replaces"] not in seen:
            errors.append(f"rulings/{f}: {r['id']}: replaces unknown ruling {r['replaces']!r}")

    src_hash = sources_hash(card_paths)
    out = {"pack": "srd521", "source": index["source"], "source_sha256": index["sha256"],
           "license": "CC-BY-4.0", "generated_by": "tools/knowledge/build_cards.py",
           "cards_sha256": src_hash, "card_count": len(cards),
           "cards": [cards[k] for k in sorted(cards)]}
    out_path = os.path.join(BUILD, "cards.json")
    toks = sorted(c["tokens"] for c in cards.values()) or [0]
    report = ["# Rule card build report", "",
              "Generated by `tools/knowledge/build_cards.py`. Do not edit.", "",
              f"- Source: `{index['source']}` sha256 `{index['sha256']}`",
              f"- SRD sections indexed: {len(index['sections'])}",
              f"- Cards: {len(cards)} (cards_sha256 `{src_hash[:16]}…`)",
              f"- Intents: {len(intents)}; scene tags: {len(scene_tags)}",
              f"- Anchors: {n_anchors} checked, "
              f"{n_anchors - sum(1 for e in errors if 'quote' in e or 'anchor' in e)} verified verbatim "
              f"against the cited page and section",
              f"- Card size (estimated tokens, chars/4): min {toks[0]}, median {toks[len(toks) // 2]}, max {toks[-1]}",
              f"- Rulings: {len(rulings)}",
              f"- Cards reachable only by text search or `requires` (not in routing.json): {len(unrouted)}",
              ""]
    if unrouted:
        report += ["## Unrouted cards", ""] + [f"- {c}" for c in unrouted] + [""]
    report += ["## Errors", ""] + ([f"- {e}" for e in errors] or ["None."]) + [""]
    report += ["## Warnings", ""] + ([f"- {w}" for w in warnings] or ["None."]) + [""]
    check = "--check" in argv
    if check:
        try:
            with open(out_path, encoding="utf-8") as fh:
                if json.load(fh) != out:
                    errors.append("build/cards.json is stale: run tools/knowledge/build_cards.py")
        except FileNotFoundError:
            errors.append("build/cards.json is missing: run tools/knowledge/build_cards.py")
    elif not errors:
        os.makedirs(BUILD, exist_ok=True)
        with open(out_path, "w", encoding="utf-8") as fh:
            json.dump(out, fh, ensure_ascii=False, indent=1)
            fh.write("\n")
        with open(os.path.join(BUILD, "report.md"), "w", encoding="utf-8") as fh:
            fh.write("\n".join(report))
    for w in warnings:
        print("warning:", w)
    for e in errors:
        print("ERROR:", e, file=sys.stderr)
    print(f"build_cards: {len(cards)} cards, {n_anchors} anchors, {len(rulings)} rulings, "
          f"{len(errors)} errors, {len(warnings)} warnings" + ("" if errors or check else f" -> {os.path.relpath(out_path, ROOT)}"))
    return 1 if errors else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
