"""Heuristic audit of a modular monolith with Clean Architecture layers (see audit-architecture.sh for the rules).

Usage: audit_architecture.py <repository-root> [--strict]
"""
import re
import sys
from pathlib import Path

SKIP_DIRS = {"bin", "obj", ".git", ".vs", "node_modules", "TestResults"}
LAYERS_ALLOWED = {
    "Domain": {"SharedKernel"},
    "Contracts": {"SharedKernel", "BuildingBlocks.Application"},
    "Application": {"SharedKernel", "BuildingBlocks.Application", "Domain", "Contracts"},
    "Infrastructure": {"SharedKernel", "BuildingBlocks.Application", "BuildingBlocks.Infrastructure", "Domain", "Application", "Contracts"},
    "Presentation": {"SharedKernel", "BuildingBlocks.Application", "BuildingBlocks.Presentation", "Application", "Contracts"},
    "Module": {"SharedKernel", "BuildingBlocks.Application", "BuildingBlocks.Infrastructure", "BuildingBlocks.Presentation",
               "Domain", "Application", "Infrastructure", "Presentation", "Contracts"},
}
BUILDING_BLOCKS_ALLOWED = {
    "Application": {"SharedKernel"},
    "Infrastructure": {"SharedKernel", "BuildingBlocks.Application"},
    "Presentation": {"SharedKernel", "BuildingBlocks.Application"},
}
FRAMEWORK_NAMESPACES = re.compile(
    r"^\s*(?:global\s+)?using\s+(Microsoft\.EntityFrameworkCore|Microsoft\.AspNetCore|Npgsql|Microsoft\.Data\.SqlClient|"
    r"StackExchange\.Redis|RabbitMQ\.Client|Grpc\.|ModelContextProtocol|Dapper)[\w.]*\s*;", re.M)
PUBLIC_HANDLER = re.compile(
    r"^\s*(?:\[[^\]]*\]\s*)*public\s+(?:sealed\s+|abstract\s+|partial\s+)*class\s+(\w+)[^{]*?:[^{]*?\b(ICommandHandler|IQueryHandler|IEventHandler|"
    r"IDomainEventHandler|IEndpoint)\b", re.M)
INTEGRATION_EVENT = re.compile(r"^\s*public\s+(?:sealed\s+)?record\s+(?:class\s+|struct\s+)?(\w+)[^{;]*\bIIntegrationEvent\b", re.M)
NAMESPACE = re.compile(r"^\s*namespace\s+([\w.]+)", re.M)
DISCOURAGED_PACKAGES = {
    "MediatR": "commercial license since 13.0; use the dispatcher and pipeline behaviors of BuildingBlocks.Application",
    "MassTransit": "commercial license since 9.0; use the outbox, the in-process bus or RabbitMQ.Client behind IEventBus",
    "AutoMapper": "commercial license since 15.0; map explicitly in the endpoint or handler",
    "FluentAssertions": "commercial license since 8.0; use xUnit Assert, Shouldly or AwesomeAssertions (dotnet-testing)",
}


class Project:
    def __init__(self, path: Path, prefix: str):
        self.path = path
        self.name = path.stem
        self.kind, self.module, self.layer = classify(self.name, prefix)
        self.text = path.read_text(encoding="utf-8", errors="replace")

    @property
    def key(self) -> str:
        if self.kind == "BuildingBlocks":
            return "BuildingBlocks." + self.layer
        return self.layer if self.kind == "Module" else self.kind


def classify(name: str, prefix: str):
    if not name.startswith(prefix + "."):
        return ("Other", None, None)
    parts = name[len(prefix) + 1:].split(".")
    if parts == ["SharedKernel"]:
        return ("SharedKernel", None, None)
    if parts == ["Host"]:
        return ("Host", None, None)
    if len(parts) == 2 and parts[0] == "BuildingBlocks":
        return ("BuildingBlocks", None, parts[1])
    if len(parts) == 3 and parts[0] == "Modules":
        return ("Module", parts[1], parts[2])
    return ("Other", None, None)


def discouraged_family(package: str):
    """Returns the discouraged package family of a package id (AutoMapper.Extensions... belongs to AutoMapper)."""
    for name in DISCOURAGED_PACKAGES:
        if package == name or package.startswith(name + "."):
            return name
    return None


def files(root: Path, pattern: str):
    for path in root.rglob(pattern):
        if not any(part in SKIP_DIRS for part in path.parts):
            yield path


def suppressed(lines, index: int, rule: str) -> bool:
    marker = f"audit-architecture: ignore {rule}"
    return marker in lines[index] or (index > 0 and marker in lines[index - 1])


def line_of(text: str, offset: int) -> int:
    return text.count("\n", 0, offset) + 1


def main() -> int:
    args = [arg for arg in sys.argv[1:] if not arg.startswith("--")]
    strict = "--strict" in sys.argv[1:]
    if len(args) != 1 or not Path(args[0]).is_dir():
        print(__doc__)
        return 2
    root = Path(args[0]).resolve()
    hosts = [path for path in files(root, "*.Host.csproj")]
    if not hosts:
        print(f"No *.Host project under {root}: not a solution of this architecture.")
        return 2
    prefix = hosts[0].stem[: -len(".Host")]
    # Every project, tests included: a discouraged package is most likely in a test project.
    projects = {path.resolve(): Project(path, prefix) for path in files(root, "*.csproj")}
    findings = []

    def add(path: Path, line: int, rule: str, severity: str, message: str):
        findings.append((path, line, rule, severity, message))

    for project in projects.values():
        lines = project.text.splitlines()
        for match in re.finditer(r'<ProjectReference\s+Include="([^"]+)"', project.text):
            index = line_of(project.text, match.start()) - 1
            target_path = (project.path.parent / match.group(1).replace("\\", "/")).resolve()
            target = projects.get(target_path)
            if target is None or project.kind in ("Other",):
                continue
            rule = None
            if target.kind == "Module" and project.kind == "Module" and target.module != project.module:
                if target.layer != "Contracts" or project.layer in ("Domain", "Contracts"):
                    rule = ("ARC002", f"{project.name} references {target.name}: another module is reachable through its Contracts only (and never from the domain)")
            elif project.kind == "Host" and target.kind == "Module" and target.layer != "Module":
                rule = ("ARC003", f"{project.name} references {target.name}: the host references each module's Module project only")
            elif project.kind == "Module" and target.key not in LAYERS_ALLOWED.get(project.layer, set()):
                rule = ("ARC001", f"{project.layer} may not reference {target.key} ({target.name})")
            elif project.kind == "BuildingBlocks" and target.key not in BUILDING_BLOCKS_ALLOWED.get(project.layer, set()):
                rule = ("ARC001", f"BuildingBlocks.{project.layer} may not reference {target.key} ({target.name})")
            elif project.kind == "SharedKernel":
                rule = ("ARC001", f"The SharedKernel references no project ({target.name})")
            if rule and not suppressed(lines, index, rule[0]):
                add(project.path, index + 1, rule[0], "error", rule[1])
        for match in re.finditer(r'<PackageReference\s+Include="([^"]+)"', project.text):
            index = line_of(project.text, match.start()) - 1
            package = match.group(1)
            discouraged = discouraged_family(package)
            if discouraged and not suppressed(lines, index, "ARC008"):
                add(project.path, index + 1, "ARC008", "warning", f"{package}: {DISCOURAGED_PACKAGES[discouraged]}")
            elif project.layer == "Domain" and project.kind == "Module" and not suppressed(lines, index, "ARC009"):
                add(project.path, index + 1, "ARC009", "warning", f"The domain depends on {package}: keep it free of packages (SharedKernel only)")

    for props in files(root, "Directory.Packages.props"):
        text = props.read_text(encoding="utf-8", errors="replace")
        lines = text.splitlines()
        for match in re.finditer(r'<PackageVersion\s+Include="([^"]+)"', text):
            index = line_of(text, match.start()) - 1
            discouraged = discouraged_family(match.group(1))
            if discouraged and not suppressed(lines, index, "ARC008"):
                add(props, index + 1, "ARC008", "warning", f"{match.group(1)}: {DISCOURAGED_PACKAGES[discouraged]}")

    other_internals = re.compile(r"^\s*(?:global\s+)?using\s+" + re.escape(prefix) + r"\.Modules\.(\w+)\.(\w+)[\w.]*\s*;", re.M)
    for project in projects.values():
        if project.kind != "Module":
            continue
        for source in files(project.path.parent, "*.cs"):
            text = source.read_text(encoding="utf-8", errors="replace")
            lines = text.splitlines()
            for match in other_internals.finditer(text):
                index = line_of(text, match.start()) - 1
                module, layer = match.group(1), match.group(2)
                if suppressed(lines, index, "ARC004"):
                    continue
                if module != project.module:
                    if layer != "Contracts" or project.layer in ("Domain", "Contracts"):
                        add(source, index + 1, "ARC004", "error", f"Uses {module}.{layer}: another module's internals")
                elif layer != project.layer and layer in LAYERS_ALLOWED and layer not in LAYERS_ALLOWED.get(project.layer, set()):
                    add(source, index + 1, "ARC004", "error", f"The {project.layer.lower()} layer uses its module's {layer.lower()} layer")
            if project.layer in ("Domain", "Application", "Contracts"):
                for match in FRAMEWORK_NAMESPACES.finditer(text):
                    index = line_of(text, match.start()) - 1
                    if not suppressed(lines, index, "ARC005"):
                        add(source, index + 1, "ARC005", "error", f"{match.group(1)} in the {project.layer.lower()} layer: put it behind an abstraction implemented in Infrastructure or Presentation")
            for match in PUBLIC_HANDLER.finditer(text):
                index = line_of(text, match.start()) - 1
                if not suppressed(lines, index, "ARC006"):
                    add(source, index + 1, "ARC006", "warning", f"{match.group(1)} implements {match.group(2)} and is public: make it internal sealed")
            if project.layer == "Contracts":
                namespace = NAMESPACE.search(text)
                for match in INTEGRATION_EVENT.finditer(text):
                    index = line_of(text, match.start()) - 1
                    if (namespace is None or ".IntegrationEvents.V" not in namespace.group(1)) and not suppressed(lines, index, "ARC007"):
                        add(source, index + 1, "ARC007", "warning", f"{match.group(1)} is not in an IntegrationEvents.V<n> namespace: version public events")

    for path, line, rule, severity, message in sorted(findings, key=lambda item: (str(item[0]), item[1])):
        print(f"{path.relative_to(root)}:{line}: {rule} [{severity}] {message}")
    errors = sum(1 for item in findings if item[3] == "error")
    warnings = len(findings) - errors
    print(f"\n{len(projects)} projects analyzed (prefix {prefix}), {errors} error(s), {warnings} warning(s). Heuristics: confirm each one.")
    return 1 if strict and findings else 0


if __name__ == "__main__":
    sys.exit(main())
