#!/usr/bin/env python3
"""Run one built .NET test assembly through VSTest with Coverlet Cobertura coverage."""

import argparse
import os
from pathlib import Path
import subprocess
import xml.etree.ElementTree as ET


def find_coverlet_adapter(project: Path) -> Path:
    tree = ET.parse(project)
    collector = next(
        (ref for ref in tree.getroot().iter("PackageReference") if ref.get("Include") == "coverlet.collector"),
        None,
    )
    if collector is None or not collector.get("Version"):
        raise RuntimeError(f"coverlet.collector is not declared with a version in {project}")
    package_root = Path(os.environ.get("NUGET_PACKAGES", Path.home() / ".nuget" / "packages"))
    return package_root / "coverlet.collector" / collector.get("Version") / "build" / "net10.0"


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("project", help="Path to the .csproj test project.")
    parser.add_argument("--configuration", default="Release")
    parser.add_argument("--tfm", default="net10.0")
    parser.add_argument("--results-dir", required=True)
    args = parser.parse_args(argv)

    root = Path(__file__).resolve().parents[2]
    project = (root / args.project).resolve() if not Path(args.project).is_absolute() else Path(args.project).resolve()
    assembly = project.parent / "bin" / args.configuration / args.tfm / f"{project.stem}.dll"
    adapter_path = find_coverlet_adapter(project)
    runsettings = root / "scripts" / "testing" / "coverage.runsettings"
    results_dir = (root / args.results_dir).resolve() if not Path(args.results_dir).is_absolute() else Path(args.results_dir).resolve()

    if not assembly.is_file():
        raise FileNotFoundError(f"Test assembly was not found at {assembly}")
    if not adapter_path.is_dir():
        raise FileNotFoundError(f"Coverlet adapter was not found at {adapter_path}")
    if not runsettings.is_file():
        raise FileNotFoundError(f"Coverage runsettings were not found at {runsettings}")

    results_dir.mkdir(parents=True, exist_ok=True)
    # global.json opts dotnet test into Microsoft.Testing.Platform, which does not load
    # Coverlet's VSTest data collector. Run the built assembly through vstest directly.
    command = [
        "dotnet",
        "vstest",
        str(assembly),
        "--collect:XPlat Code Coverage",
        f"/TestAdapterPath:{adapter_path}",
        f"/Settings:{runsettings}",
        f"/ResultsDirectory:{results_dir}",
    ]
    return subprocess.run(command, check=False).returncode


if __name__ == "__main__":
    raise SystemExit(main())
