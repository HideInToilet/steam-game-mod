"""Executable lint rules enforcing steam-game-mod version sync, manifest hashes, Workshop IDs, and assets."""

from __future__ import annotations

import ast
import hashlib
import json
import re
import struct
import subprocess
import xml.etree.ElementTree as ET
from dataclasses import dataclass
from pathlib import Path
from typing import Iterable

from .policy import POLICY, SteamModRepoPolicy

MD_LINK_RE = re.compile(r"!?\[[^\]]*\]\(([^)]+)\)")
CODE_FENCE_RE = re.compile(r"```.*?```", re.DOTALL)
INLINE_CODE_RE = re.compile(r"`[^`]*`")
PNG_SIG = b"\x89PNG\r\n\x1a\n"
SECRET_PATTERNS = (
    ("private-key", re.compile(r"-----BEGIN (?:RSA |OPENSSH |EC |DSA )?PRIVATE KEY-----")),
    ("github-pat", re.compile(r"\b(?:ghp_[A-Za-z0-9]{36}|github_pat_[A-Za-z0-9_]{20,})\b")),
    ("aws-key", re.compile(r"\bAKIA[0-9A-Z]{16}\b")),
)


@dataclass(frozen=True)
class Violation:
    rule: str
    path: str
    message: str

    def format(self) -> str:
        return f"[{self.rule}] {self.path}: {self.message}"


def _sha256_file(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as handle:
        for chunk in iter(lambda: handle.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def _git_tracked_files(repo_root: Path) -> list[str]:
    proc = subprocess.run(
        ["git", "ls-files"],
        cwd=str(repo_root),
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
    )
    if proc.returncode == 0 and proc.stdout.strip():
        return [line.strip().replace("\\", "/") for line in proc.stdout.splitlines() if line.strip()]
    results: list[str] = []
    for item in repo_root.rglob("*"):
        if item.is_file() and ".git" not in item.parts:
            results.append(item.relative_to(repo_root).as_posix())
    return sorted(results)


def _read_csproj_version(path: Path) -> str | None:
    root = ET.fromstring(path.read_text(encoding="utf-8-sig"))
    for elem in root.iter():
        if (elem.tag == "Version" or elem.tag.endswith("}Version")) and elem.text:
            return elem.text.strip()
    return None


def _read_build_txt_version(path: Path) -> str | None:
    for line in path.read_text(encoding="utf-8-sig").splitlines():
        if "=" in line:
            k, v = line.split("=", 1)
            if k.strip() == "version":
                return v.strip()
    return None


def _extract_root_section(readme_text: str, heading_token: str) -> str:
    parts = re.split(r"(?m)^##\s+", readme_text)
    for part in parts[1:]:
        first_line = part.splitlines()[0] if part.splitlines() else ""
        if heading_token in first_line:
            return part
    return ""


def check_version_sync(repo_root: Path) -> list[Violation]:
    """LINT-01: Keep version numbers synchronized across manifests, .csproj, build.txt, zips, and READMEs."""
    violations: list[Violation] = []
    root_readme_path = repo_root / "README.md"
    if not root_readme_path.is_file():
        return [Violation("LINT-01", "README.md", "missing root README.md")]
    root_readme = root_readme_path.read_text(encoding="utf-8-sig")

    # 1. AttentiveClass & SoulsAgain
    for mod_name, csproj_rel in (
        ("AttentiveClass", "AttentiveClass/Source/AttentiveClass.csproj"),
        ("SoulsAgain", "SoulsAgain/Source/SoulsAgain.csproj"),
    ):
        mod_json_path = repo_root / mod_name / "Package/mod.json"
        csproj_path = repo_root / csproj_rel
        mod_readme_path = repo_root / mod_name / "README.md"
        publish_path = repo_root / mod_name / "Workshop/publish.json"

        try:
            ver = str(json.loads(mod_json_path.read_text(encoding="utf-8-sig"))["version"]).strip()
        except Exception as exc:
            violations.append(Violation("LINT-01", f"{mod_name}/Package/mod.json", f"cannot read version: {exc}"))
            continue

        csproj_ver = _read_csproj_version(csproj_path)
        if csproj_ver != ver:
            violations.append(
                Violation("LINT-01", csproj_rel, f"<Version>{csproj_ver}</Version> != mod.json version {ver}")
            )

        zip_rel = f"{mod_name}/Downloads/{mod_name}-{ver}.zip"
        if not (repo_root / zip_rel).is_file():
            violations.append(Violation("LINT-01", zip_rel, f"missing release archive for version {ver}"))

        section = _extract_root_section(root_readme, mod_name)
        if f"版本：{ver}" not in section:
            violations.append(Violation("LINT-01", "README.md", f"{mod_name} section does not match version {ver}"))

        mod_readme = mod_readme_path.read_text(encoding="utf-8-sig")
        if f"版本 {ver}" not in mod_readme:
            violations.append(Violation("LINT-01", f"{mod_name}/README.md", f"missing '版本 {ver}' header"))

        publish_data = json.loads(publish_path.read_text(encoding="utf-8-sig"))
        if ver not in str(publish_data.get("changeNote", "")):
            violations.append(
                Violation("LINT-01", f"{mod_name}/Workshop/publish.json", f"changeNote does not mention version {ver}")
            )

    # 2. NearbyChestCrafting
    build_txt = repo_root / "NearbyChestCrafting/build.txt"
    ncc_ver = _read_build_txt_version(build_txt) if build_txt.is_file() else None
    if not ncc_ver:
        violations.append(Violation("LINT-01", "NearbyChestCrafting/build.txt", "missing version key"))
    else:
        changelog_path = repo_root / "NearbyChestCrafting/changelog.txt"
        first_line = changelog_path.read_text(encoding="utf-8-sig").lstrip().splitlines()[0].strip()
        if first_line != ncc_ver:
            violations.append(
                Violation(
                    "LINT-01",
                    "NearbyChestCrafting/changelog.txt",
                    f"top changelog version '{first_line}' != build.txt version '{ncc_ver}'",
                )
            )
        ncc_section = _extract_root_section(root_readme, "Nearby Chest Crafting")
        if f"版本：{ncc_ver}" not in ncc_section:
            violations.append(
                Violation("LINT-01", "README.md", f"NearbyChestCrafting section does not match build.txt {ncc_ver}")
            )
        ncc_readme = (repo_root / "NearbyChestCrafting/README.md").read_text(encoding="utf-8-sig")
        if f"版本 **{ncc_ver}**" not in ncc_readme:
            violations.append(
                Violation("LINT-01", "NearbyChestCrafting/README.md", f"missing '版本 **{ncc_ver}**'")
            )
    return violations


def check_souls_release_manifest(repo_root: Path) -> list[Violation]:
    """LINT-02: Verify SoulsAgain/release-manifest.json version, byte counts, and SHA-256 digests."""
    violations: list[Violation] = []
    manifest_path = repo_root / "SoulsAgain/release-manifest.json"
    if not manifest_path.is_file():
        return [Violation("LINT-02", "SoulsAgain/release-manifest.json", "missing release-manifest.json")]

    manifest = json.loads(manifest_path.read_text(encoding="utf-8-sig"))
    mod_ver = json.loads((repo_root / "SoulsAgain/Package/mod.json").read_text(encoding="utf-8-sig"))["version"]
    if manifest.get("version") != mod_ver:
        violations.append(
            Violation(
                "LINT-02",
                "SoulsAgain/release-manifest.json",
                f"manifest version {manifest.get('version')} != mod.json {mod_ver}",
            )
        )

    for entry in manifest.get("files", []):
        rel = f"SoulsAgain/Package/{entry['file']}"
        target = repo_root / rel
        if not target.is_file():
            violations.append(Violation("LINT-02", rel, "file listed in release-manifest.json is missing"))
            continue
        actual_bytes = target.stat().st_size
        if actual_bytes != entry["bytes"]:
            violations.append(
                Violation("LINT-02", rel, f"byte size {actual_bytes} != manifest {entry['bytes']}")
            )
        actual_sha = _sha256_file(target)
        if actual_sha != entry["sha256"]:
            violations.append(Violation("LINT-02", rel, f"SHA-256 {actual_sha} != manifest {entry['sha256']}"))

    archive = manifest.get("archive")
    if isinstance(archive, dict):
        arch_rel = f"SoulsAgain/{archive['file']}"
        arch_path = repo_root / arch_rel
        if not arch_path.is_file():
            violations.append(Violation("LINT-02", arch_rel, "archive listed in release-manifest.json is missing"))
        else:
            actual_sha = _sha256_file(arch_path)
            if actual_sha != archive["sha256"]:
                violations.append(
                    Violation("LINT-02", arch_rel, f"archive SHA-256 {actual_sha} != manifest {archive['sha256']}")
                )
    return violations


def check_workshop_ids_and_assets(repo_root: Path, policy: SteamModRepoPolicy = POLICY) -> list[Violation]:
    """LINT-03: Verify pinned Steam Workshop IDs, required publishing files, and icon PNG dimensions."""
    violations: list[Violation] = []
    root_readme = (repo_root / "README.md").read_text(encoding="utf-8-sig")

    for mod_name, expected_id, id_file in policy.workshop_ids:
        if expected_id not in root_readme:
            violations.append(Violation("LINT-03", "README.md", f"missing Workshop ID {expected_id} for {mod_name}"))
        mod_readme = repo_root / mod_name / "README.md"
        if mod_readme.is_file() and expected_id not in mod_readme.read_text(encoding="utf-8-sig"):
            violations.append(
                Violation("LINT-03", f"{mod_name}/README.md", f"missing Workshop ID {expected_id}")
            )
        if id_file:
            p = repo_root / id_file
            if not p.is_file():
                violations.append(Violation("LINT-03", id_file, "missing published-file-id.txt"))
            elif p.read_text(encoding="utf-8-sig").strip() != expected_id:
                violations.append(Violation("LINT-03", id_file, f"Workshop ID != expected {expected_id}"))

    for req_rel in policy.required_publishing_files:
        if not (repo_root / req_rel).is_file():
            violations.append(Violation("LINT-03", req_rel, "required Workshop/runtime publishing file is missing"))

    for rel, exp_w, exp_h, exp_color in policy.required_png_specs:
        p = repo_root / rel
        if not p.is_file():
            violations.append(Violation("LINT-03", rel, "missing required icon PNG"))
            continue
        raw = p.read_bytes()
        if len(raw) < 26 or not raw.startswith(PNG_SIG):
            violations.append(Violation("LINT-03", rel, "invalid PNG header"))
            continue
        w, h, _depth, color_type = struct.unpack(">IIBB", raw[16:26])
        if (w, h, color_type) != (exp_w, exp_h, exp_color):
            violations.append(
                Violation(
                    "LINT-03",
                    rel,
                    f"PNG dimensions/color {(w, h, color_type)} != expected {(exp_w, exp_h, exp_color)}",
                )
            )
    return violations


def check_json_python_urls_and_secrets(
    repo_root: Path, tracked_files: Iterable[str], policy: SteamModRepoPolicy = POLICY
) -> list[Violation]:
    """LINT-04: Validate JSON files, Python syntax, deprecated GitHub owners, and secret hygiene."""
    violations: list[Violation] = []
    for rel in policy.json_files:
        p = repo_root / rel
        if not p.is_file():
            violations.append(Violation("LINT-04", rel, "missing required JSON file"))
            continue
        try:
            json.loads(p.read_text(encoding="utf-8-sig"))
        except Exception as exc:
            violations.append(Violation("LINT-04", rel, f"invalid JSON: {exc}"))

    banned_owner_re = re.compile(
        r"github\.com[:/](?:" + "|".join(re.escape(o) for o in policy.banned_owners) + r")/",
        re.IGNORECASE,
    )

    for rel in tracked_files:
        lower = rel.lower()
        if any(lower.endswith(sfx) for sfx in policy.forbidden_secret_suffixes):
            violations.append(Violation("LINT-04", rel, "sensitive credential/env suffix tracked in Git"))
            continue
        full = repo_root / rel
        if not full.is_file():
            continue
        if rel.endswith(".py"):
            try:
                ast.parse(full.read_text(encoding="utf-8-sig"), filename=rel)
            except SyntaxError as exc:
                violations.append(Violation("LINT-04", rel, f"Python syntax error at line {exc.lineno}: {exc.msg}"))
        if full.suffix.lower() in {".md", ".txt", ".py", ".cs", ".json", ".yml", ".yaml", ".csproj"}:
            text = full.read_text(encoding="utf-8-sig", errors="replace")
            if banned_owner_re.search(text):
                violations.append(Violation("LINT-04", rel, "contains deprecated GitHub owner URL (use HideInToilet)"))
            if not rel.startswith("tests/policy/"):
                for label, pat in SECRET_PATTERNS:
                    if pat.search(text):
                        violations.append(Violation("LINT-04", rel, f"potential secret detected ({label})"))
    return violations


def check_markdown_links(repo_root: Path, tracked_files: Iterable[str]) -> list[Violation]:
    """LINT-05: Verify relative markdown links resolve to existing files or directories."""
    violations: list[Violation] = []
    for rel in tracked_files:
        if not rel.lower().endswith(".md"):
            continue
        full = repo_root / rel
        if not full.is_file():
            continue
        text = full.read_text(encoding="utf-8-sig", errors="replace")
        cleaned = CODE_FENCE_RE.sub("", text)
        cleaned = INLINE_CODE_RE.sub("", cleaned)
        for match in MD_LINK_RE.finditer(cleaned):
            raw_target = match.group(1).strip().strip("<>")
            if not raw_target or raw_target.startswith(("#", "http://", "https://", "mailto:", "file://")):
                continue
            target_no_anchor = raw_target.split("#", 1)[0].split("?", 1)[0]
            if not target_no_anchor:
                continue
            resolved = (full.parent / target_no_anchor).resolve()
            if not resolved.exists():
                violations.append(Violation("LINT-05", rel, f"broken relative link '{raw_target}'"))
    return violations


def check_agents_md(repo_root: Path, strict_docs: bool, policy: SteamModRepoPolicy = POLICY) -> list[Violation]:
    """LINT-06: Keep root AGENTS.md present and concise."""
    agents_path = repo_root / "AGENTS.md"
    if not agents_path.is_file():
        return [Violation("LINT-06", "AGENTS.md", "missing minimal root AGENTS.md")]
    size = agents_path.stat().st_size
    if strict_docs and size > policy.max_agents_md_bytes:
        return [
            Violation(
                "LINT-06",
                "AGENTS.md",
                f"AGENTS.md is {size} bytes (cap {policy.max_agents_md_bytes} bytes); keep rules in lints/tests",
            )
        ]
    return []


def run_all_checks(
    repo_root: Path,
    *,
    strict_docs: bool = False,
    policy: SteamModRepoPolicy = POLICY,
) -> list[Violation]:
    tracked = _git_tracked_files(repo_root)
    violations: list[Violation] = []
    violations.extend(check_version_sync(repo_root))
    violations.extend(check_souls_release_manifest(repo_root))
    violations.extend(check_workshop_ids_and_assets(repo_root, policy))
    violations.extend(check_json_python_urls_and_secrets(repo_root, tracked, policy))
    violations.extend(check_markdown_links(repo_root, tracked))
    violations.extend(check_agents_md(repo_root, strict_docs, policy))
    return violations
