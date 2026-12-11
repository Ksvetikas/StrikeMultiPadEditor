# SD-card backup support

## Source layout

The extracted SD-card backup contains:

- `KIT/001.kit` through `KIT/100.kit`
- `WAV/HEAD/<folder>/<number>.had` sample metadata records
- `WAV/LIST` sample index files
- `BACKUP`, `SETUP`, and `LOG` resources

The audio `.wav` files are not required for kit parsing or sample-name resolution.

## Standalone kit structure

The inspected standalone kit files are 9,824 bytes (`0x2660`) and contain:

- `KITH` kit header: `0x260` bytes
- 24 `KITI` records: `0x180` bytes each

The KITI records begin at `0x260` and continue at a fixed `0x180` stride. A standalone file begins with `KITH`; this is the kit header signature and does not mean that the standalone kit is an empty slot.

The editor loads the kit name from the fixed-width field at `0xC0`.

## Sample-reference mapping

For the tested SD-card resources, the two-byte KITI sample reference is interpreted as a big-endian unsigned integer N:

- HAD folder = integer division `N / 100`, formatted as three digits
- HAD file = remainder `N % 100`, formatted as two digits

Examples verified against the actual files:

- `03 7D` = 893 -> `WAV/HEAD/008/93.had` -> `PS MeatKick Soft 1`
- `1E 43` = 7747 -> `WAV/HEAD/077/47.had` -> `PSDW16Head Amb b`

A path-existence cross-check of the assigned layer references in `001.kit` and `002.kit` found 44 assigned references, 35 distinct values, and 44 matching HAD paths.

The stronger full-corpus check scanned all 2,400 KITI records in `BACKUP/KIT/STRIKE_PRESET_KIT.fac`:

- 770 assigned A/B layer references.
- 543 distinct reference values.
- 8,132 HAD metadata files indexed in the SD-card resource tree.
- All 770 assigned references mapped to an existing HAD path; zero missing paths.

This validates the two-byte big-endian number-to-folder/file rule across the factory-kit collection as well as the two standalone kits.

Each HAD file is an `INTH` record. Its sample display name is read from the null-terminated ASCII field beginning at `0x40`. The WAV path is also retained in the HAD metadata.

## Editor support

- `OPEN SD FOLDER` loads the `KIT` files and indexes `WAV/HEAD` metadata.
- The layer editor can change a selected layer's sample reference and velocity low/high bytes. These edits are applied in memory until the user exports the edited kit as a standalone `.kit` file.
- `COPY ALL LAYER DATA` works with either a BKF backup or the extracted SD-card folder.
- `COPY SAMPLE REFERENCE RESULTS` exports a report for either source.
- The existing BKF-only diagnostics and analysis-package exporter remain available when a BKF is loaded.

## Still unresolved

- The mapping from the 24 KITI records to physical pads, triggers, and foot controls is not yet established.
- Some parameter IDs and enum values remain candidates rather than confirmed labels.
- WAV playback and audio analysis are not available from this backup because the WAV payloads were intentionally omitted.
