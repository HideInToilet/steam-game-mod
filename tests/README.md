# Nearby Chest Crafting runtime tests

These are tModLoader test mods. Run only with a separate `-tmlsavedirectory`; they change in-memory world/player state and exit the process after reporting results. Do not enable them in a normal game profile.

Build the production mod first, then build each test folder with tModLoader's `-server -nosteam -tmlsavedirectory <isolated-directory> -build <test-source-folder>` command. Run commands from the tModLoader installation directory so its bundled libraries resolve correctly.

## NearbyMagicTests

Enable NearbyChestCrafting, MagicStorage 0.7.0.11, SerousCommonLib 1.0.6.2, SmartSortStorage 0.1.6 and NearbyMagicTests in the isolated profile's `Mods/enabled.json`. Copy their `.tmod` files into that profile's `Mods` directory. Start a dedicated server with `-world <isolated-directory>/Worlds/Integration.wld -autocreate 1 -worldname Integration -port 7789`. Tests run on world load, create temporary storage fixtures, and exit without saving the fixtures. Expected output: `INTEGRATION PASS 23`.

## NearbyChestCraftingTests

In a second isolated profile, enable only NearbyChestCrafting and NearbyChestCraftingTests. Launch with `-server -nosteam -tmlsavedirectory <second-isolated-directory>`. Tests run after recipe setup and exit without loading a world. Expected output: `RESULT: 12 passed, 0 failed`.

Validated with tModLoader 2026.9.3.1 on 2026-11-30. The packet tests exercise serialization and production handlers inside one process; they are not a two-computer network test.
