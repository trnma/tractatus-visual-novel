"""Convert the Project Gutenberg #5740 LaTeX source (Ogden 1922 translation)
into a simple UTF-8 data file the game engine reads.

Output format (data/tractatus_en.txt):
    @PREFACE            preface paragraphs follow
    @P 2.0121           a proposition; its paragraphs follow
Paragraphs are separated by blank lines. Inside a paragraph:
    \x0e ... \x0f       italic run
    a line starting with '|'   preformatted (monospace) line
    [[FIG:name]]        a figure the engine draws itself

Usage: python -I tools/convert_tractatus.py source_text/5740-t.tex data/tractatus_en.txt
"""
import re
import sys

IT_ON, IT_OFF = "\x0e", "\x0f"


def match_brace(s, i):
    """s[i] == '{'; return index just past the matching '}'."""
    depth = 0
    j = i
    while j < len(s):
        c = s[j]
        if c == "\\":
            j += 2
            continue
        if c == "{":
            depth += 1
        elif c == "}":
            depth -= 1
            if depth == 0:
                return j + 1
        j += 1
    raise ValueError("unbalanced braces near: " + s[i:i + 80])


def strip_comments(s):
    out = []
    for line in s.split("\n"):
        if line.lstrip().startswith("%"):
            continue  # a whole-line comment must not leave a blank line behind
        out.append(re.sub(r"(?<!\\)%.*$", "", line))
    return "\n".join(out)


def replace_cmd(s, name, nargs, fn):
    """Replace \\name{a}{b}... (nargs brace groups) with fn(*args)."""
    pat = "\\" + name
    i = 0
    while True:
        k = s.find(pat, i)
        if k < 0:
            return s
        after = k + len(pat)
        if after < len(s) and s[after].isalpha():
            i = after
            continue
        j = after
        args = []
        ok = True
        for _ in range(nargs):
            while j < len(s) and s[j] in " \n":
                j += 1
            if j >= len(s) or s[j] != "{":
                ok = False
                break
            e = match_brace(s, j)
            args.append(s[j + 1:e - 1])
            j = e
        if not ok:
            i = after
            continue
        rep = fn(*args)
        s = s[:k] + rep + s[j:]
        i = k + len(rep)


SUB = str.maketrans("0123456789+-=()aehijklmnoprstuvx", "₀₁₂₃₄₅₆₇₈₉₊₋₌₍₎ₐₑₕᵢⱼₖₗₘₙₒₚᵣₛₜᵤᵥₓ")
SUP = str.maketrans("0123456789+-=()in", "⁰¹²³⁴⁵⁶⁷⁸⁹⁺⁻⁼⁽⁾ⁱⁿ")
SUB_OK = set("0123456789+-=()aehijklmnoprstuvx")
SUP_OK = set("0123456789+-=()in")

GREEK = {
    "xi": "ξ", "eta": "η", "phi": "φ", "psi": "ψ", "nu": "ν", "mu": "μ",
    "kappa": "κ", "Omega": "Ω", "aleph": "ℵ", "flat": "♭", "sharp": "♯",
    "equiv": "≡", "times": "×", "vdash": "⊢", "exists": "∃", "lor": "∨",
    "cdot": "·", "ldots": "…", "fourdots": "....", "fivedots": ".....",
    "neq": "≠", "supset": "⊃",
}


def script(body, table, ok, fallback):
    if all(c in ok for c in body):
        return body.translate(table)
    return fallback + "(" + body + ")"


def convert_math(m):
    m = m.replace("\\limits", "")
    m = replace_cmd(m, "text", 1, lambda a: a)
    m = replace_cmd(m, "mathrm", 1, lambda a: a)
    m = replace_cmd(m, "mbox", 1, lambda a: a)
    m = replace_cmd(m, "Not", 1, lambda a: "~" + a)
    m = replace_cmd(m, "overline", 1, lambda a: "".join(c + "\u0305" for c in convert_math(a)))
    m = replace_cmd(m, "bar", 1, lambda a: "".join(c + "\u0305" for c in convert_math(a)))
    m = replace_cmd(m, "frac", 2, lambda a, b: {("1", "2"): "½"}.get((a, b), a + "/" + b))
    m = replace_cmd(m, "binom", 2, lambda a, b: "C(" + convert_math(a) + ", " + convert_math(b) + ")")
    m = m.replace("\\DotOp", " . ").replace("\\BarOp", " | ").replace("\\Implies", " ⊃ ")
    for k, v in GREEK.items():
        m = re.sub(r"\\" + k + r"(?![A-Za-z])", lambda _m, v=v: v, m)
    m = m.replace("\\sum", "Σ")
    m = m.replace("{}'", "'")
    # sub/superscripts
    m = re.sub(r"_\{([^{}]*)\}", lambda x: script(convert_math(x.group(1)).replace(" ", ""), SUB, SUB_OK, "_"), m)
    m = re.sub(r"\^\{([^{}]*)\}", lambda x: script(convert_math(x.group(1)).replace(" ", ""), SUP, SUP_OK, "^"), m)
    m = re.sub(r"_([A-Za-z0-9])", lambda x: script(x.group(1), SUB, SUB_OK, "_"), m)
    m = re.sub(r"\^([A-Za-z0-9])", lambda x: script(x.group(1), SUP, SUP_OK, "^"), m)
    m = m.replace("\\,", " ").replace("\\;", " ").replace("\\ ", " ").replace("~", " ")
    m = m.replace("\\{", "{").replace("\\}", "}")
    m = m.replace("{", "").replace("}", "")
    m = re.sub(r"\\[A-Za-z]+", "", m)
    m = re.sub(r" {2,}", " ", m)
    m = re.sub(r" ([,;:])", r"\1", m) if False else m
    return m.strip() if m.strip() else m


def display_math(body):
    """\\[ ... \\] or gather* → list of preformatted lines."""
    body = re.sub(r"\\(begin|end)\{(array|gather\*|split)\}(\{[^}]*\})?", "", body)
    lines = [l for l in re.split(r"\\\\", body)]
    out = []
    for l in lines:
        t = convert_math(l.replace("\n", " ")).strip()
        if t:
            out.append("|" + t)
    return "\n".join(out)


def text_cmds(s):
    s = replace_cmd(s, "DPtypo", 2, lambda a, b: b)
    s = replace_cmd(s, "PropERef", 1, lambda a: a)
    s = replace_cmd(s, "enlargethispage", 1, lambda a: "")
    s = replace_cmd(s, "BookTitle", 1, lambda a: IT_ON + a + IT_OFF)
    s = replace_cmd(s, "emph", 1, lambda a: IT_ON + a + IT_OFF)
    s = replace_cmd(s, "textit", 1, lambda a: IT_ON + a + IT_OFF)
    s = replace_cmd(s, "textsc", 1, lambda a: a)
    s = replace_cmd(s, "German", 1, lambda a: IT_ON + a + IT_OFF)
    for k, v in {"exempliGratia": "e.g.", "ExempliGratia": "E.g.", "idEst": "i.e.", "IdEst": "I.e."}.items():
        s = re.sub(r"\\" + k + r"(?![A-Za-z])\\? ?", lambda _m, v=v: v + " ", s)
    for k in ["stretchyspace", "verystretchyspace", "AllowBreak", "noindent", "centering", "footnotesize"]:
        s = re.sub(r"\\" + k + r"(?![A-Za-z])\s?", "", s)
    s = s.replace("\\-", "")
    s = s.replace("``", "\u201c").replace("''", "\u201d").replace("`", "\u2018").replace("'", "\u2019")
    s = s.replace("---", "\u2014").replace("--", "\u2013")
    s = s.replace("\\;", "\u2009").replace("\\,", "\u2009").replace("\\ ", " ").replace("~", "\u00a0")
    s = s.replace("\\&", "&")
    s = replace_cmd(s, "mbox", 1, lambda a: a)
    s = re.sub(r"\\ldots(?![A-Za-z])", "…", s)
    s = s.replace("{", "").replace("}", "")
    return s


def inline_math(s):
    out = []
    i = 0
    while True:
        k = s.find("$", i)
        if k < 0:
            out.append(s[i:])
            break
        e = s.find("$", k + 1)
        out.append(s[i:k])
        out.append(convert_math(s[k + 1:e]))
        i = e + 1
    return "".join(out)


def convert_body(body, footnotes):
    body = strip_comments(body)
    # page-layout lines would otherwise split a paragraph in two
    body = re.sub(r"^[ \t]*\\enlargethispage\{[^}]*\}[ \t]*\n", "", body, flags=re.M)

    # footnotes → marker + collected note
    def fn(a):
        footnotes.append(a)
        return "*" * len(footnotes)
    body = replace_cmd(body, "footnote", 1, fn)

    body = replace_cmd(body, "Illustration", 1, lambda a: "\n\n[[FIG:" + a + "]]\n\n")
    body = re.sub(r"\\Illustration\[[^\]]*\]\{([^}]*)\}", lambda m: "\n\n[[FIG:" + m.group(1) + "]]\n\n", body)

    # display math
    body = re.sub(r"\\begin\{gather\*\}(.*?)\\end\{gather\*\}",
                  lambda m: "\n\n" + display_math(m.group(1)) + "\n\n", body, flags=re.S)
    body = re.sub(r"\\\[(.*?)\\\]",
                  lambda m: "\n\n" + display_math(m.group(1)) + "\n\n", body, flags=re.S)

    # protect preformatted lines from inline processing
    pre = []

    def keep(m):
        pre.append(m.group(0))
        return "\x00%d\x00" % (len(pre) - 1)
    body = re.sub(r"^\|.*$", keep, body, flags=re.M)

    body = inline_math(body)
    body = text_cmds(body)
    body = re.sub(r"\x00(\d+)\x00", lambda m: text_cmds(pre[int(m.group(1))]).replace("\u2019", "'"), body)

    paras = []
    for p in re.split(r"\n\s*\n", body):
        lines = [l.strip() for l in p.split("\n") if l.strip()]
        if not lines:
            continue
        if all(l.startswith("|") or l.startswith("[[FIG") for l in lines):
            paras.append("\n".join(lines))
        else:
            merged = []
            buf = []
            for l in lines:
                if l.startswith("|") or l.startswith("[[FIG"):
                    if buf:
                        merged.append(" ".join(buf))
                        buf = []
                    merged.append(l)
                else:
                    buf.append(l)
            if buf:
                merged.append(" ".join(buf))
            paras.append("\n".join(merged))
    return paras


# Hand-converted tables (layout cannot be expressed in plain text automatically).
TABLES = {
    "4.31": (
        "The truth-possibilities can be presented by schemata of the following kind "
        "(\u201cT\u201d means \u201ctrue\u201d, \u201cF\u201d \u201cfalse\u201d. The rows of T\u2019s and F\u2019s "
        "under the row of the elementary propositions mean their truth-possibilities "
        "in an easily intelligible symbolism).",
        [
            "|p │ q │ r      p │ q      p",
            "|══╪═══╪══     ══╪══     ══",
            "|T │ T │ T      T │ T      T",
            "|F │ T │ T      F │ T      F",
            "|T │ F │ T      T │ F",
            "|T │ T │ F      F │ F",
            "|F │ F │ T",
            "|F │ T │ F",
            "|T │ F │ F",
            "|F │ F │ F",
        ],
    ),
}


def table_5101():
    rows = [
        ("(TTTT)(p, q)", "Tautology", "(if p then p, and if q then q) [p ⊃ p . q ⊃ q]"),
        ("(FTTT)(p, q)", "in words:", "Not both p and q. [~(p . q)]"),
        ("(TFTT)(p, q)", '   "    " ', "If q then p. [q ⊃ p]"),
        ("(TTFT)(p, q)", '   "    " ', "If p then q. [p ⊃ q]"),
        ("(TTTF)(p, q)", '   "    " ', "p or q. [p ∨ q]"),
        ("(FFTT)(p, q)", '   "    " ', "Not q. [~q]"),
        ("(FTFT)(p, q)", '   "    " ', "Not p. [~p]"),
        ("(FTTF)(p, q)", '   "    " ', "p or q, but not both. [p . ~q : ∨ : q . ~p]"),
        ("(TFFT)(p, q)", '   "    " ', "If p, then q; and if q, then p. [p ≡ q]"),
        ("(TFTF)(p, q)", '   "    " ', "p"),
        ("(TTFF)(p, q)", '   "    " ', "q"),
        ("(FFFT)(p, q)", '   "    " ', "Neither p nor q. [~p . ~q or p | q]"),
        ("(FFTF)(p, q)", '   "    " ', "p and not q. [p . ~q]"),
        ("(FTFF)(p, q)", '   "    " ', "q and not p. [q . ~p]"),
        ("(TFFF)(p, q)", '   "    " ', "p and q. [p . q]"),
        ("(FFFF)(p, q)", "Contradiction", "(p and not p; and q and not q.) [p . ~p . q . ~q]"),
    ]
    return ["|%-13s %-13s %s" % r for r in rows]


def main(src, dst):
    tex = open(src, encoding="utf-8").read().replace("\r\n", "\n")

    # Wittgenstein's own preface (English)
    ps = tex.index("\\Preface{Tractatus Logico-Philosophicus}{Preface}")
    pe = tex.index("\\MainMatter{Tractatus logico-philosophicus}")
    preface_src = tex[ps:pe].split("\n", 1)[1]
    preface_src = re.sub(r"\\(begin|end)\{[a-z]+\}", "", preface_src)
    preface_src = re.sub(r"\\(vspace|hspace)\*?\{[^}]*\}", "", preface_src)
    preface_src = re.sub(r"\\(hfill|par|null|vfill|bigskip|medskip|smallskip)(?![A-Za-z])", "\n", preface_src)
    preface_src = replace_cmd(preface_src, "textsc", 1, lambda a: a)
    pre_fn = []
    preface = convert_body(preface_src, pre_fn)

    s = tex.index("\\begin{propositions}", pe)
    e = tex.index("\\end{propositions}", s)
    block = tex[s:e]

    props = []
    for m in re.finditer(r"\\PropositionE\{([0-9.]+)\}\s*", block):
        num = m.group(1)
        j = m.end()
        while block[j] in " \n":
            j += 1
        end = match_brace(block, j)
        body = block[j + 1:end - 1]
        notes = []
        if num == "4.31":
            text, tbl = TABLES["4.31"]
            paras = [text, "\n".join(tbl)]
        elif num == "4.442":
            rest = body[body.index("is a propositional sign.") + len("is a propositional sign."):]
            paras = ["Thus e.g.",
                     "\n".join(["|  \u201c p │ q │",
                                "|   ══╪═══╪══",
                                "|   T │ T │ T",
                                "|   F │ T │ T",
                                "|   T │ F │",
                                "|   F │ F │ T \u201d"]),
                     "is a propositional sign."] + convert_body(rest, notes)
        elif num == "5.101":
            head = body[:body.index("\\begin{table*}")]
            tail = body[body.index("\\end{table*}") + len("\\end{table*}"):]
            paras = convert_body(head, notes) + ["\n".join(table_5101())] + convert_body(tail, notes)
        else:
            paras = convert_body(body, notes)
        for i, n in enumerate(notes):
            paras.append(IT_ON + "*" * (i + 1) + " " + convert_body(n, [])[0] + IT_OFF)
        props.append((num, paras))

    with open(dst, "w", encoding="utf-8", newline="\n") as f:
        f.write("# Tractatus Logico-Philosophicus, Ludwig Wittgenstein.\n")
        f.write("# English translation by C. K. Ogden (1922), from Project Gutenberg eBook #5740.\n")
        f.write("@PREFACE\n")
        for p in preface:
            f.write(p + "\n\n")
        for num, paras in props:
            f.write("@P " + num + "\n")
            for p in paras:
                # plain ASCII rules: box-drawing glyphs fall back to a different font width
                p = p.replace("│", "|").replace("═", "-").replace("╪", "+")
                f.write(p + "\n\n")
    print("propositions:", len(props), " preface paragraphs:", len(preface))
    leftovers = set()
    for num, paras in props:
        for p in paras:
            for x in re.findall(r"\\[A-Za-z]+|[{}$]", p):
                leftovers.add((num, x))
    print("leftover markup:", sorted(leftovers)[:40])


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
