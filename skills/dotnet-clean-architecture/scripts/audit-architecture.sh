#!/usr/bin/env bash
# Audits a modular monolith with the Clean Architecture layout of the skill: project references between layers and
# modules, using directives that reach into another module, frameworks in inner layers, public handlers and endpoints,
# unversioned integration events and commercial mediator or mapper packages.
#
# Usage:
#   audit-architecture.sh <repository-root> [--strict]
#
#   --strict   Exit with code 1 when there are errors or warnings (otherwise 0, as the other audits).
#
# Rules: ARC001 project reference the layer does not allow, ARC002 reference to another module's non-Contracts project,
# ARC003 host referencing a module layer, ARC004 using directive of another module's internals or of a layer of the same
# module that the layer may not use, ARC005 framework namespace
# in the domain, application or contracts, ARC006 public handler or endpoint, ARC007 integration event outside a version
# namespace, ARC008 commercial or discouraged package (MediatR, MassTransit, AutoMapper, FluentAssertions), ARC009 package
# reference in a domain project. Every project file (tests included) and Directory.Packages.props are scanned.
# Suppress one finding with a comment "audit-architecture: ignore ARCnnn" on the same line or the line above (C#), or in
# an XML comment on the line above (project files).
set -euo pipefail

if [[ $# -lt 1 || "$1" == "-h" || "$1" == "--help" ]]; then
  sed -n '2,18p' "$0" | sed 's/^# \{0,1\}//'
  exit 2
fi

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
exec python3 -I "$SCRIPT_DIR/audit_architecture.py" "$@"
