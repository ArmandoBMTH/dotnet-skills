"""Extracts the data limits of an official XSD schema (lengths, digits, decimals, patterns).

Usage:
    python3 -I extract_xsd_limits.py <schema.xsd> [--types-only] [--max-enum 50]

Works for any domain with an official XML specification (banking,
foreign trade, healthcare...): turns the XSD restrictions into a
"field → suggested SQL type" table to define HasMaxLength / HasPrecision without guessing.
It runs nothing from the XSD and does not download imported schemas: it analyzes only the given file.
"""
import sys
import xml.etree.ElementTree as ET

XS = "{http://www.w3.org/2001/XMLSchema}"


def restriction_info(simple_type):
    restriction = simple_type.find(XS + "restriction") if simple_type is not None else None
    if restriction is None:
        return None
    info = {"base": restriction.get("base", "")}
    enums = []
    for child in restriction:
        tag = child.tag.replace(XS, "")
        if tag == "enumeration":
            enums.append(child.get("value", ""))
        else:
            info[tag] = child.get("value")
    if enums:
        info["enum_count"] = len(enums)
        lengths = sorted({len(v) for v in enums})
        info["enum_lengths"] = lengths
    return info


def suggest(info):
    base = info.get("base", "").split(":")[-1]
    if "enum_lengths" in info:
        low, high = info["enum_lengths"][0], info["enum_lengths"][-1]
        return f"char({high})" if low == high else f"varchar({high})"
    if base in ("string", "normalizedString", "token"):
        if info.get("length"):
            return f"char({info['length']})"
        if info.get("maxLength"):
            return f"varchar/nvarchar({info['maxLength']})"
        return "text without a limit in the XSD: define a convention"
    if base == "decimal":
        scale = int(info.get("fractionDigits", 0) or 0)
        total = info.get("totalDigits")
        pattern = info.get("pattern", "")
        integer_digits = None
        if total:
            return f"decimal({total},{scale})"
        if "{1," in pattern:
            try:
                integer_digits = int(pattern.split("{1,")[1].split("}")[0])
            except ValueError:
                integer_digits = None
        if integer_digits:
            return f"decimal({integer_digits + scale},{scale})"
        return f"decimal(p,{scale}) — choose p from the business range"
    if base in ("integer", "int", "long", "short", "byte", "nonNegativeInteger", "positiveInteger"):
        return {"short": "smallint", "byte": "tinyint/smallint", "long": "bigint"}.get(base, "int/bigint")
    if base in ("date",):
        return "date"
    if base in ("dateTime",):
        return "datetime2 / timestamp (check the time zone)"
    if base in ("boolean",):
        return "bit / boolean"
    return base or "?"


def describe(info, max_enum):
    parts = []
    for key in ("length", "minLength", "maxLength", "totalDigits", "fractionDigits", "minInclusive"):
        if info.get(key) is not None:
            parts.append(f"{key}={info[key]}")
    if "enum_count" in info:
        parts.append(f"code list of {info['enum_count']} values, lengths {info['enum_lengths']}")
    if info.get("pattern") and len(info["pattern"]) <= max_enum * 2:
        parts.append(f"pattern={info['pattern']}")
    return " ".join(parts)


def main():
    args = sys.argv[1:]
    if not args or args[0].startswith("-"):
        print(__doc__)
        return 2
    path = args[0]
    types_only = "--types-only" in args
    max_enum = int(args[args.index("--max-enum") + 1]) if "--max-enum" in args else 50

    root = ET.parse(path).getroot()
    named = {}
    print(f"Schema: {path}\n")
    print("NAMED SIMPLE TYPES")
    for simple_type in root.findall(XS + "simpleType"):
        info = restriction_info(simple_type)
        if info:
            named[simple_type.get("name")] = info
            print(f"  {simple_type.get('name'):32} → {suggest(info):40} {describe(info, max_enum)}")
    if types_only:
        return 0

    print("\nATTRIBUTES AND ELEMENTS")

    def walk(element, path_):
        for child in element:
            tag = child.tag.replace(XS, "")
            if tag in ("element", "attribute"):
                name = child.get("name") or child.get("ref", "?")
                local = child.find(XS + "simpleType")
                info = restriction_info(local)
                type_ref = (child.get("type") or "").split(":")[-1]
                if info is None and type_ref in named:
                    info = named[type_ref]
                if tag == "attribute" or info:
                    use = child.get("use", "optional") if tag == "attribute" else f"min={child.get('minOccurs', '1')}"
                    label = f"{path_}/{name}" if tag == "element" else f"{path_}@{name}"
                    if info:
                        print(f"  {label:55} [{use}] → {suggest(info):30} {describe(info, max_enum)}")
                    else:
                        print(f"  {label:55} [{use}] → type {child.get('type', '?')} (defined in another schema)")
                if tag == "element":
                    walk(child, f"{path_}/{name}")
            else:
                walk(child, path_)

    walk(root, "")
    return 0


if __name__ == "__main__":
    sys.exit(main())
