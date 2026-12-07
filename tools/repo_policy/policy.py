"""Typed single-source policy invariants for steam-game-mod."""

from __future__ import annotations

from dataclasses import dataclass


@dataclass(frozen=True)
class SteamModRepoPolicy:
    banned_owners: tuple[str, ...] = ("lylei5", "liylei666-hub")
    workshop_ids: tuple[tuple[str, str, str | None], ...] = (
        ("AttentiveClass", "3839479879", "AttentiveClass/Workshop/published-file-id.txt"),
        ("SoulsAgain", "3840971156", "SoulsAgain/Workshop/published-file-id.txt"),
        ("NearbyChestCrafting", "3792716757", None),
    )
    required_png_specs: tuple[tuple[str, int, int, int], ...] = (
        ("NearbyChestCrafting/icon.png", 80, 80, 6),
        ("NearbyChestCrafting/icon_workshop.png", 512, 512, 6),
    )
    required_publishing_files: tuple[str, ...] = (
        "AttentiveClass/Package/ECDICT-LICENSE.txt",
        "AttentiveClass/Package/POETRY-LICENSE.txt",
        "AttentiveClass/Workshop/description.bbcode.txt",
        "AttentiveClass/Workshop/published-file-id.txt",
        "SoulsAgain/Package/KENNEY-LICENSE.txt",
        "SoulsAgain/Package/Audio/Voices/SOURCES.txt",
        "SoulsAgain/Workshop/description.bbcode.txt",
        "SoulsAgain/Workshop/published-file-id.txt",
        "NearbyChestCrafting/build.txt",
        "NearbyChestCrafting/changelog.txt",
        "NearbyChestCrafting/description.txt",
        "NearbyChestCrafting/description_workshop.txt",
    )
    json_files: tuple[str, ...] = (
        "AttentiveClass/Package/mod.json",
        "AttentiveClass/Package/vocabulary.json",
        "AttentiveClass/Package/poetry.json",
        "AttentiveClass/Workshop/publish.json",
        "AttentiveClass/settings.example.json",
        "SoulsAgain/Package/mod.json",
        "SoulsAgain/Workshop/publish.json",
        "SoulsAgain/release-manifest.json",
        "SoulsAgain/settings.example.json",
    )
    max_agents_md_bytes: int = 1500
    forbidden_secret_suffixes: tuple[str, ...] = (
        ".env",
        ".pem",
        ".key",
        ".ppk",
        ".p12",
        ".secret",
    )


POLICY = SteamModRepoPolicy()
