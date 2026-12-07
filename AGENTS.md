# Steam Game Mods — Agent Entry Point

Three independent Steam mod projects live in this repo:
- `AttentiveClass/` — Worst Class Ever (`attentiveclass.listen`, Workshop `3839479879`)
- `SoulsAgain/` — Worst Class Ever (`soulsagain.parry`, Workshop `3840971156`)
- `NearbyChestCrafting/` — Terraria / tModLoader 1.4.4 (Workshop `3792716757`)

Verify before finishing:
```powershell
python -m tools.repo_policy.check --strict-docs
python -m unittest discover -s tests/policy -v
dotnet run --project AttentiveClass/Source/Tests/Tests.csproj -- AttentiveClass/Package/vocabulary.json AttentiveClass/Package/poetry.json
dotnet run --project SoulsAgain/Source/Tests/RulesTests.csproj
```

Non-negotiable guards:
- Preserve all Workshop/runtime publishing text files (`build.txt`, `changelog.txt`, `description*.txt`, `published-file-id.txt`, `*-LICENSE.txt`, `SOURCES.txt`, `VALIDATION.txt`).
- When bumping a mod version, keep `mod.json` / `build.txt`, `.csproj`, `release-manifest.json`, `Downloads/*.zip`, `Workshop/publish.json`, and READMEs in sync.
- GitHub sync and Steam Workshop publishing are separate actions; never publish to Workshop without explicit user instruction.
