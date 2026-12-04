import html
import re
import sys

src, dst = sys.argv[1], sys.argv[2]
with open(src, 'r', encoding='utf-8') as f:
    lines = f.read().splitlines()

def inline(s):
    s = html.escape(s, quote=False)
    s = re.sub(r'`([^`]+)`', r'<code>\1</code>', s)
    s = re.sub(r'\*\*([^*]+)\*\*', r'<strong>\1</strong>', s)
    return s

title = 'Starbound 式宇宙模组：方案完善度、可行性与细化设计'
out = []
toc = []
i = 0
h1_count = 0
h2_count = 0

while i < len(lines):
    line = lines[i].rstrip()
    if not line.strip():
        i += 1
        continue
    if line.startswith('# '):
        title = line[2:].strip()
        i += 1
        continue
    if line.startswith('> '):
        buf = []
        while i < len(lines) and lines[i].startswith('> '):
            buf.append(lines[i][2:].strip())
            i += 1
        out.append('<p class="meta">' + inline(' ｜ '.join(buf)) + '</p>')
        continue
    if line.strip() == '---':
        i += 1
        continue
    if line.startswith('```'):
        lang = line[3:].strip()
        i += 1
        buf = []
        while i < len(lines) and not lines[i].startswith('```'):
            buf.append(html.escape(lines[i], quote=False))
            i += 1
        i += 1
        out.append('<pre><code class="lang-' + html.escape(lang) + '">' + '\n'.join(buf) + '</code></pre>')
        continue
    if line.startswith('## '):
        h1_count += 1
        h2_count = 0
        hid = 'section-%d' % h1_count
        text = line[3:].strip()
        out.append('<h1 id="%s">%s</h1>' % (hid, inline(text)))
        toc.append((1, hid, text))
        i += 1
        continue
    if line.startswith('### '):
        h2_count += 1
        hid = 'section-%d-%d' % (h1_count, h2_count)
        text = line[4:].strip()
        out.append('<h2 id="%s">%s</h2>' % (hid, inline(text)))
        toc.append((2, hid, text))
        i += 1
        continue
    if line.startswith('#### '):
        out.append('<h3>' + inline(line[5:].strip()) + '</h3>')
        i += 1
        continue
    if line.lstrip().startswith('|') and i + 1 < len(lines) and re.match(r'^\s*\|[\s:\-|]+\|\s*$', lines[i + 1]):
        header = [c.strip() for c in line.strip().strip('|').split('|')]
        i += 2
        rows = []
        while i < len(lines) and lines[i].lstrip().startswith('|'):
            rows.append([c.strip() for c in lines[i].strip().strip('|').split('|')])
            i += 1
        tbl = ['<table class="data-table"><thead><tr>']
        for c in header:
            tbl.append('<th>' + inline(c) + '</th>')
        tbl.append('</tr></thead><tbody>')
        for r in rows:
            tbl.append('<tr>')
            for c in r:
                tbl.append('<td>' + inline(c) + '</td>')
            tbl.append('</tr>')
        tbl.append('</tbody></table>')
        out.append(''.join(tbl))
        continue
    if re.match(r'^\s*[-*] ', line):
        items = []
        while i < len(lines) and re.match(r'^\s*[-*] ', lines[i]):
            items.append(re.sub(r'^\s*[-*] ', '', lines[i]))
            i += 1
        out.append('<ul>' + ''.join('<li>' + inline(x) + '</li>' for x in items) + '</ul>')
        continue
    if re.match(r'^\s*\d+\. ', line):
        items = []
        while i < len(lines) and re.match(r'^\s*\d+\. ', lines[i]):
            items.append(re.sub(r'^\s*\d+\. ', '', lines[i]))
            i += 1
        out.append('<ol>' + ''.join('<li>' + inline(x) + '</li>' for x in items) + '</ol>')
        continue
    buf = [line]
    i += 1
    while i < len(lines) and lines[i].strip() and not lines[i].startswith(('#', '> ', '```', '|')) and not re.match(r'^\s*([-*] |\d+\. )', lines[i]) and lines[i].strip() != '---':
        buf.append(lines[i].strip())
        i += 1
    out.append('<p>' + inline(' '.join(buf)) + '</p>')

toc_html = []
for lvl, hid, text in toc:
    toc_html.append('<li><a href="#%s">%s</a></li>' % (hid, inline(text)))
# nest level-2 entries under preceding level-1
nested = []
cur = None
for lvl, hid, text in toc:
    item = '<li><a href="#%s">%s</a></li>' % (hid, inline(text))
    if lvl == 1:
        if cur:
            nested.append(cur)
        cur = item
        nested.append('__H1__' + item)
    else:
        nested.append(item)
toc_list = []
buf = []
for entry in nested:
    if entry.startswith('__H1__'):
        if buf:
            toc_list.append('<ol>' + ''.join(buf) + '</ol>')
            buf = []
        toc_list.append(entry[6:])
    else:
        buf.append(entry)
if buf:
    toc_list.append('<ol>' + ''.join(buf) + '</ol>')
# fix: wrap nested ol inside its parent li
raw = []
parent = None
for lvl, hid, text in toc:
    item = '<li><a href="#%s">%s</a>' % (hid, inline(text))
    if lvl == 1:
        if parent:
            raw.append(parent + '</li>')
        parent = item
    else:
        parent += item + '</li>'
if parent:
    raw.append(parent + '</li>')
toc_final = '<ol class="toc-list">' + ''.join(raw) + '</ol>'

css = """
:root {
  --ff-body: "SimSun", "宋体", serif;
  --ff-heading: "SimHei", "黑体", sans-serif;
  --ff-mono: Consolas, monospace;
  --fs-body: 12pt;
  --fs-h1: 18pt;
  --fs-h2: 15pt;
  --fs-h3: 13pt;
  --fs-cover-title: 28pt;
  --fs-meta: 10pt;
  --lh-body: 1.7;
  --fw-bold: 700;
  --color-primary: #1565C0;
  --color-text: #212121;
  --color-muted: #616161;
  --color-border: #D5DCE4;
  --color-bg: #F3F6FA;
  --spacing-paragraph: 0.7em;
  --spacing-section: 1.6em;
  --page-content-width: 15.6cm;
  --indent-body: 2em;
  --indent-none: 0;
  --align-center: center;
  --align-left: left;
  --padding-cell: 5px;
  --border-thin: 1px solid #D5DCE4;
  --display-block: block;
  --list-none: none;
  --margin-zero: 0;
}
@page { margin: 2.2cm 2.2cm 2cm 2.2cm; @bottom-center { content: counter(page); } }
@page cover { @bottom-center { content: none; } }
section[role="cover"] { page: cover; }
body { font-family: var(--ff-body); font-size: var(--fs-body); color: var(--color-text); line-height: var(--lh-body); max-width: var(--page-content-width); margin-left: auto; margin-right: auto; }
p { font-family: var(--ff-body); font-size: var(--fs-body); text-align: justify; text-indent: var(--indent-body); margin-bottom: var(--spacing-paragraph); }
h1 { font-family: var(--ff-heading); font-size: var(--fs-h1); font-weight: var(--fw-bold); color: var(--color-primary); text-align: var(--align-left); text-indent: var(--indent-none); margin-top: var(--spacing-section); margin-bottom: var(--spacing-paragraph); }
h2 { font-family: var(--ff-heading); font-size: var(--fs-h2); font-weight: var(--fw-bold); color: var(--color-primary); text-align: var(--align-left); text-indent: var(--indent-none); margin-top: var(--spacing-section); margin-bottom: var(--spacing-paragraph); }
h3 { font-family: var(--ff-heading); font-size: var(--fs-h3); font-weight: var(--fw-bold); text-align: var(--align-left); text-indent: var(--indent-none); margin-top: var(--spacing-paragraph); }
ul, ol { margin-top: var(--spacing-paragraph); margin-bottom: var(--spacing-paragraph); padding-left: var(--indent-body); }
li { font-family: var(--ff-body); font-size: var(--fs-body); text-indent: var(--indent-none); margin-bottom: var(--spacing-paragraph); }
code { font-family: var(--ff-mono); font-size: var(--fs-body); }
pre { font-family: var(--ff-mono); font-size: var(--fs-body); background-color: var(--color-bg); padding: var(--spacing-paragraph); text-indent: var(--indent-none); }
pre code { font-family: var(--ff-mono); }
table { border-collapse: collapse; width: 100%; margin-top: var(--spacing-paragraph); margin-bottom: var(--spacing-paragraph); }
th, td { border: var(--border-thin); padding: var(--padding-cell); font-family: var(--ff-body); font-size: var(--fs-body); text-align: var(--align-left); text-indent: var(--indent-none); vertical-align: top; }
th { font-family: var(--ff-heading); font-weight: var(--fw-bold); background-color: var(--color-bg); }
.cover-title { font-family: var(--ff-heading); font-size: var(--fs-cover-title); font-weight: var(--fw-bold); text-align: var(--align-center); text-indent: var(--indent-none); margin-top: var(--spacing-section); }
.cover-subtitle { font-family: var(--ff-body); font-size: var(--fs-h2); text-align: var(--align-center); text-indent: var(--indent-none); color: var(--color-muted); }
.cover-meta { font-family: var(--ff-body); font-size: var(--fs-meta); text-align: var(--align-center); text-indent: var(--indent-none); color: var(--color-muted); }
p.meta { font-size: var(--fs-meta); color: var(--color-muted); text-indent: var(--indent-none); }
.toc-title { font-family: var(--ff-heading); font-size: var(--fs-h1); font-weight: var(--fw-bold); text-align: var(--align-center); text-indent: var(--indent-none); }
.toc-list, .toc-list ol, .toc-list ul { list-style: var(--list-none); }
.toc-list li { font-size: var(--fs-body); }
.toc-list a { color: var(--color-text); }
"""

parts = []
parts.append('<!DOCTYPE html>\n<html lang="zh-CN">\n<head>\n<meta charset="utf-8">\n<meta name="docx-page-size" content="A4">\n<title>' + html.escape(title) + '</title>\n<style>' + css + '</style>\n</head>\n<body>')
parts.append('<section role="cover">')
parts.append('<p class="cover-title">' + html.escape(title) + '</p>')
parts.append('<p class="cover-subtitle">完善度评估 · 可行性分析 · 细化设计</p>')
parts.append('<p class="cover-meta">RimWorld 1.7.5028 rev48　｜　2026-12-03</p>')
parts.append('</section>')
parts.append('<section role="cover">')
parts.append('<nav class="doc-toc" aria-label="文档目录"><p class="toc-title">目录</p>' + toc_final + '</nav>')
parts.append('</section>')
parts.append('<section role="body" data-page-restart="1">')
parts.extend(out)
parts.append('</section>')
parts.append('</body>\n</html>')

with open(dst, 'w', encoding='utf-8') as f:
    f.write('\n'.join(parts))
print('OK', len(out), 'blocks', len(toc), 'toc entries')
