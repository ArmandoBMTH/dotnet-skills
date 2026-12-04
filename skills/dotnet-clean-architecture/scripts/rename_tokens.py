"""Replaces template tokens in file contents and in file and folder names, in place.

Usage: rename_tokens.py <root> <Token=Value>...
Tokens are replaced in the order given. Binary files are skipped.
"""
import pathlib
import sys

TEXT_SUFFIXES = {".cs", ".csproj", ".props", ".targets", ".json", ".md", ".slnx", ".config", ".yaml", ".yml",
                 ".example", ".gitignore", ".dockerignore", ".editorconfig", ""}


def main() -> int:
    if len(sys.argv) < 3:
        print(__doc__)
        return 2
    root = pathlib.Path(sys.argv[1])
    pairs = [argument.split("=", 1) for argument in sys.argv[2:]]
    for path in sorted(root.rglob("*")):
        if path.is_file() and (path.suffix in TEXT_SUFFIXES or path.name in {"Dockerfile", ".env.example"}):
            text = path.read_text(encoding="utf-8")
            updated = text
            for old, new in pairs:
                updated = updated.replace(old, new)
            if updated != text:
                path.write_text(updated, encoding="utf-8")
    # Deepest paths first, so renaming a folder never invalidates a path still to visit.
    for path in sorted(root.rglob("*"), key=lambda item: len(item.parts), reverse=True):
        name = path.name
        for old, new in pairs:
            name = name.replace(old, new)
        if name != path.name:
            path.rename(path.with_name(name))
    return 0


if __name__ == "__main__":
    sys.exit(main())
