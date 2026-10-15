# Storage chest artwork

The two transparent source images were generated with the built-in image_gen tool. The complete generation prompts are saved in `prompts.json`.

- Sorting chest: teal metal, brass corners and three category indicator gems.
- Transfer chest: violet portable case, cyan transfer crystal and inward arrows.

Run `scripts/Build-StorageSprites.ps1` on Windows to export the game assets. It crops to the visible subject, samples the source at pixel centers using nearest-neighbor scaling and preserves the source alpha. Inventory sprites are 32×28 pixels. The placed chest atlas is 36×38 pixels, containing two 16-pixel columns and rows of 16/18 pixels with two-pixel frame padding. The mod-list icon is 80×80 pixels.

Only the exported PNGs inside `SmartSortStorage` are packaged into the mod.
