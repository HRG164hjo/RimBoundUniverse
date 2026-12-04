import html
import pathlib
import re
import sys

source = pathlib.Path(sys.argv[1])
target = pathlib.Path(sys.argv[2])
lines = source.read_text(encoding="utf-8").splitlines()


def inline(text):
    text = html.escape(text, quote=False)
    text = re.sub(r"`([^`]+)`", r"<code>\1</code>", text)
    text = re.sub(r"\*\*([^*]+)\*\*", r"<strong>\1</strong>", text)
    text = re.sub(r"(?<!\*)\*([^*]+)\*(?!\*)", r"<em>\1</em>", text)
    text = re.sub(r"\[([^\]]+)\]\(([^)]+)\)", r'<a href="\2">\1</a>', text)
    return text


def is_table_sep(line):
    cells = [c.strip() for c in line.strip().strip("|").split("|")]
    return bool(cells) and all(re.fullmatch(r":?-{3,}:?", c) for c in cells)


def split_row(line):
    return [c.strip() for c in line.strip().strip("|").split("|")]


blocks = []
toc = []
title = "Starbound 式宇宙模组：方案完善度、可行性与细化设计"
title_seen = False
i = 0
heading_no = 0
while i < len(lines):
    stripped = lines[i].strip()

    if not stripped:
        i += 1
        continue

    if stripped.startswith("# ") and not title_seen:
        title = stripped[2:].strip()
        title_seen = True
        i += 1
        continue

    heading = re.match(r"^(#{1,6})\s+(.*)$", stripped)
    if heading:
        level = min(3, max(1, len(heading.group(1)) - 1))
        text = heading.group(2).strip()
        heading_no += 1
        anchor = "section-%d" % heading_no
        toc.append((level, text, anchor))
        blocks.append('<h%d id="%s">%s</h%d>' % (level, anchor, inline(text), level))
        i += 1
        continue

    if stripped.startswith(">"):
        meta = []
        while i < len(lines) and lines[i].strip().startswith(">"):
            meta.append(lines[i].strip().lstrip(">").strip())
            i += 1
        blocks.append('<p class="meta">%s</p>' % inline(" ｜ ".join(meta)))
        continue

    if re.fullmatch(r"-{3,}", stripped):
        blocks.append("<hr />")
        i += 1
        continue

    if stripped.startswith("```"):
        i += 1
        code = []
        while i < len(lines) and not lines[i].strip().startswith("```"):
            code.append(lines[i])
            i += 1
        if i < len(lines):
            i += 1
        blocks.append("<pre><code>%s</code></pre>" % html.escape("\n".join(code), quote=False))
        continue

    if stripped.startswith("|") and i + 1 < len(lines) and is_table_sep(lines[i + 1]):
        header = split_row(stripped)
        i += 2
        rows = []
        while i < len(lines) and lines[i].strip().startswith("|"):
            rows.append(split_row(lines[i]))
            i += 1
        thead = "".join("<th>%s</th>" % inline(c) for c in header)
        tbody = "".join(
            "<tr>%s</tr>" % "".join("<td>%s</td>" % inline(c) for c in row)
            for row in rows
        )
        blocks.append("<table><thead><tr>%s</tr></thead><tbody>%s</tbody></table>" % (thead, tbody))
        continue

    if re.match(r"^[-*]\s+", stripped):
        items = []
        while i < len(lines) and re.match(r"^[-*]\s+", lines[i].strip()):
            items.append(re.sub(r"^[-*]\s+", "", lines[i].strip()))
            i += 1
        blocks.append("<ul>%s</ul>" % "".join("<li>%s</li>" % inline(x) for x in items))
        continue

    if re.match(r"^\d+\.\s+", stripped):
        items = []
        while i < len(lines) and re.match(r"^\d+\.\s+", lines[i].strip()):
            items.append(re.sub(r"^\d+\.\s+", "", lines[i].strip()))
            i += 1
        blocks.append("<ol>%s</ol>" % "".join("<li>%s</li>" % inline(x) for x in items))
        continue

    para = [stripped]
    i += 1
    while i < len(lines):
        nxt = lines[i].strip()
        if not nxt:
            break
        if nxt.startswith(("#", ">", "```", "|", "- ", "* ", "---")) or re.match(r"^\d+\.\s+", nxt):
            break
        para.append(nxt)
        i += 1
    text = " ".join(para)
    chunks = []
    current = ""
    for sentence in re.split(r"(?<=。)", text):
        if not sentence:
            continue
        if len(current) + len(sentence) > 450 and current:
            chunks.append(current)
            current = sentence
        else:
            current += sentence
    if current:
        chunks.append(current)
    for chunk in chunks:
        blocks.append("<p>%s</p>" % inline(chunk))

toc_html = []
for level, text, anchor in toc:
    indent = " toc-l%d" % level if level > 1 else ""
    toc_html.append('<li class="toc-item%s"><a href="#%s">%s</a></li>' % (indent, anchor, inline(text)))

css = """
:root {
  --color-primary: #1f4e79;
  --color-text: #222222;
  --color-muted: #555555;
  --color-border: #bbbbbb;
  --color-th-bg: #eef3f8;
  --color-pre-bg: #f5f5f5;
  --color-code-bg: #f0f0f0;
  --color-hr: #cccccc;
  --ff-body: "Microsoft YaHei", "微软雅黑", "宋体", sans-serif;
  --ff-code: Consolas, monospace;
  --fs-body: 16px;
  --fs-h1: 22px;
  --fs-h2: 18px;
  --fs-h3: 16px;
  --fs-cover-title: 32pt;
  --fs-cover-sub: 18pt;
  --fs-meta: 14px;
  --fs-code: 13px;
  --fw-bold: 700;
}
@page { margin: 2.2cm 2.4cm; @bottom-center { content: counter(page); } }
@page cover { @bottom-center { content: none; } }
section[role="cover"] { page: cover; }
body { font-family: var(--ff-body); font-size: var(--fs-body); line-height: 1.65; color: var(--color-text); }
p { text-indent: 2em; margin: 0.5em 0; }
p.meta { text-indent: 0; color: var(--color-muted); font-size: var(--fs-meta); }
h1, h2, h3 { color: var(--color-primary); font-weight: var(--fw-bold); text-indent: 0; line-height: 1.35; }
h1 { font-size: var(--fs-h1); margin-top: 1.4em; }
h2 { font-size: var(--fs-h2); margin-top: 1.2em; }
h3 { font-size: var(--fs-h3); margin-top: 1em; }
ul, ol { text-indent: 0; padding-left: 2em; margin: 0.5em 0; }
li { margin: 0.3em 0; }
table { width: 100%; border-collapse: collapse; margin: 1em 0; font-size: var(--fs-body); }
th, td { border: 1px solid var(--color-border); padding: 6px; vertical-align: top; }
th { background-color: var(--color-th-bg); font-weight: var(--fw-bold); }
pre { background-color: var(--color-pre-bg); padding: 10px; font-family: var(--ff-code); font-size: var(--fs-code); white-space: pre-wrap; text-indent: 0; }
code { font-family: var(--ff-code); background-color: var(--color-code-bg); }
hr { border: none; border-top: 1px solid var(--color-hr); margin: 1.5em 0; }
.cover-title { text-align: center; font-size: var(--fs-cover-title); font-weight: var(--fw-bold); color: var(--color-primary); text-indent: 0; margin-top: 5cm; }
.cover-sub { text-align: center; font-size: var(--fs-cover-sub); text-indent: 0; margin-top: 1cm; }
.cover-date { text-align: center; font-size: var(--fs-meta); text-indent: 0; margin-top: 3cm; }
.toc-title { text-align: center; font-size: var(--fs-h1); font-weight: var(--fw-bold); text-indent: 0; margin-bottom: 1em; }
.toc-list { list-style: none; padding-left: 0; }
.toc-item { margin: 0.25em 0; }
.toc-l2 { padding-left: 1.2em; }
.toc-l3 { padding-left: 2.4em; }
"""

doc = """<!DOCTYPE html>
<html lang="zh-CN">
<head>
<meta charset="utf-8" />
<meta name="docx-page-size" content="A4" />
<title>%s</title>
<style>%s</style>
</head>
<body>
<section role="cover">
  <p class="cover-title">%s</p>
  <p class="cover-sub">方案完善度 · 可行性分析 · 细化设计</p>
  <p class="cover-date">v3.9 · 2026-12-04</p>
</section>
<section role="cover">
  <nav class="doc-toc" aria-label="文档目录">
    <p class="toc-title">目录</p>
    <ol class="toc-list">%s</ol>
  </nav>
</section>
<section role="body" data-page-restart="1">
%s
</section>
</body>
</html>
""" % (
    html.escape(title, quote=False),
    css,
    html.escape(title, quote=False),
    "".join(toc_html),
    "\n".join(blocks),
)

target.write_text(doc, encoding="utf-8")
print("wrote", target, "blocks", len(blocks), "headings", len(toc))
