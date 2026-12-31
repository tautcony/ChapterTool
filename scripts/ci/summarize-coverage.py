#!/usr/bin/env python3
"""Render Cobertura and Vitest coverage summaries as Markdown and append to GITHUB_STEP_SUMMARY."""

import argparse
from collections import defaultdict
import json
import os
from pathlib import Path
import xml.etree.ElementTree as ET


def normalize_assembly(name: str) -> str:
    return name[:-4] if name.endswith(".dll") else name


def normalize_path(path: str) -> str:
    normalized = path.replace("\\", "/")
    return normalized[4:] if normalized.startswith("src/") else normalized


def merge_cobertura_dir(directory: Path) -> list[tuple[str, int, int, int, int]]:
    line_hits: dict[str, dict[tuple[str, int], int]] = defaultdict(lambda: defaultdict(int))
    branch_hits: dict[str, dict[tuple[str, int], tuple[int, int]]] = defaultdict(dict)
    xml_files = sorted(directory.rglob("coverage.cobertura.xml")) if directory.is_dir() else []

    for xml_file in xml_files:
        root = ET.parse(xml_file).getroot()
        for pkg in root.findall("./packages/package"):
            asm = normalize_assembly(pkg.attrib.get("name", ""))
            if asm == "ChapterTool.TestSupport":
                continue
            _collect_package(pkg, asm, line_hits[asm], branch_hits[asm])

    rows: list[tuple[str, int, int, int, int]] = []
    for asm in sorted(line_hits):
        lc = sum(1 for h in line_hits[asm].values() if h > 0)
        lt = len(line_hits[asm])
        bc = sum(c for c, _ in branch_hits[asm].values())
        bt = sum(t for _, t in branch_hits[asm].values())
        rows.append((asm, lc, lt, bc, bt))
    return rows


def _collect_package(
    pkg: ET.Element,
    asm: str,
    asm_lines: dict[tuple[str, int], int],
    asm_branches: dict[tuple[str, int], tuple[int, int]],
) -> None:
    del asm
    for cls in pkg.findall("./classes/class"):
        fpath = normalize_path(cls.attrib.get("filename", ""))
        if fpath.endswith(".g.cs") or fpath.endswith(".axaml"):
            continue
        for line in cls.findall("./lines/line"):
            key = (fpath, int(line.attrib["number"]))
            hits = int(line.attrib["hits"])
            asm_lines[key] = max(asm_lines[key], hits)
            if line.attrib.get("branch", "").lower() == "true":
                _merge_branch(asm_branches, key, line.attrib.get("condition-coverage", ""))


def _merge_branch(
    asm_branches: dict[tuple[str, int], tuple[int, int]],
    key: tuple[str, int],
    condition_coverage: str,
) -> None:
    if "(" not in condition_coverage or "/" not in condition_coverage:
        return
    fraction = condition_coverage.split("(", 1)[1].split(")", 1)[0]
    covered_s, total_s = fraction.split("/", 1)
    covered, total = int(covered_s), int(total_s)
    prev_cov, prev_tot = asm_branches.get(key, (0, total))
    asm_branches[key] = (max(prev_cov, covered), max(prev_tot, total))


def format_pct(covered: int, total: int) -> str:
    return f"{covered / total * 100:.2f}%" if total > 0 else "—"


def render_cobertura_markdown(rows: list[tuple[str, int, int, int, int]]) -> list[str]:
    if not rows:
        return ["_No Cobertura coverage XML files found._"]
    lines = [
        "### C# Coverage",
        "",
        "| Assembly | Lines | Covered / Total | Branches |",
        "| --- | ---: | ---: | ---: |",
    ]
    tot_lc = tot_lt = tot_bc = tot_bt = 0
    for asm, lc, lt, bc, bt in rows:
        tot_lc += lc
        tot_lt += lt
        tot_bc += bc
        tot_bt += bt
        lines.append(f"| `{asm}` | {format_pct(lc, lt)} | {lc} / {lt} | {format_pct(bc, bt)} |")
    lines.append(f"| **Total** | **{format_pct(tot_lc, tot_lt)}** | **{tot_lc} / {tot_lt}** | **{format_pct(tot_bc, tot_bt)}** |")
    return lines


def render_node_markdown(summary_path: Path) -> list[str]:
    if not summary_path.is_file():
        return ["_No Node.js coverage summary found._"]
    data = json.loads(summary_path.read_text(encoding="utf-8"))
    total = data.get("total", {})
    lines = [
        "### Node.js Coverage (`@chaptertool/node`)",
        "",
        "| Metric | Coverage | Covered / Total |",
        "| --- | ---: | ---: |",
    ]
    for key, label in (("statements", "Statements"), ("branches", "Branches"), ("functions", "Functions"), ("lines", "Lines")):
        metric = total.get(key, {})
        pct = metric.get("pct", 0)
        cov = metric.get("covered", 0)
        tot = metric.get("total", 0)
        lines.append(f"| {label} | {pct:.2f}% | {cov} / {tot} |")
    return lines


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--title", default="Coverage Report")
    parser.add_argument("--cobertura", type=Path, help="Directory searched recursively for coverage.cobertura.xml.")
    parser.add_argument("--node-summary", type=Path, help="Path to Vitest coverage-summary.json.")
    args = parser.parse_args(argv)

    sections = [f"## {args.title}", ""]
    if args.cobertura is not None:
        sections.extend(render_cobertura_markdown(merge_cobertura_dir(args.cobertura)))
        sections.append("")
    if args.node_summary is not None:
        sections.extend(render_node_markdown(args.node_summary))
        sections.append("")

    markdown = "\n".join(sections).rstrip() + "\n"
    print(markdown)

    summary_file = os.environ.get("GITHUB_STEP_SUMMARY")
    if summary_file:
        with Path(summary_file).open("a", encoding="utf-8") as handle:
            handle.write(markdown + "\n")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
