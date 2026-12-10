// Minimal Markdown -> HTML for docs/USER_GUIDE.md: headings, paragraphs, tables,
// images, blockquotes, lists, fenced code, hr, inline bold/italic/code/links.
const fs = require("fs");
const [src, out, base] = process.argv.slice(2);
const md = fs.readFileSync(src, "utf8").replace(/\r\n/g, "\n");
const esc = (s) => s.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;");
const slug = (t) => t.toLowerCase().replace(/<[^>]+>/g, "").replace(/[*`]/g, "").replace(/[^\w\s-]/g, "").trim().replace(/\s/g, "-");
function inline(t) {
  const codes = [];
  t = t.replace(/`([^`]+)`/g, (_, c) => { codes.push(`<code>${esc(c)}</code>`); return `\u0000${codes.length - 1}\u0000`; });
  t = esc(t);
  t = t.replace(/!\[([^\]]*)\]\(([^)]+)\)/g, '<img alt="$1" src="$2">');
  t = t.replace(/\[([^\]]+)\]\(([^)]+)\)/g, '<a href="$2">$1</a>');
  t = t.replace(/\*\*([^*]+)\*\*/g, "<strong>$1</strong>");
  t = t.replace(/(^|[^\w*])\*([^*\n]+)\*(?!\w)/g, "$1<em>$2</em>");
  return t.replace(/\u0000(\d+)\u0000/g, (_, i) => codes[+i]);
}
function render(lines) {
  let html = "", i = 0;
  const isTableRow = (l) => /^\s*\|.*\|\s*$/.test(l);
  while (i < lines.length) {
    const l = lines[i];
    if (/^\s*$/.test(l)) { i++; continue; }
    if (/^```/.test(l)) { const buf = []; i++; while (i < lines.length && !/^```/.test(lines[i])) buf.push(lines[i++]); i++; html += `<pre><code>${esc(buf.join("\n"))}</code></pre>\n`; continue; }
    if (/^---+\s*$/.test(l)) { html += "<hr>\n"; i++; continue; }
    const h = l.match(/^(#{1,6})\s+(.*)$/);
    if (h) { const n = h[1].length, txt = inline(h[2]); html += `<h${n} id="${slug(h[2])}">${txt}</h${n}>\n`; i++; continue; }
    if (/^>/.test(l)) { const buf = []; while (i < lines.length && /^>/.test(lines[i])) buf.push(lines[i++].replace(/^> ?/, "")); html += `<blockquote>${render(buf)}</blockquote>\n`; continue; }
    if (isTableRow(l) && i + 1 < lines.length && /^\s*\|[\s:|-]+\|\s*$/.test(lines[i + 1])) {
      const cells = (r) => r.trim().replace(/^\||\|$/g, "").split("|").map((c) => c.trim());
      let t = "<table><thead><tr>" + cells(l).map((c) => `<th>${inline(c)}</th>`).join("") + "</tr></thead><tbody>";
      i += 2;
      while (i < lines.length && isTableRow(lines[i])) t += "<tr>" + cells(lines[i++]).map((c) => `<td>${inline(c)}</td>`).join("") + "</tr>";
      html += t + "</tbody></table>\n"; continue;
    }
    const li = /^(\s*)(\d+\.|[-*])\s+/;
    if (li.test(l)) {
      const ordered = /^\s*\d+\./.test(l); const items = [];
      while (i < lines.length && (li.test(lines[i]) || (/^\s{2,}\S/.test(lines[i]) && items.length))) {
        if (li.test(lines[i])) items.push(lines[i].replace(li, "")); else items[items.length - 1] += " " + lines[i].trim();
        i++;
      }
      const tag = ordered ? "ol" : "ul";
      html += `<${tag}>` + items.map((x) => `<li>${inline(x)}</li>`).join("") + `</${tag}>\n`; continue;
    }
    const buf = [];
    while (i < lines.length && !/^\s*$/.test(lines[i]) && !/^(#|>|```|\s*\||---+\s*$)/.test(lines[i]) && !li.test(lines[i])) buf.push(lines[i++]);
    const p = inline(buf.join(" "));
    html += /^<img [^>]+>$/.test(p) ? `<p class="figure">${p}</p>\n` : `<p>${p}</p>\n`;
  }
  return html;
}
const title = (md.match(/^#\s+(.*)$/m) || [, "User guide"])[1];
const css = `
@page { size: A4; margin: 16mm 14mm; }
body { font-family: "Segoe UI", Arial, sans-serif; font-size: 10.5pt; line-height: 1.45; color: #1d2433; }
h1 { font-size: 20pt; margin: 0 0 8px; padding-top: 4px; border-bottom: 2px solid #2f5bea; page-break-before: always; }
h1:first-of-type { page-break-before: auto; }
h2 { font-size: 14pt; margin: 20px 0 6px; color: #23345e; page-break-after: avoid; }
h3 { font-size: 11.5pt; margin: 14px 0 4px; page-break-after: avoid; }
table { border-collapse: collapse; width: 100%; margin: 8px 0 12px; font-size: 9.5pt; page-break-inside: auto; }
th, td { border: 1px solid #d5dbe6; padding: 4px 7px; text-align: left; vertical-align: top; }
th { background: #eef2fa; }
tr { page-break-inside: avoid; }
img { max-width: 100%; border: 1px solid #d5dbe6; border-radius: 4px; }
p.figure { text-align: center; page-break-inside: avoid; }
blockquote { margin: 10px 0; padding: 6px 12px; background: #f4f7fd; border-left: 4px solid #2f5bea; page-break-inside: avoid; }
blockquote h3 { margin-top: 4px; }
code { font-family: Consolas, monospace; background: #f0f2f6; padding: 0 3px; border-radius: 3px; font-size: 9.5pt; }
pre { background: #f0f2f6; padding: 8px 10px; border-radius: 4px; }
hr { border: 0; border-top: 1px solid #d5dbe6; margin: 18px 0; }
a { color: #2f5bea; text-decoration: none; }`;
fs.writeFileSync(out, `<!doctype html><html><head><meta charset="utf-8"><base href="${base}"><title>${esc(title)}</title><style>${css}</style></head><body>${render(md.split("\n"))}</body></html>`);
console.log("ok");
