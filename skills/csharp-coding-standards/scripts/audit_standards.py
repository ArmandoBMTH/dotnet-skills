#!/usr/bin/env python3
"""Heuristic audit of C# coding standards that analyzers do not cover.

Rules:
  STD001 warning  Comment not written in English.
  STD002 warning  String literal not in English (move user-facing text to resources).
  STD003 warning  Identifier with non-ASCII letters.
  STD004 warning  Commented-out code.
  STD005 info     Comment at the end of a code line.
  STD006 info     Comment style (space after //, uppercase start, final period, /* */ blocks).
  STD007 warning  Method returning Task/ValueTask without the Async suffix.
  STD008 warning  Hungarian notation or m_ prefix.
  STD009 info     TODO/FIXME/HACK without a tracking reference.

Usage: audit_standards.py <path> [<path> ...] [--strict] [--include-generated]
Exit code 1 with --strict when at least one warning is found.
"""

from __future__ import annotations

import re
import sys
from dataclasses import dataclass
from pathlib import Path

# Function words of common non-English languages that rarely appear in English prose.
# Words that are also English (no, do, as, per, die, a, on...) are deliberately excluded.
FOREIGN_WORDS = frozenset(
    """
    el los las del que para por con una uno unos unas este esta estos estas pero porque
    cuando donde como también tambien sin sobre entre hasta desde según segun aquí aqui
    cual cuales debe deben hacer valor valores usuario usuarios fecha campo campos se si
    es son está esta están estan hay ya muy más mas sólo solo cada otro otra lo le les
    os das dos uma não nao com mas quando onde também isso esse essa você voce
    les des du est pour avec dans sur cette ces mais pas qui quand où ou très tres
    il della dello degli che questo questa nel nella sono anche quando perché perche
    der die das und ist nicht mit für fur ein eine einen wenn auf auch werden wird oder
    """.split()
) - {"die", "solo", "son", "est", "il", "ou", "mas", "os", "dos", "das", "des", "les", "mit"}

ACCENTED = re.compile(r"[À-ÖØ-öø-ÿĀ-ſ¿¡]")
WORD = re.compile(r"[A-Za-zÀ-ÖØ-öø-ÿ]+")
TRACKED_TODO = re.compile(r"\b(?:TODO|FIXME|HACK)\b\s*(?:\(|\[|:?\s*(?:#\d+|[A-Z][A-Z0-9]+-\d+|https?://))")
MARKER = re.compile(r"^[\w-]+:(?:begin|end)$")
TODO = re.compile(r"\b(?:TODO|FIXME|HACK)\b")
CODE_LIKE = re.compile(
    r"""^(?:
        (?:var|int|string|bool|await|return|throw|using|if|else|for|foreach|while|switch|case|break|continue|new)\b.*
        |[\w.<>\[\],?]+\s+\w+\s*(?:=|;).*
        |[\w.\[\]]+\s*(?:=|\+=|-=|\+\+|--).*;
        |[\w.<>]+\(.*\)\s*;
        |[{}]\s*;?
    )$""",
    re.VERBOSE,
)
HUNGARIAN = re.compile(r"\b(?:m_[A-Za-z]\w*|_?(?:str|int|obj|lst|arr|dbl|bln|dtm|dt)[A-Z]\w*)\b")
DECLARATION_HINT = re.compile(r"^\s*(?:(?:public|private|protected|internal|static|readonly|const|required|volatile)\s+)*[\w.<>\[\],?]+\s+\w+\s*[=;,)]")
TASK_METHOD = re.compile(r"\b(?:Task|ValueTask)\b")
MODIFIERS = {"public", "private", "protected", "internal", "static", "async", "virtual", "abstract",
             "override", "sealed", "new", "extern", "unsafe", "partial", "file", "readonly"}
TEST_ATTRIBUTE = re.compile(r"\[\s*(?:Fact|Theory|Test|TestMethod|TestCase|DataTestMethod|Benchmark)\b")
GENERATED = ("bin", "obj", "Migrations")


@dataclass
class Finding:
    path: Path
    line: int
    rule: str
    severity: str
    message: str


@dataclass
class Comment:
    line: int
    text: str
    kind: str  # "line", "doc" or "block"
    trailing: bool


@dataclass
class Literal:
    line: int
    text: str


def lex(source: str) -> tuple[list[Comment], list[Literal], list[str]]:
    """Splits C# source into comments, string literals and code lines (strings blanked)."""
    comments: list[Comment] = []
    literals: list[Literal] = []
    code = []
    i, line, n = 0, 1, len(source)
    line_has_code = False

    def push(ch: str) -> None:
        code.append(ch)

    while i < n:
        ch = source[i]
        if ch == "\n":
            line += 1
            line_has_code = False
            push(ch)
            i += 1
            continue
        if source.startswith("//", i):
            end = source.find("\n", i)
            end = n if end == -1 else end
            raw = source[i:end]
            kind = "doc" if raw.startswith("///") and not raw.startswith("////") else "line"
            comments.append(Comment(line, raw, kind, line_has_code))
            push(" " * (end - i))
            i = end
            continue
        if source.startswith("/*", i):
            end = source.find("*/", i + 2)
            end = n if end == -1 else end + 2
            raw = source[i:end]
            comments.append(Comment(line, raw, "block", line_has_code))
            for c in raw:
                push("\n" if c == "\n" else " ")
            line += raw.count("\n")
            i = end
            continue
        match = re.match(r'(\$*)(@?)("""+|")', source[i:]) if ch in '$@"' else None
        if match and (match.group(3) or "").startswith('"'):
            prefix, verbatim, quote = match.groups()
            start = i + len(prefix) + len(verbatim) + len(quote)
            if len(quote) >= 3:
                end = source.find(quote, start)
                end = n if end == -1 else end
                body, stop = source[start:end], end + len(quote)
            else:
                j = start
                while j < n:
                    if verbatim and source.startswith('""', j):
                        j += 2
                        continue
                    if not verbatim and source[j] == "\\":
                        j += 2
                        continue
                    if source[j] == '"' or (source[j] == "\n" and not verbatim):
                        break
                    j += 1
                body, stop = source[start:j], j + 1
            if prefix:
                body = re.sub(r"\{[^{}]*\}", " ", body)
            literals.append(Literal(line, body))
            segment = source[i:stop]
            for c in segment:
                push("\n" if c == "\n" else " ")
            line += segment.count("\n")
            line_has_code = True
            i = stop
            continue
        if ch == "'":
            m = re.match(r"'(?:\\.|[^'\\])+'", source[i:])
            if m:
                push(" " * len(m.group(0)))
                i += len(m.group(0))
                line_has_code = True
                continue
        if not ch.isspace():
            line_has_code = True
        push(ch)
        i += 1
    return comments, literals, "".join(code).split("\n")


def comment_body(comment: Comment) -> str:
    text = comment.text
    if comment.kind == "block":
        text = text[2:-2] if text.endswith("*/") else text[2:]
        text = re.sub(r"^\s*\*", "", text, flags=re.MULTILINE)
    else:
        text = text.lstrip("/")
    text = re.sub(r"<(c|code)>.*?</\1>", " ", text, flags=re.DOTALL)
    text = re.sub(r"<[^>]+>", " ", text)
    text = re.sub(r"https?://\S+", " ", text)
    return text.strip()


# Short tokens that also appear in English text (SI units, ES modules...) only count in long texts.
AMBIGUOUS = frozenset({"se", "si", "es", "ya", "lo", "le", "ce", "com", "pas", "ou"})


def is_foreign(text: str) -> bool:
    if ACCENTED.search(text):
        return True
    tokens = [w.lower() for w in WORD.findall(text)]
    hits = set(tokens) & FOREIGN_WORDS
    if len(hits) >= 2:
        return True
    # A short comment such as "valida el id" has room for only one function word.
    return len(tokens) <= 6 and bool(hits - AMBIGUOUS)


def audit_file(path: Path) -> list[Finding]:
    source = path.read_text(encoding="utf-8-sig", errors="replace")
    comments, literals, code_lines = lex(source)
    findings: list[Finding] = []

    def add(line: int, rule: str, severity: str, message: str) -> None:
        findings.append(Finding(path, line, rule, severity, message))

    # Comments: language, commented-out code, position and style.
    block: list[Comment] = []

    def flush_block() -> None:
        if not block:
            return
        first, last = comment_body(block[0]), comment_body(block[-1])
        # Markers that scripts look for (// modules:begin, // modules:end) are not prose.
        if all(MARKER.match(comment_body(comment)) for comment in block):
            block.clear()
            return
        words = first.split()
        if words and words[0][0].islower() and words[0].isalpha() and not TODO.search(first):
            add(block[0].line, "STD006", "info", "Comment should start with an uppercase letter.")
        # Single-word section markers such as "Arrange", "Act" and "Assert" need no period.
        single_word = len(block) == 1 and len(last.split()) == 1
        if last and not single_word and not TODO.search(last) and last[-1] not in ".:!?)" and not CODE_LIKE.match(last):
            add(block[-1].line, "STD006", "info", "Comment should end with a period.")
        block.clear()

    previous_line = -2
    for comment in comments:
        body = comment_body(comment)
        if body and is_foreign(body):
            add(comment.line, "STD001", "warning", "Comment is not in English; write all comments in English.")
        if TODO.search(comment.text) and not TRACKED_TODO.search(comment.text):
            add(comment.line, "STD009", "info", "TODO/FIXME/HACK needs a tracking reference, e.g. TODO(#123).")
        if comment.kind == "block":
            add(comment.line, "STD006", "info", "Use // or /// comments instead of /* */ blocks.")
            continue
        if comment.kind == "doc":
            continue
        raw = comment.text
        if len(raw) > 2 and raw[2] not in " /":
            add(comment.line, "STD006", "info", "Insert one space after //.")
        if comment.trailing and not code_lines[comment.line - 1].lstrip().startswith("#"):
            add(comment.line, "STD005", "info", "Place the comment on its own line above the code.")
        if body and CODE_LIKE.match(body) and not body.lower().startswith(("e.g.", "for example")):
            add(comment.line, "STD004", "warning", "Commented-out code; delete it (source control keeps history).")
            continue
        if comment.trailing:
            continue
        if comment.line != previous_line + 1:
            flush_block()
        block.append(comment)
        previous_line = comment.line
    flush_block()

    for literal in literals:
        if literal.text.strip() and is_foreign(literal.text):
            add(literal.line, "STD002", "warning",
                "String literal is not in English; use English or move user-facing text to a .resx resource.")

    # Task combinators (extensions whose receiver is a Task) are exempt from the Async suffix.
    in_task_extension = False
    for number, text in enumerate(code_lines, start=1):
        header = re.search(r"\bextension\s*(?:<[^>]*>)?\s*\(\s*(\w+)", text)
        if header:
            in_task_extension = header.group(1) in ("Task", "ValueTask")
        for identifier in re.findall(r"[A-Za-z_À-ÿ][\wÀ-ÿ]*", text):
            if not identifier.isascii():
                add(number, "STD003", "warning", f"Identifier '{identifier}' must use English ASCII names.")
                break
        if DECLARATION_HINT.match(text):
            hungarian = HUNGARIAN.search(text)
            if hungarian:
                add(number, "STD008", "warning",
                    f"'{hungarian.group(0)}' uses Hungarian notation or the m_ prefix; name by meaning (_camelCase for fields).")
        for match in TASK_METHOD.finditer(text):
            name = method_name_after(text, match.end())
            if name is None or name.endswith("Async") or name == "Main":
                continue
            before = text[: match.start()].split()
            if before and not set(before) <= MODIFIERS:
                continue
            if "override" in before or "sender" in text or in_task_extension:
                continue
            if re.search(r"\(\s*this\s+(?:Task|ValueTask)\b", text):
                continue
            # Everything between the previous member and this method: the attribute block, with blank lines,
            # comments and attribute arguments split across lines ([Theory] may sit above many [InlineData]).
            attributes = []
            index = number - 2
            while index >= 0 and len(attributes) < 60:
                previous = code_lines[index].strip()
                if previous.endswith((";", "{", "}")) and not previous.startswith("["):
                    break
                attributes.append(code_lines[index])
                index -= 1
            context = "\n".join(attributes + code_lines[max(0, number - 4): number])
            if TEST_ATTRIBUTE.search(context):
                continue
            add(number, "STD007", "warning", f"Method '{name}' returns an awaitable; name it '{name}Async'.")
    return findings


def method_name_after(text: str, index: int) -> str | None:
    """Returns the method name declared after a Task/ValueTask return type, if any."""
    i = index
    if i < len(text) and text[i] == "<":
        depth = 0
        while i < len(text):
            depth += {"<": 1, ">": -1}.get(text[i], 0)
            i += 1
            if depth == 0:
                break
    match = re.match(r"\??\s+([A-Za-z_]\w*)\s*[<(]", text[i:])
    return match.group(1) if match else None


def iter_files(paths: list[str], include_generated: bool):
    for raw in paths:
        root = Path(raw)
        candidates = [root] if root.is_file() else sorted(root.rglob("*.cs"))
        for path in candidates:
            if not include_generated:
                if any(part in GENERATED for part in path.parts):
                    continue
                if path.name.endswith((".g.cs", ".generated.cs", ".Designer.cs", "AssemblyInfo.cs")):
                    continue
            yield path


def main(argv: list[str]) -> int:
    strict = "--strict" in argv
    include_generated = "--include-generated" in argv
    paths = [a for a in argv if not a.startswith("--")]
    if not paths:
        print(__doc__)
        return 2

    findings: list[Finding] = []
    for path in iter_files(paths, include_generated):
        findings.extend(audit_file(path))

    for f in sorted(findings, key=lambda f: (str(f.path), f.line, f.rule)):
        print(f"{f.path}:{f.line}: {f.rule} [{f.severity}] {f.message}")

    warnings = sum(1 for f in findings if f.severity == "warning")
    infos = len(findings) - warnings
    print(f"\n{warnings} warning(s), {infos} info finding(s). Heuristic results: confirm each one.")
    return 1 if strict and warnings else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
