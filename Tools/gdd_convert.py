"""Confluence 'Word' exports are MIME bundles with one HTML part. This turns them into markdown."""
import email, io, re
from email import policy
from html.parser import HTMLParser


def html_of(path):
    msg = email.message_from_bytes(io.open(path, "rb").read(), policy=policy.default)
    for part in msg.walk():
        if part.get_content_type() == "text/html":
            return part.get_content()
    raise RuntimeError("no html part in " + path)


class Md(HTMLParser):
    def __init__(self):
        super().__init__(convert_charrefs=True)
        self.blocks = []
        self.buf = []
        self.lists = []          # stack of [kind, counter]
        self.skip = 0
        self.pre = False
        self.table = None        # list of rows
        self.row = None
        self.cell = None
        self.prefix = ""
        self.quote = 0

    def flush(self):
        text = "".join(self.buf)
        self.buf = []
        if self.pre:
            if text.strip():
                self.blocks.append("```\n" + text.strip("\n") + "\n```")
            return
        text = re.sub(r"[ \t\r\n ]+", " ", text).strip()
        if not text:
            self.prefix = ""
            return
        line = self.prefix + text
        if self.quote:
            line = "> " + line
        self.blocks.append(line)
        self.prefix = ""

    def handle_starttag(self, tag, attrs):
        a = dict(attrs)
        if tag in ("style", "script", "head", "title"):
            self.skip += 1
            return
        if self.cell is not None:
            if tag == "br":
                self.cell.append(" ")
            return
        if tag in ("h1", "h2", "h3", "h4", "h5", "h6"):
            self.flush()
            self.prefix = "#" * int(tag[1]) + " "
        elif tag in ("p", "div"):
            self.flush()
            cls = a.get("class", "") or ""
            if "panel" in cls or "confluence-information-macro" in cls:
                self.quote += 0
        elif tag == "blockquote":
            self.flush()
            self.quote += 1
        elif tag in ("ul", "ol"):
            self.flush()
            self.lists.append([tag, 0])
        elif tag == "li":
            self.flush()
            depth = max(0, len(self.lists) - 1)
            if self.lists and self.lists[-1][0] == "ol":
                self.lists[-1][1] += 1
                self.prefix = "   " * depth + f"{self.lists[-1][1]}. "
            else:
                self.prefix = "  " * depth + "- "
        elif tag == "pre":
            self.flush()
            self.pre = True
        elif tag == "br":
            if self.pre:
                self.buf.append("\n")
            else:
                self.flush()
        elif tag in ("strong", "b"):
            self.buf.append("**")
        elif tag in ("em", "i"):
            self.buf.append("*")
        elif tag == "code" and not self.pre:
            self.buf.append("`")
        elif tag == "table":
            self.flush()
            self.table = []
        elif tag == "tr" and self.table is not None:
            self.row = []
        elif tag in ("td", "th") and self.row is not None:
            self.cell = []
        elif tag == "hr":
            self.flush()
            self.blocks.append("---")

    def handle_endtag(self, tag):
        if tag in ("style", "script", "head", "title"):
            self.skip = max(0, self.skip - 1)
            return
        if tag in ("td", "th") and self.cell is not None:
            self.row.append(re.sub(r"\s+", " ", "".join(self.cell)).strip().replace("|", "\\|"))
            self.cell = None
            return
        if self.cell is not None:
            return
        if tag == "tr" and self.row is not None:
            self.table.append(self.row)
            self.row = None
        elif tag == "table" and self.table is not None:
            rows = [r for r in self.table if any(c for c in r)]
            if rows:
                width = max(len(r) for r in rows)
                rows = [r + [""] * (width - len(r)) for r in rows]
                lines = ["| " + " | ".join(rows[0]) + " |", "|" + "---|" * width]
                lines += ["| " + " | ".join(r) + " |" for r in rows[1:]]
                self.blocks.append("\n".join(lines))
            self.table = None
        elif tag in ("h1", "h2", "h3", "h4", "h5", "h6", "p", "div", "li"):
            self.flush()
        elif tag in ("ul", "ol"):
            self.flush()
            if self.lists:
                self.lists.pop()
        elif tag == "blockquote":
            self.flush()
            self.quote = max(0, self.quote - 1)
        elif tag == "pre":
            self.flush()
            self.pre = False
        elif tag in ("strong", "b"):
            self.buf.append("**")
        elif tag in ("em", "i"):
            self.buf.append("*")
        elif tag == "code" and not self.pre:
            self.buf.append("`")

    def handle_data(self, data):
        if self.skip:
            return
        if self.cell is not None:
            self.cell.append(data)
        else:
            self.buf.append(data)

    def result(self):
        self.flush()
        out = []
        for b in self.blocks:
            b = re.sub(r"\*\*\s*\*\*", "", b)
            out.append(b)
        text = ""
        prev_list = False
        for b in out:
            is_list = bool(re.match(r"^\s*(- |\d+\. )", b))
            text += ("\n" if (is_list and prev_list) else "\n\n") + b
            prev_list = is_list
        return text.strip() + "\n"


def convert(path):
    p = Md()
    p.feed(html_of(path))
    return p.result()


if __name__ == "__main__":
    # python Tools/gdd_convert.py "<Downloads>/02.+Посылка (4).doc" Docs/GDD/02-parcel.md
    import sys
    sys.stdout.reconfigure(encoding="utf-8")
    md = convert(sys.argv[1])
    io.open(sys.argv[2], "w", encoding="utf-8", newline="\n").write(md)
    print(sys.argv[2], len(md), "chars")
