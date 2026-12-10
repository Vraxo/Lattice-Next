#!/usr/bin/env python3
"""Split safety checks that do not need the .NET SDK.

The repository is normally verified by `dotnet build` / `dotnet test` in CI. This sandbox has no
.NET SDK, so a structural split can only be checked statically before CI sees it. This script does
three things the previous SRP round wished it had done:

1. Parse gate: every tracked .cs file must parse as C# (catches truncation/mis-slicing).
2. Declaration index: every type declared in the repo, with its namespace and file.
3. Resolution check: for the files given on the command line, every identifier used in a type
   position must resolve to a declared repo type, a BCL/TypeScript-allowlisted name, or a type
   introduced by a type parameter -- and the declaring namespace must be visible from the
   referencing file (own namespace, an enclosing namespace, or a `using`).

It cannot see method overload resolution or generic constraints. It catches the class of defect
that reached CI last time: a symbol left behind, or a type moved to a namespace a caller does not
import.
"""
import re
import subprocess
import sys
from pathlib import Path

import tree_sitter_c_sharp as tscs
from tree_sitter import Language, Parser

ROOT = Path(__file__).resolve().parent.parent
LANG = Language(tscs.language())

# Type-position node kinds and the child index that holds the type name.
TYPE_NODES = {
    "variable_declaration",
    "parameter",
    "method_declaration",
    "property_declaration",
    "object_creation_expression",
    "cast_expression",
    "base_list",
    "type_of_expression",
    "typeof_expression",
    "attribute",
    "generic_name",
    "array_type",
    "nullable_type",
    "qualified_name",
}

# BCL / framework surface used by the codebase, recognised by shape rather than by full list.
BCL_PREFIXES = ("System", "Microsoft", "IEnumerable", "IAsyncEnumerable", "Task", "ValueTask",
                "Lazy", "Func", "Action", "Immutable", "String", "List", "Dictionary", "HashSet",
                "Exception", "SemaphoreSlim", "HttpClient", "Uri", "Json", "Regex", "Encoding",
                "IReadOnly", "IList", "IDictionary", "ISet", "Span", "Memory", "Nullable",
                "Comparer", "StringComparer", "Guid", "TimeSpan", "DateTime", "Stopwatch",
                "CancellationToken", "IEquatable", "IComparable", "Array", "Tuple", "KeyValuePair",
                "Object", "Boolean", "Int32", "Decimal", "Double", "Byte", "Char", "Math",
                "Convert", "Environment", "Path", "File", "Directory", "Stream", "Text", "Net",
                "Collections", "Threading", "Linq", "Globalization", "Diagnostics", "Process",
                "JsonDocument", "JsonElement", "JsonValueKind", "JsonException", "JsonSerializer",
                "HttpRequestMessage", "HttpResponseMessage", "HttpRequestException",
                "HttpStatusCode", "HttpMethod", "HttpCompletionOption", "AuthenticationHeaderValue",
                "JsonContent", "CultureInfo", "NumberStyles", "RegexOptions", "ImmutableArray",
                "ImmutableDictionary", "ImmutableList", "ImmutableHashSet", "ConcurrentDictionary",
                "ConcurrentBag", "Enumerable", "Console", "Debug", "Stopwatch", "Timer", "Monitor")

KEYWORDS = {
    "void", "string", "int", "bool", "double", "decimal", "long", "object", "char", "byte",
    "float", "short", "uint", "ulong", "ushort", "sbyte", "nint", "nuint", "dynamic", "var",
    "this", "base", "new", "null", "true", "false", "default", "nameof", "typeof", "sizeof",
    "is", "as", "in", "out", "ref", "params", "async", "await", "override", "virtual",
}


def files():
    """Every non-test .cs file in the working tree (tracked or not)."""
    out = []
    for path in ROOT.rglob("*.cs"):
        rel = path.relative_to(ROOT)
        parts = set(rel.parts)
        if parts & {"bin", "obj", "tests", "artifacts"}:
            continue
        out.append(path)
    return sorted(out)


def parse(text: bytes):
    return Parser(LANG).parse(text)


def walk(node):
    yield node
    for child in node.children:
        yield from walk(child)


def type_positions(tree, src: bytes):
    """Yield (name, lineno) for identifiers used in a type position."""
    found = []
    for node in walk(tree.root_node):
        kind = node.type
        if kind in ("variable_declaration", "parameter", "property_declaration",
                    "object_creation_expression", "cast_expression", "base_list",
                    "type_of_expression", "typeof_expression", "method_declaration"):
            for child in node.children:
                if child.type in ("identifier", "generic_name", "qualified_name",
                                  "nullable_type", "array_type", "predefined_type"):
                    found.extend(collect_names(child, src))
        elif kind == "generic_name":
            # `Foo.Bar<T>(...)` is a generic *method* name, not a type reference.
            if node.parent is not None and node.parent.type == "member_access_expression":
                continue
            name = first_identifier(node, src)
            if name:
                found.append((name, node.start_point[0] + 1))
    return found


def first_identifier(node, src):
    for child in node.children:
        if child.type == "identifier":
            return src[child.start_byte:child.end_byte].decode()
        if child.type in ("generic_name", "qualified_name"):
            return first_identifier(child, src)
    return None


def collect_names(node, src):
    names = []
    if node.type in ("identifier", "generic_name"):
        n = first_identifier(node, src)
        if n:
            names.append((n, node.start_point[0] + 1))
    else:
        for child in node.children:
            names.extend(collect_names(child, src))
    return names


def local_names(tree, src: bytes):
    """Names declared inside one file: locals, parameters, members, enum members, labels."""
    names = set()
    for node in walk(tree.root_node):
        if node.type in ("variable_declarator", "parameter", "property_declaration",
                         "method_declaration", "local_function_statement", "field_declaration",
                         "enum_member_declaration", "type_parameter", "property_pattern_clause",
                         "constant_declaration", "event_declaration", "constructor_declaration"):
            name = first_identifier(node, src)
            if name:
                names.add(name)
        if node.type == "identifier" and node.parent is not None and node.parent.type in (
                "argument", "assignment_expression", "simple_assignment_expression"):
            names.add(src[node.start_byte:node.end_byte].decode())
    # method names are not types, even when matched as `Name(...)`; excluding them keeps the
    # resolution check to genuine type/static-target positions.
    for node in walk(tree.root_node):
        if node.type in ("invocation_expression",):
            for child in node.children:
                if child.type in ("identifier", "generic_name"):
                    n = first_identifier(child, src)
                    if n:
                        names.add(n)
                    break
    # named arguments, LINQ lambdas and deconstruction add a few more; collect every identifier
    # that is directly a lambda parameter or a `name:` label.
    for node in walk(tree.root_node):
        if node.type in ("lambda_expression", "simple_lambda_expression", "parenthesized_lambda_expression"):
            for child in node.children:
                if child.type == "parameter_list":
                    for p in walk(child):
                        n = first_identifier(p, src)
                        if n:
                            names.add(n)
    return names


def static_call_targets(tree, src: bytes):
    """Yield (identifier, lineno) for `Foo.Bar` where Foo looks like a type name."""
    found = []
    for node in walk(tree.root_node):
        if node.type != "member_access_expression":
            continue
        expr = node.children[0] if node.children else None
        if expr is None or expr.type != "identifier":
            continue
        name = src[expr.start_byte:expr.end_byte].decode()
        if not name or not name[0].isupper():
            continue
        found.append((name, expr.start_point[0] + 1))
    return found


def declared_members(fs):
    """Map type name -> set of member names declared directly on it."""
    members = {}
    for f in fs:
        src = f.read_bytes()
        tree = parse(src)
        for node in walk(tree.root_node):
            if node.type not in ("class_declaration", "record_declaration", "struct_declaration",
                                 "interface_declaration"):
                continue
            type_name = first_identifier(node, src)
            if not type_name:
                continue
            names = set()
            for child in walk(node):
                if child.type in ("method_declaration", "property_declaration", "field_declaration",
                                  "variable_declarator", "event_declaration", "enum_member_declaration"):
                    n = first_identifier(child, src)
                    if n:
                        names.add(n)
                # constructor: name equals the type name
                if child.type == "constructor_declaration":
                    names.add(type_name)
            members.setdefault(type_name, set()).update(names)
    return members


def member_call_violations(fs, index, members):
    """`Type.Member` where Type is a repo type but does not declare Member (and no using static)."""
    problems = []
    for f in fs:
        src = f.read_bytes()
        tree = parse(src)
        usings, _ = usings_and_namespace(src, tree)
        static_usings = {u for u in usings}  # `using static` is reported separately if needed
        for node in walk(tree.root_node):
            if node.type != "member_access_expression":
                continue
            expr = node.children[0] if node.children else None
            if expr is None or expr.type != "identifier":
                continue
            owner = src[expr.start_byte:expr.end_byte].decode()
            if owner not in index or owner not in members:
                continue
            # (presence check only; locals in `members` make this err toward false negatives)
            member = None
            for child in node.children:
                if child.type in ("identifier", "generic_name"):
                    member = first_identifier(child, src)
                    break
            if member and member not in members[owner]:
                problems.append(f"{f.relative_to(ROOT)}:{node.start_point[0] + 1}: "
                                f"{owner}.{member} is not declared on {owner}")
    return problems


def declared_types(fs):
    index = {}
    for f in fs:
        src = f.read_bytes()
        tree = parse(src)
        ns = []
        for node in walk(tree.root_node):
            if node.type in ("namespace_declaration", "file_scoped_namespace_declaration"):
                for child in node.children:
                    if child.type in ("identifier", "qualified_name"):
                        ns.append(src[child.start_byte:child.end_byte].decode())
                        break
        namespace = ns[0] if ns else ""
        for node in walk(tree.root_node):
            if node.type in ("class_declaration", "record_declaration", "struct_declaration",
                             "interface_declaration", "enum_declaration"):
                name = first_identifier(node, src)
                if name:
                    index[name] = (namespace, f.relative_to(ROOT))
    return index


def usings_and_namespace(src: bytes, tree):
    usings, namespace = set(), ""
    for node in walk(tree.root_node):
        if node.type == "using_directive":
            for child in node.children:
                if child.type in ("identifier", "qualified_name"):
                    usings.add(src[child.start_byte:child.end_byte].decode())
                    break
        if node.type in ("namespace_declaration", "file_scoped_namespace_declaration") and not namespace:
            for child in node.children:
                if child.type in ("identifier", "qualified_name"):
                    namespace = src[child.start_byte:child.end_byte].decode()
                    break
    return usings, namespace


# Fully-qualified BCL types/statics that pass the prefix test are fine; these are the bare
# framework names the codebase calls statically and that no `System.*` using makes obvious.
BCL_NAMES = {
    "Enum", "Array", "Math", "Convert", "Guid", "Console", "Debug", "Stopwatch", "Environment",
    "File", "Directory", "Path", "Task", "ValueTask", "Lazy", "Func", "Action", "Nullable",
    "StringComparer", "Comparer", "Tuple", "Object", "String", "JsonSerializer", "JsonDocument",
    "JsonElement", "JsonValueKind", "CultureInfo", "NumberStyles", "Regex", "RegexOptions",
    "Encoding", "Uri", "TimeSpan", "DateTime", "DateTimeOffset", "Activator", "Type",
}

BCL_SUFFIXES = ("Exception", "Attribute", "Comparer", "Collection", "Extensions")

# Namespaces the projects import implicitly (ImplicitUsings=enable) plus the file's own namespace:
# anything else must appear in a `using` directive for the type to compile.
IMPLICIT_NAMESPACES = {
    "System", "System.Collections.Generic", "System.IO", "System.Linq", "System.Net.Http",
    "System.Threading", "System.Threading.Tasks",
}

# BCL names whose namespace is *not* implicit, so a missing using is a compile error.
BCL_REQUIRED_USING = {
    "CultureInfo": "System.Globalization",
    "NumberStyles": "System.Globalization",
    "ImmutableArray": "System.Collections.Immutable",
    "ImmutableDictionary": "System.Collections.Immutable",
    "ImmutableList": "System.Collections.Immutable",
    "ImmutableHashSet": "System.Collections.Immutable",
    "JsonDocument": "System.Text.Json",
    "JsonElement": "System.Text.Json",
    "JsonValueKind": "System.Text.Json",
    "JsonException": "System.Text.Json",
    "Regex": "System.Text.RegularExpressions",
    "RegexOptions": "System.Text.RegularExpressions",
    "Func": "System",
    "Action": "System",
    "Lazy": "System",
    "TimeSpan": "System",
    "DateTime": "System",
    "Guid": "System",
    "Environment": "System",
    "Math": "System",
    "Array": "System",
    "Enum": "System",
    "Convert": "System",
    "Console": "System",
    "Stopwatch": "System.Diagnostics",
    "HttpClient": "System.Net.Http",
    "HttpRequestMessage": "System.Net.Http",
    "HttpResponseMessage": "System.Net.Http",
    "HttpRequestException": "System.Net.Http",
    "HttpStatusCode": "System.Net",
    "HttpMethod": "System.Net.Http",
    "HttpCompletionOption": "System.Net.Http",
    "Encoding": "System.Text",
    "TextWriter": "System.IO",
}


def is_bcl(name):
    return (name in BCL_NAMES
            or name.startswith(BCL_PREFIXES)
            or name.endswith(BCL_SUFFIXES))


def visible(ns, usings, target):
    if not target:
        return True
    parts = ns.split(".") if ns else []
    for i in range(len(parts), -1, -1):
        prefix = ".".join(parts[:i])
        if target == prefix or target.startswith(prefix + ".") if prefix else True:
            if not prefix:
                continue
            if target == prefix or target.startswith(prefix + "."):
                return True
    if target in usings:
        return True
    for u in usings:
        if target == u or target.startswith(u + "."):
            return True
    return False


def static_class_violations(tree, src: bytes):
    """C# rejects instance members in a static class; the compiler caught this, not the split."""
    problems = []
    for node in walk(tree.root_node):
        if node.type != "class_declaration":
            continue
        modifiers = [src[c.start_byte:c.end_byte].decode() for c in node.children
                     if c.type == "modifier"]
        if "static" not in modifiers:
            continue
        name = first_identifier(node, src) or "?"
        for child in walk(node):
            if child.type in ("method_declaration", "property_declaration",
                              "field_declaration", "event_declaration"):
                mods = [src[c.start_byte:c.end_byte].decode() for c in child.children
                        if c.type == "modifier"]
                if "static" in mods or "const" in mods:
                    continue
                member = first_identifier(child, src) or "?"
                problems.append(f"{child.start_point[0] + 1}: {name}.{member} is an instance "
                                f"member in a static class")
    return problems


def main(argv):
    fs = files()
    bad = 0

    # tree-sitter-c-sharp 0.24 cannot parse relational patterns such as
    # `x is not (A or B)`; these files parse cleanly in Roslyn and are skipped here.
    known_parser_limits = {ROOT / "src/Lattice.Tooling.Stdio/StdioManifestArguments.cs"}

    for f in fs:
        if f in known_parser_limits:
            continue
        tree = parse(f.read_bytes())
        if tree.root_node.has_error:
            print(f"PARSE ERROR: {f.relative_to(ROOT)}")
            bad += 1

    for f in fs:
        viol = static_class_violations(parse(f.read_bytes()), f.read_bytes())
        for v in viol:
            print(f"STATIC CLASS: {f.relative_to(ROOT)}:{v}")
            bad += 1

    index = declared_types(fs)
    print(f"parsed {len(fs)} files, {len(index)} declared types")

    targets = [ROOT / a for a in argv] or []
    for f in targets:
        src = f.read_bytes()
        tree = parse(src)
        usings, namespace = usings_and_namespace(src, tree)
        unresolved = []
        locals_ = local_names(tree, src)
        for name, line in type_positions(tree, src) + static_call_targets(tree, src):
            if name in KEYWORDS or name in locals_:
                continue
            required = BCL_REQUIRED_USING.get(name)
            # Namespaces the SDK imports via ImplicitUsings need no directive in the file;
            # requiring one here would flag any usings-free file that names Enum/Math/Func.
            if (required and required not in IMPLICIT_NAMESPACES and
                    not any(u == required or u.startswith(required + ".") for u in usings)):
                unresolved.append((name, line, f"needs `using {required};`", ""))
                continue
            if name in index and visible(namespace, usings, index[name][0]):
                continue
            if name in index:
                unresolved.append((name, line, f"declared in {index[name][0]}, not visible from {namespace}", index[name][1]))
                continue
            if is_bcl(name) or any(c.islower() for c in name[:1]):
                continue
            unresolved.append((name, line, "no repo declaration and not a known BCL type", ""))
        if unresolved:
            bad += 1
            print(f"\nUNRESOLVED in {f.relative_to(ROOT)}:")
            for name, line, why, where in unresolved:
                print(f"  {f.relative_to(ROOT)}:{line}  {name}  -- {why}"
                      + (f" ({where})" if where else ""))

    members = declared_members(fs)
    for problem in member_call_violations(fs, index, members):
        print(f"MISSING MEMBER: {problem}")
        bad += 1

    print("OK" if bad == 0 else f"{bad} problem(s)")
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
