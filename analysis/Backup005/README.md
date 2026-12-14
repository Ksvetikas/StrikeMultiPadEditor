# Backup005 reverse-engineering analysis

Source: `Backup005.bkf`  
Size: 153,079,310 bytes  
SHA-256: `3343cf6d2e730fc8b64ed2aba446075a49c890020a0819662128fabb2fa0845b`

## Inventory

The backup contains 97 directory entries:

| Type | Count |
|---|---:|
| KITC | 12 |
| KITH | 58 |
| WLTH | 1 |
| SLTH | 4 |
| INTH | 11 |
| RIFF | 11 |

There are 1,584 KITI signature matches in kit payloads: 12 KITC entries × 16 matches and 58 KITH entries × 24 matches.

## Confirmed observations from this backup

- The BKF directory contains 97 `FILEH` markers.
- The little-endian 32-bit value at `FILEH + 0x10` is used as the next-entry offset for the first 96 entries.
- Entry payload begins at `FILEH + 0x180` in the entries inspected.
- The first 70 entries have 10,240-byte spans; later entry spans vary.
- The kit payload region within each of the first 70 entries is 9,856 bytes.
- The KITI records occupy 9,824 bytes (`0x2660`) in both layouts: 16 × `0x180` for KITC, or 24 × `0x180` beginning at `+0x260` for KITH.
- The remaining 32 bytes at the end of each kit payload region are now retained separately as unclassified trailing bytes. Their meaning is not established.
- The application kit reader now follows the `FILEH + 0x10` next-entry pointer instead of assuming every backup entry is 10,240 bytes.
- The final next-entry pointer is 18 bytes beyond physical EOF; physical EOF is used as the final inventory boundary.
- Eleven embedded RIFF/WAVE payloads were extracted using their RIFF-declared lengths.
- The extracted audio inventory identifies all 11 payloads as PCM, stereo, 44.1 kHz, 16-bit.

## Sample-reference examples

| KITI reference | Translation record | Sample-name record | Resolved name |
|---|---|---:|---|
| `1F83` | `1F83 9F80 5040 0000` | `0x003F` | `17 TimpF#1 b` |
| `1F9C` | `1F9C 9F9D 505D 0000` | `0x005C` | `808Low` |

These are verified examples in this backup, not proof that every reference follows the same indexing rule.

## Interpretation cautions

- KITI blocks at offsets `+0x80` and `+0xE0` are recorded as candidate layer blocks; their semantic interpretation remains provisional.
- Signature hits and byte-pattern matches are structural evidence, not a complete firmware specification.
- The relationship between embedded RIFF entries and individual kit slots remains to be established.
- No original backup bytes were modified.

## Files in this repository

- [BKF entry inventory](bkf_entry_inventory.csv)
- [Embedded audio inventory](embedded_audio_inventory.csv)

The full local analysis ZIP also contains the 11 extracted WAV files and a detailed KITI-reference inventory. It is approximately 120 MB and is not included in this repository commit. The 700 KB detailed KITI CSV is also retained in the local analysis ZIP rather than duplicated here.

## Current sample-metadata work

- The application sample-metadata scanner walks the BKF directory using the `FILEH + 0x10` next-entry pointer.
- It identifies HAD files from their FILEH filename fields and reads the embedded sample-name text and WAV PATH marker from each HAD entry's INTH payload.
- In Backup005, all 11 HAD entries contain one matching path. For example, `48.had` contains `Bomfunk_MC_s_-_F` and `\\080\\48.wav`; `55.had` contains `Verse` and `\\080\\55.wav`.
- The earlier scanner incorrectly searched the RIFF/WAV entries for these PATH markers. It now searches inside the HAD entry, where the metadata actually resides.
- The current assigned-reference result is 17 distinct references: 15 direct full-catalogue identifiers, 2 factory-translation fallbacks (`1F 83` and `1F 9C`), and 0 unresolved.
- The previous whole-backup name-pattern scan matched the same 15 names inside `wave_list_sort_name.lst`; these are catalogue records, not independent per-layer metadata. The application now classifies them as full sample-catalogue matches.
- **New numeric mapping discovered in Backup005:** for every HAD file number `N`, the 16-bit catalogue/KITI identifier equals decimal `8000 + N`. Equivalently, the identifier is `0x1F40 + N`. All 11 HAD suffixes produce a direct identifier present in `wave_list_sort_name.lst`.
- The mapping is corroborated by the embedded name text and WAV path for all 11 records. Examples: `55.had` -> decimal 8055 -> identifier `1F77` -> catalogue name `Verse` -> `\\080\\55.wav`; `75.had` -> decimal 8075 -> identifier `1F8B` -> catalogue name `TRAIMO~1` -> `\\080\\75.wav`.
- The two references actually assigned in this backup that map to HAD files are `1F77` (Verse) and `1F8B` (TRAIMO~1). The other nine HAD records also have matching catalogue identifiers, but are not assigned in the 17 distinct references in this backup.
- Nine of the 11 derived identifiers also occur in the factory translation table; two (`1FA0`, `1FA1`) do not. Factory translation names can differ from the current full-catalogue/HAD sample names, so the direct catalogue identifier is the preferred lookup.
- The combined report now prints a numeric HAD-to-catalogue/KITI cross-check, including whether each derived reference is assigned in this backup, rather than describing the relationship as name-only correlation.

## Next steps

1. Build and run the updated Windows application against `Backup005.bkf`; verify the corrected source counts, all 11 HAD/WAV rows, and the two text-name correlations.
2. Establish whether the two candidate name correlations (`Verse` and `TRAIMO~1`) can be proven as direct KITI-reference-to-HAD links from the binary structure.
3. Establish which KITI regions correspond to actual pad/layer slots, keeping the logical KITI record count distinct from the hardware's physical controls.
4. Validate candidate parameter IDs through controlled backup comparisons.


## Parameter cross-reference progress

The official Alesis Strike MultiPad User Guide was checked against the
parameter distributions extracted from all 1,584 KITI records and 3,168
layer parameter tables in Backup005.

- KITI ID 00 matches Kit Level: value 90 and metadata 00 64 in all 1,584
  records, matching the documented 0-100 range and default 90.
- KITI IDs 09, 10, 11 and 12 are consistent with Curve, Fixed Level,
  Sensitivity and Threshold respectively. The observed values match the
  documented defaults/ranges, but the manual does not publish binary IDs.
- Layer ID 09 is a Playback Mode candidate: its four observed codes are
  0, 1, 2 and 5. Code 5 is a strong RoundRobin candidate based on the
  paired-layer pattern; code 0 is a OneShot candidate, while 1=Alter and
  2=Loop remain tentative menu-order inferences.
- Layer ID 19 is a Poly/Mono candidate: it stores two values, 0 and 1,
  matching the manual's two choices. All 47 zero values occur in one Empty
  KITH template; all 17 assigned layers store 1. This distribution may
  reflect template state rather than a user-facing setting. The value-to-
  label mapping remains unknown.
- Layer IDs 1A and 1B form a Fade In/Fade Out candidate pair; both have
  metadata 00 64, matching the documented Off/1-100% range. Their order
  is not established.
- Layer ID 1C is a Priority candidate; metadata 00 02 matches the three
  documented Low/Medium/High choices. Numeric code mapping is unknown.
- Layer IDs 10 and 18 remain unidentified.

Important distinction: KITI ID 09 is the Curve candidate; layer ID 09 is
the Playback Mode candidate. They belong to separate parameter tables.

Manual source:
https://cdn.inmusicbrands.com/alesis/StrikeMultipad/strike-multipad-user-guide-v1_0.pdf

Additional observation: layer ID 09 code 5 occurs on both assigned waves of the single dual-assigned example in Backup005, making RoundRobin a candidate; this is not yet a confirmed enum mapping.


## Additional parameter and descriptor findings (2026-12-06)

A further pass over all 1,584 KITI records and 3,168 layer parameter
entries produced these refinements:

- Layer ID 10 is a Velocity Low candidate: every layer stores value 0
  with metadata 00 7F. This fits the documented lower velocity limit
  range, but no non-default value is present to confirm it.
- Layer ID 1C is a Priority candidate: every layer stores value 0 with
  metadata 00 02, matching the documented three-choice range. The
  possible meaning of code 0 as Low is not confirmed.
- Layer ID 18 remains unidentified. Its value is 0 with metadata 00 FF;
  it does not cleanly match the documented Velocity High default/range.
- Layer IDs 1A/1B remain weak Fade In/Fade Out candidates; all values are
  zero, so their order and meaning cannot be determined here.
- Layer ID 09 code 5 occurs on both assigned, full-velocity-range layers
  at CUSTOM DRUMS position 5. This is consistent with the manual's
  RoundRobin behavior, which links the two waves, but is not proof of
  the numeric enum mapping.

Descriptor bytes +0x10..+0x17 form two stable KITI position families:
KITH positions 0-10 use A=10 03 01 00 / B=08 01 01 00; positions
11-23 use A=B=08 01 00 00. KITC positions 1-2 and 3-15 follow the
same respective families, while position 0 varies by kit. The split
correlates with two stable MIDI-note groups, but the hardware/control
meaning of the groups is unknown.

KITI header flags +0x18/+0x19 are zero in all KITH records. Nonzero
values occur only in ten KITC records: CUSTOM DRUMS position 4,
Lenny Kravitz position 0, and SONGS 1.0-8.0 position 0. Their bit
meanings remain unknown.

The application decoder and detailed parameter notes have been updated
to reflect these candidates without treating them as confirmed IDs.


## Pad-menu parameter candidates from metadata (2026-12-06)

The remaining KITI IDs are constant in all 1,584 records, so their meanings
cannot be established from value variation in Backup005. However, several
metadata bytes match the option counts documented in the Alesis Pad menu:

- KITI ID 0F has metadata 00 05, consistent with the six Stop Mode choices.
- KITI ID 13 has metadata 00 07, consistent with the seven Play Mode choices.
- KITI ID 15 has metadata 00 01, consistent with the two Sound On/Off states.
- KITI ID 0C has metadata 00 10, which could fit Sync Group (Off plus 1-16)
  or one of the 17-choice LED color controls; ambiguous.
- KITI ID 14 has metadata 00 0D. Control Mode is a possible association,
  but the manual's documented list has 12 choices, not an exact match.
- KITI IDs 0E and 17 both store value 40 and metadata 00 10. They may form
  a paired setting; Play Beat and Stop Beat are a possible pair from the
  manual, but the mapping is unconfirmed.

These are candidate associations only. The values do not vary in Backup005,
and the manual does not publish binary parameter IDs.


### Descriptor-family cross-check (2026-12-06)

A follow-up comparison shows the descriptor families are not determined
solely by MIDI Note Output. Note 43 appears in both families (KITH positions
9 and 16; KITC positions 1 and 8). Notes 37 and 38 also occur in both
families across KITH and KITC. Therefore, the descriptor split is tied to
KITI slot structure rather than being a direct MIDI-note classification.
Its hardware/control meaning remains unknown; no physical pad, trigger, or
footswitch mapping is claimed.

The nonzero KITI header flags remain limited to eight SONGS position-0
records (03 03), CUSTOM DRUMS position 4 (00 03), and Lenny Kravitz
position 0 (01 00). Their bit meanings remain unknown.


### KITI record-count versus visible controls

Alesis documentation describes 9 built-in pads, 6 external trigger
selections (T1-T5 and HH), and 4 footswitch selections (FS1-FS4), or
19 visible controls. Backup005 contains 24 KITI records per KITH template
and 16 per KITC kit. This mismatch means KITI position must not be
assumed to map one-to-one to a visible control across both record types.
The extra five KITH records and missing three KITC records remain
unexplained; they are not labelled as reserved or assigned to specific
hardware inputs.

References:
- https://cdn.inmusicbrands.com/alesis/StrikeMultipad/strike-multipad-user-guide-v1_0.pdf
- https://support.alesis.com/support/solutions/articles/69000840182-alesis-strike-multipad-frequently-asked-questions


## Kit-effect record structure (2026-12-06)

A direct byte comparison of all 12 KITC payloads and the 58 KITH templates
found three repeated 0x38-byte records in the shared kit-header area:

| Slot | Record start | 16-bit field at record +0x06 | Active marker |
|---|---:|---:|---:|
| 1 | 0x12C | 0x0000 or 0x0001 | record +0x36 = A5 A8 |
| 2 | 0x164 | 0x002D or 0x002E | record +0x36 = A5 A8 |
| 3 | 0x19C | 0x0027 | record +0x36 = A5 A8 |

The three-record count and location in the kit header are a strong structural
match for the three Kit FX slots documented by Alesis. The 16-bit fields are
recorded as candidate effect-type codes, not decoded effect names. In this
backup, the marker appears at the end of populated records and is absent for
unpopulated records. All 58 KITH templates have no active markers in these
three records.

Observed KITC records:

| Kit file | Kit name | Slot 1 | Slot 2 | Slot 3 |
|---|---|---|---|---|
| 031.kit | CUSTOM DRUMS | 0x0001 active | 0x002E active | 0x0027 inactive |
| 032.kit | Lenny Kravitz - | 0x0000 active | 0x002D inactive | 0x0027 inactive |
| 033.kit | SONGS 1.0 | 0x0000 active | 0x002E active | 0x0027 inactive |
| 034.kit | SONGS 2.0 | 0x0000 active | 0x002E active | 0x0027 inactive |
| 035.kit | SONGS 3.0 | 0x0000 active | 0x002E active | 0x0027 inactive |
| 036.kit | SONGS 4.0 | 0x0000 active | 0x002E active | 0x0027 inactive |
| 037.kit | SONGS 5.0 | 0x0000 active | 0x002E active | 0x0027 inactive |
| 038.kit | SONGS 6.0 | 0x0000 active | 0x002E active | 0x0027 inactive |
| 039.kit | SONGS 7.0 | 0x0000 active | 0x002E active | 0x0027 inactive |
| 040.kit | SONGS 8.0 | 0x0000 active | 0x002E active | 0x0027 inactive |
| 041.kit | Empty | 0x0000 active | 0x002D active | 0x0027 active |
| 042.kit | Empty | 0x0000 inactive | 0x002D inactive | 0x0027 inactive |

The KITC-only prefix between the 0x260-byte common header and KITI begins
at payload +0x260 and is 0xC00 bytes long (16 × 0xC0). It contains repeated
binary structures and text such as "Empty", as well as sample-reference-like
16-bit values. Its purpose is not decoded; it is not labelled as effects.

No separate Master FX, Master Compressor, or Master EQ records have yet been
located in Backup005. They may be stored in another global/system structure
or in a region not yet identified. The three Kit FX record candidates above
do not establish the Master FX layout or any effect parameter names.


## Playback Mode ID 09 — refined code evidence

The 3,168 layer parameter records contain code 0 (3,148 occurrences),
code 1 (17), code 2 (1), and code 5 (2). The two code-5 records are both
assigned layers in CUSTOM DRUMS KITI position 6. Alesis' official FAQ says
RoundRobin automatically sets both layers to RoundRobin. This paired-layer
behavior makes **code 5 a strong RoundRobin candidate**.

Code 0 is the common/default value and is a **OneShot candidate**, but
that mapping is not proven. Codes 1 and 2 remain unresolved between
**Alter** and **Loop**; do not assign their exact meanings yet.

Reference:
https://support.alesis.com/support/solutions/articles/69000840182-alesis-strike-multipad-frequently-asked-questions


### Tentative Playback Mode ordering for codes 1 and 2

The menu order documented by Alesis is OneShot, Alter, Loop, RoundRobin. The observed codes 0, 1, 2, and 5 fit a plausible mapping of 0=OneShot, 1=Alter, 2=Loop, and 5=RoundRobin. The first and fourth assignments have supporting behavioral/default evidence, but codes 1 and 2 are not yet independently verified: code 1 occurs in the first position of SONGS templates, while the sole code-2 occurrence is Lenny Kravitz position 0. The current repository does not include the full sample-level layer dump for those templates. Treat 1=Alter and 2=Loop as menu-order candidates, not confirmed enum values. The manual also says Loop automatically forces Mono; a confirmed Poly/Mono decode in a code-2 record would provide an independent cross-check.


## KITH template investigation (2026-12-09)

The first three 256 KiB source chunks of the authoritative Backup005 text
export were decoded and the original directory entries inspected directly.
The 58 KITH entries occupy directory entries 12-69 (zero-based entry
indices 12-69; FILEH offsets 122,944 through 706,624).

Observed facts:

- All 58 KITH payloads contain the name string "Empty" at payload offset
  0xC0. None contains a distinct factory-kit name.
- Every KITH payload contains 24 KITI records, beginning at payload offset
  0x260, with a 0x180-byte record stride.
- The 58 KITH payloads are almost byte-identical. Comparing all 9,856
  payload bytes, only 48 byte positions vary: one byte at payload offset
  0x08, plus 47 layer-field positions repeated through the 24 KITI records.
- 57 KITH entries share one template pattern. One outlier (directory entry
  index 41, FILEH offset 419,904) has the alternate pattern. At the 47
  variable layer-field positions, the common template stores 0x01 and the
  outlier stores 0x00. The remaining layer position that is not variable
  stays at its common value.
- These 47 zero values are the same single-template pattern previously
  counted in the Layer ID 19 analysis. They do not represent 47 separate
  factory kits or factory parameter presets.

Interpretation:

The KITH entries in Backup005 are repeated empty-slot/template records,
not a collection of named original factory kits. Their 24-record layout
differs from the 16-record KITC layout. They may still be useful as
structural/default templates, but they do not provide a named factory-kit
bank from which to decode the settings of original kits.

The 12 KITC entries in this backup are named CUSTOM DRUMS, Lenny Kravitz -,
SONGS 1.0 through SONGS 8.0, and two Empty entries. These are the kits
actually present in this particular user backup; their names alone do not
establish that they are the original factory kit bank.

The inspected firmware 1.3 resources provide UI labels and sample/effect
resources, but no complete factory kit records have been identified so
far. Absence of identified records is not proof that no such data exists
elsewhere in the firmware image.


### Additional check of the named KITC entries

The 12 KITC payloads were also checked for assigned Layer A/B sample
references in all 16 KITI records:

| KITC name | Assigned Layer A | Assigned Layer B |
|---|---:|---:|
| CUSTOM DRUMS | 6 | 5 |
| Lenny Kravitz - | 4 | 0 |
| SONGS 1.0 | 0 | 0 |
| SONGS 2.0 | 0 | 0 |
| SONGS 3.0 | 0 | 0 |
| SONGS 4.0 | 0 | 0 |
| SONGS 5.0 | 1 | 0 |
| SONGS 6.0 | 0 | 0 |
| SONGS 7.0 | 1 | 0 |
| SONGS 8.0 | 0 | 0 |
| Empty | 0 | 0 |
| Empty | 0 | 0 |

This confirms that the SONGS 1.0-8.0 records in Backup005 are mostly empty
or very sparsely assigned, not a complete bank of populated factory kits.
The two non-empty examples are SONGS 5.0 with one assigned reference
(1F 9C) and SONGS 7.0 with one assigned reference (1F 83). Their origin
(user-created versus factory-provided placeholder) is not established.


### Follow-up: exact Layer ID 19 pattern in the exceptional KITH template (2026-12-10)

A fresh byte-level recheck of the first three authoritative Backup005 text-export
parts confirms the exceptional empty KITH template precisely:

- It is directory entry index 41 (zero-based), at FILEH offset 419,904.
- Its payload header byte at +0x08 is 0x3F; the other 57 KITH templates use
  0x6E.
- In each KITI record, the Layer ID 19 value byte is at layer-relative +0x1D
  (A layer at KITI +0x80, B layer at KITI +0xE0). The preceding byte at each
  location is 0x19, confirming the parameter ID rather than merely matching
  an assumed offset.
- The exceptional template stores value 0 in 47 of these 48 layer positions.
  The sole exception is KITI position 0, Layer B, which remains value 1.
- The other 57 KITH templates store value 1 in all 48 positions.

This confirms that the 47 zero values are a coordinated template-wide pattern
in Layer ID 19, accompanied by a distinct header byte. It strengthens the
possibility that ID 19 participates in a KITH template/configuration state.
It does not prove that the field is Poly/Mono, identify the header byte, or
establish the 0/1 meaning. The exact Poly/Mono UI label and two-state metadata
still make that a plausible candidate, but a device-side comparison remains
necessary before treating it as decoded.


### Layer-header velocity-zone cross-check (2026-12-10)

A fresh parse of all 70 kit payloads in the first three authoritative
Backup005 export parts (12 KITC and 58 KITH) rechecked all 3,168 layer
blocks using the correct per-type KITI start offsets: KITC at payload
+0xE60 and KITH at payload +0x260.

- Layer-header byte +0x02 has values 0, 71, 76, 100, and 101. A value
  of 0 occurs in 3,164 of 3,168 layers.
- Layer-header byte +0x03 has values 60, 70, 75, 99, and 127. A value
  of 127 occurs in 3,164 of 3,168 layers.
- The eight non-default boundary records form four two-layer velocity
  splits in CUSTOM DRUMS, at zero-based KITI positions 0, 3, 4, and 7:
  0-99 / 100-127; 0-75 / 76-127; 0-60 / 101-127; and 0-70 / 71-127.
  The 0-60 / 101-127 pair leaves a gap from 61 through 100 in the stored
  ranges; preserve it rather than filling it in during decoding.
- Firmware 1.3 contains the exact UI labels "Velocity Low:" and
  "Velocity High:". Together with the 0-127 boundary values and the
  paired ranges above, this strongly confirms layer-header +0x02 =
  Velocity Low and +0x03 = Velocity High. These are not parameter IDs
  0x10 or 0x18 in the layer parameter table.
- Auxiliary byte +0x05 is 1 in only one of the 3,168 layers (the Lenny
  Kravitz Verse layer); the other 3,167 store 0. This remains an
  unexplained auxiliary flag and is not being assigned a meaning.

The corrected parse confirms the full 3,168-layer inventory and the
previous parameter distributions: Layer ID 09 has values 0/1/2/5 in
3,148/17/1/2 records, while Layer ID 19 has 3,121 values of 1 and 47
values of 0. The earlier 47-zero KITH-template pattern is therefore
consistent with the complete per-layer count.



## Firmware 1.3 parameter-label cross-check (2026-12-10)

The reversible text export of the authoritative `LDST_UPD.DAT` release
was decoded at firmware part 0009 (original-file offset 0x200000). A contiguous
resource-string table contains the following exact labels:

- `Playback Mode:` at part offset 0x214E2
- `Poly/Mono:` at 0x2176F
- `Fade In:` at 0x2169E
- `Fade Out:` at 0x218B5
- `Prior:` at 0x21822 and `Priority:` at 0x21938
- `Velocity High:` at 0x215CE and `Velocity Low:` at 0x21920

These are UI/resource strings, not binary parameter-ID tables. Their proximity
in the resource block does not establish a numeric ID mapping. The presence
of both `Prior:` and `Priority:` suggests two display/resource
variants, so neither should be mistaken for an additional parameter.

The official Alesis User Guide independently documents:
- Fade In and Fade Out: Off or 1-100%.
- Prior: Low, Medium, High.
- Poly/Mono: Mono or Poly; Loop playback automatically forces Mono.
- Playback Mode: OneShot, Alter, Loop, RoundRobin.

This improves the candidate assessment:
- Layer ID 1A / 1B remain the Fade In / Fade Out pair candidates. Their
  metadata maximum 0x64 (100) matches the documented 1-100% ceiling, with
  zero plausibly representing Off. The order remains unknown because both
  values are zero in Backup005.
- Layer ID 1C remains the strongest Priority candidate: metadata 00 02
  represents three possible values (0-2), matching Low/Medium/High. All
  Backup005 values are zero, so the code-to-label mapping is unknown.
- Layer ID 19 remains a Poly/Mono candidate, but its binary value polarity
  is not resolved. Alesis documents that Loop automatically sets Mono;
  this is relevant context, not proof that ID 19 value 1 means Mono.
- The distinct `Playback Mode:` label supports keeping layer ID 09
  separate from KITI-level pad `Play Mode:` ID 13.

No decoder labels or numeric enum mappings were changed from this pass.

Sources:
- Firmware 1.3 release/export manifest:
  https://github.com/Ksvetikas/StrikeMultiPadEditor/releases/tag/Strike-Multipad-Feature-Update-v1_3
- Alesis Strike MultiPad User Guide, page 18:
  https://cdn.inmusicbrands.com/alesis/StrikeMultipad/strike-multipad-user-guide-v1_0.pdf



## Firmware option-string sequence (2026-12-10)

A further decode of firmware part 0008 found a contiguous, 16-byte-stride
string sequence at part-relative offsets 0x28E00 through 0x28E40:

| Part-relative offset | String | Candidate zero-based index |
|---:|---|---:|
| 0x28E00 | OneShot | 0 |
| 0x28E10 | Alter | 1 |
| 0x28E20 | Loop | 2 |
| 0x28E30 | Downbeat | 3 |
| 0x28E40 | RoundRobin | 4 |

Part 0008 begins at original firmware offset 0x1C0000, so the sequence
begins at original file offset 0x1E8E00. The strings are each placed in
separate 16-byte slots. This is stronger evidence of an ordered option
resource than the scattered duplicate strings in part 0009.

However, no nearby parameter label or pointer table has yet linked this
five-entry sequence to a specific field. In particular, do not treat it as
the numeric enum for layer Playback Mode: the Alesis FAQ documents four
Playback Modes (OneShot, Alter, Loop, RoundRobin), while this resource list
also includes Downbeat. The sequence may belong to another playback/beat
control or a broader UI list. Its index values are therefore candidate
resource positions, not confirmed stored parameter codes.

The same firmware region also contains the following separate strings after
the sequence: Hi-hat, FS1-FS4, Mute, Cycle, Random, Together, Hihat. They
are not part of the five-entry sequence established above.

Part 0009 independently contains the strings `OneShot`, `Alter`,
`RRobin`, `Loop`, `Mono`, and `Poly` in another
resource area. These duplicate spellings confirm that the UI resources
include the relevant mode names, but their scattered positions do not
establish enum codes.

Source: `Strike-Multipad-Feature-Update-v1_3-LDST_UPD_TextExport/part_0008.b64.txt`
and `part_0009.b64.txt`; offsets are relative to each decoded 256 KiB
part unless explicitly stated otherwise.



## Firmware Play Mode option strings (additional cross-check, 2026-12-10)

Firmware part 0009 contains the following strings in a compact option-resource
region (part-relative offsets):

| Offset | String |
|---:|---|
| 0x0F735 | OneShot |
| 0x0F741 | Loop |
| 0x0F74D | Phrase |
| 0x0F75C | Pitch Down |
| 0x0F79C | Pitch Up |
| 0x0F7DC | debug |
| 0x0F81C | Pitch Change 1 |
| 0x0F85C | Pitch Change 2 |
| 0x0F89C | Pitch Change 3 |

The eight non-debug labels match the apparent eight choices previously
identified for the firmware UI's pad-level Play Mode. The debug string is
likely internal, but this is not proven. The region begins at original
firmware offset 0x20F735.

Important constraint: this string order cannot be treated as the stored
KITI ID 13 numeric order. The user directly confirmed KITI ID 13 value 0
means Loop on the Lenny Kravitz pads, while this resource region starts with
OneShot and places Loop second. Therefore either the resource order differs
from the serialized enum, the list belongs to a different UI/control context,
or there is another indirection. Keep ID 13 value 0 = Loop confirmed; do not
infer values 1-7 from this string order.

This region also must not be conflated with the separate part-0008 five-string
sequence (OneShot, Alter, Loop, Downbeat, RoundRobin), whose target parameter
is still unknown.



## Firmware string-reference tracing correction (2026-12-10)

A targeted pointer search was performed around the part-0008 five-label resource
sequence at part-relative 0x28E00 and the part-0009 Play Mode option strings.

Correction: an earlier apparent 32-bit little-endian hit for 0x00028E00 at
part-0008 offset 0x1A4E3 is NOT a valid pointer. It is an unaligned false
positive spanning adjacent 32-bit table entries: the aligned values at
0x1A4E0 and 0x1A4E4 are 0x0000028C and 0x0000028E. The surrounding data is a
monotonically increasing 32-bit offset table, not evidence of a reference to
the option strings. Do not cite that hit as a string reference.

For part 0009, the Play Mode option strings occupy a separate resource region
from the UI parameter labels (for example, "Play Mode:" at 0x21507 and
"Playback Mode:" at 0x214E2). A targeted search for direct 32-bit pointers to
the option strings and those labels within part 0009 found no direct matches.
A few 16-bit fragments occur in unrelated code/data contexts and do not
establish a mapping.

Current conclusion: firmware 1.3 contains the eight apparent pad Play Mode
labels (OneShot, Loop, Phrase, Pitch Down, Pitch Up, Pitch Change 1/2/3),
but the binary link from that list to the "Play Mode:" UI control and the
serialized KITI ID 13 values remains unproven. Keep the directly user-confirmed
mapping KITI ID 13 value 0 = Loop. Do not infer the remaining numeric codes
from string order. The separate part-0008 list
(OneShot, Alter, Loop, Downbeat, RoundRobin) also remains unassigned.



### Follow-up pointer scan across firmware chunks

A direct 32-bit little-endian pointer scan was extended beyond part 0009.
No references to the Play Mode option-string addresses (runtime-address
candidates 0x0010F735, 0x0010F741, 0x0010F74D, 0x0010F75C, 0x0010F79C,
0x0010F7DC, 0x0010F81C, 0x0010F85C, 0x0010F89C) or the nearby parameter-label
addresses were found in firmware parts 0001-0007 or 0010-0015.

This is only a direct-pointer scan of those chunks; it does not rule out
relative references, indirect tables, compressed resources, or references in
the remaining chunks. It does, however, mean there is currently no verified
cross-chunk pointer trail to assign the eight option strings to KITI ID 13.


#### Extended firmware direct-reference scan (2026-12-10)

Firmware parts 0016-0027 were fetched from the repository's reversible text export and decoded in six-part batches. The same aligned 32-bit little-endian scan for the nine candidate runtime addresses of the part-0009 pad Play Mode option strings was run against these chunks (each decoded to 262,144 bytes).

- Parts 0016-0021: no aligned direct-pointer matches to the nine option-string addresses; no matching Play Mode option strings were found in the ASCII string scan.
- Parts 0022-0027: same result; no aligned direct-pointer matches and no matching Play Mode option strings found.

Together with the earlier checked ranges, the current direct-pointer coverage is parts 0001-0007 and 0009-0027, excluding part 0008 (which contains the separate five-string resource sequence). This is specifically a direct 32-bit little-endian scan for the part-0009 string runtime addresses, not a general firmware cross-reference or exhaustive pointer analysis. No references were found in the newly checked parts 0016-0027.

The next useful step is to inspect the part-0009 resource tables and nearby code/data for 16-bit indices, relative offsets, or a table-of-tables relationship. This does not establish any additional numeric mapping for KITI ID 13: the only confirmed value remains 0 = Loop.


### Play Mode resource block and pointer-table lead (2026-12-10)

A closer byte-level inspection of firmware part 0009 (decoded from the repository text export) found an aligned 32-bit pointer table at part-relative offset `0x1D500`. Its entries include:

| Table offset | Stored value | Target part offset | What is at the target |
|---:|---:|---:|---|
| `0x1D500` | `0x0010F680` | `0x0F680` | Start of a structured data region immediately preceding the Play Mode option strings |
| `0x1D508` | `0x0010F754` | `0x0F754` | Interior of the `Phrase` string (`Phrase` begins at `0x0F74D`) |
| `0x1D510` | `0x0010F79C` | `0x0F79C` | Start of `Pitch Up` |

The runtime-address convention is `0x00100000 + part-relative offset` for these observed pointers. The table also contains other addresses and null entries; the three rows above are the relevant references into this option-resource region.

At `0x0F680` the data begins with structured numeric fields and a compact group of 32-bit values. The visible option-resource area begins around `0x0F730`, with bytes `08 10 18 01 02` immediately before the text `OneShot`, followed by `Loop`, `Phrase`, and `Pitch Down`. Later option records include `Pitch Up`, `debug`, and `Pitch Change 1/2/3`, with repeated binary fields between/after labels. This confirms that the strings are embedded in structured resource data rather than being a plain isolated string list.

This is a genuine indirect-reference lead, but not yet a parameter mapping. The table at `0x1D500` has not been proven to be the `Play Mode:` control's option table; one pointer lands inside `Phrase`, and the block includes additional metadata/records whose field meanings are not decoded. It therefore does not justify assigning any new numeric codes to KITI ID 13. The only confirmed stored mapping remains KITI ID 13 value 0 = Loop, based on the user's device confirmation.

Next step: trace the code/data structure that owns the pointer table at `0x1D500` and compare its neighboring pointer groups with other UI controls' option resources. In particular, determine whether the pointer group is indexed by a control descriptor or is part of a general resource registry.



### Correction: pointer-table targets are firmware code, not Play Mode resources (2026-12-10)

The earlier interpretation of the pointer group at part-0009 offset 0x1D500
was incorrect. It treated each pointer target as an offset within the currently
inspected 256 KiB chunk. Firmware pointers instead address the whole firmware
image using the observed base 0x00100000: subtracting that base gives the
absolute firmware-file offset, not a part-relative offset.

The target addresses were checked in the correct chunks:

| Pointer stored at part-0009 offset | Pointer value | Absolute firmware-file offset | Chunk location | Inspection |
|---:|---:|---:|---|---|
| 0x1D500 | 0x0010F680 | 0x0F680 | part 0001 +0x0F680 | ARM machine code |
| 0x1D504 | 0x0010F0B4 | 0x0F0B4 | part 0001 +0x0F0B4 | ARM machine code |
| 0x1D508 | 0x0010F754 | 0x0F754 | part 0001 +0x0F754 | ARM machine code |
| 0x1D510 | 0x0010F79C | 0x0F79C | part 0001 +0x0F79C | ARM machine code |
| 0x1D51C | 0x0016F69C | 0x6F69C | part 0002 +0x2F69C | ARM machine code |
| 0x1D520 | 0x0016F844 | 0x6F844 | part 0002 +0x2F844 | ARM machine code |
| 0x1D524 | 0x0016FA1C | 0x6FA1C | part 0002 +0x2FA1C | ARM machine code |

The surrounding table also contains further pointers into firmware code and
data regions. The inspected targets are executable ARM instruction sequences,
not strings or the option metadata previously assumed. In particular,
0x0010F754 does NOT point to the `Phrase` string: that string is in part 0009
at part-relative 0x0F74D, whose absolute file offset is 0x20F74D. These are
different locations despite the matching low-order hexadecimal digits.

Therefore, the 0x1D500 region is more plausibly a function-pointer/dispatch
table or related code registry. Its exact owner and role remain unknown.
It is not a verified Play Mode option table and provides no mapping for
KITI ID 13. The earlier section titled "Play Mode resource block and
pointer-table lead" should be read as superseded by this correction: the
nearby strings in part 0009 are not the targets of these pointers.

The eight option labels in part 0009 (OneShot, Loop, Phrase, Pitch Down,
Pitch Up, Pitch Change 1/2/3) remain observed strings, but the link from
those strings to the serialized KITI ID 13 field is still unproven. The
only confirmed stored mapping remains KITI ID 13 value 0 = Loop, from the
user's device confirmation.

This correction was based on decoding firmware parts 0001, 0002, and 0009
from the repository's reversible text export and inspecting the pointer
targets at their absolute file offsets.



### Follow-up: corrected full-firmware search for the table address (2026-12-10)

The earlier quick search for references to the table address used a malformed
hex value and is superseded by this corrected scan.

Using the observed image-base convention, the part-0009 table at file offset
0x21D500 corresponds to runtime address 0x0031D500. A byte-level search was
run over all 45 decoded firmware parts (the complete 11,726,944-byte
LDST_UPD.DAT export) for little-endian 32-bit values in the surrounding
address range 0x0031D4C0-0x0031D700. The scan checked aligned and unaligned
positions.

- No direct absolute-address references to the table region were found in
  any of the 45 parts.
- This includes parts 0001-0008, 0010-0045; part 0009 itself was also checked.
- The table entries themselves remain a dense series of addresses whose
  targets decode as ARM instruction sequences in the inspected target chunks.
  Several neighboring groups share repeated callback-like addresses, and
  some entries are null or point to a common address (for example 0x000BCBC0).
- This pattern is consistent with one or more function-pointer/dispatch
  tables, but the exact object, owner, and grouping semantics are not known.

The absence of a direct 32-bit address reference does not prove that the table
is unused or unreachable. Code may form the address with ARM immediate
instructions, PC-relative addressing, a relative offset, or an intermediate
pointer. Those cases have not been traced. No connection to the UI label
`Play Mode:` or to serialized KITI ID 13 has been established.

Current safe conclusion: the 0x1D4C0-0x1D700 region in part 0009 is a
function-pointer-like registry/table area. It is not a decoded parameter
descriptor. Do not use it to assign Play Mode enum values; the only confirmed
KITI ID 13 mapping remains value 0 = Loop.



### Follow-up: control-flow references to the candidate code targets (2026-12-10)

The ARM branch-immediate instructions in all 45 firmware parts were also
scanned for direct branch targets matching the addresses stored in the
0x1D4C0-0x1D700 pointer-like region.

Only one matching direct branch was found among the inspected candidate
targets:

- Source: runtime address 0x0010F788 (part 0001, file offset 0x0F788).
- Instruction word: 0x8A000003, a conditional ARM branch (BNE).
- Destination: runtime address 0x0010F79C (file offset 0x0F79C).
- The destination bytes are 0xE8BD8038 followed by 0xE12FFF1E, an ARM
  register-restore/return sequence.

This shows that 0x0010F79C is used as a local control-flow destination inside
the code region, not merely a string/resource address. The fact that the
same address also appears as an entry in the part-0009 pointer region means
that region may contain code labels or dispatch targets, but it does not
prove a conventional C++ vtable or identify the owning data structure.

No direct ARM branch-immediate targets to the other checked entries were
found in this scan. This does not rule out indirect branches through the
table, computed branches, Thumb-state code, or other reference forms.
The pointer region's owner and purpose remain unresolved; it still has no
demonstrated relationship to the pad-level Play Mode setting.

## Factory kit value-domain cross-check (2026-12-14)

A read-only scan of all 100 numbered factory files in
`resources/alesis strike multipad back up sd(no wav files)/KIT/`
was compared with the KITI parameter-table layout established from
Backup005. The factory files were used only as reference data; no
factory kit number was equated with a user kit or screenshot identity.

The scan found these distinct value domains in the KITI parameter tables:

| KITI ID | Current candidate | Values observed in the 100 factory files |
|---|---|---|
| 0C | Sync Group / LED Color unresolved | 0, 1, 2, 3 |
| 0E | Play Beat / Stop Beat pair, order unresolved | 0, 1, 40 |
| 0F | Stop Mode | 0, 1, 2, 3 |
| 09 | Curve | 0, 2 |
| 10 | Fixed Level | 0, 60, 80, 127 |
| 11 | Sensitivity | 4, 5, 8, 10, 16, 20, 22, 24, 30, 32 |
| 13 | Pad-level Play Mode | 0, 1 |
| 14 | Control Mode (weak candidate) | 0, 5, 6, 7, 8, 11 |
| 16 | Kit FX Level | 0, 4, 5, 10, 15, 16, 17, 20, 22, 23, 24, 25, 26, 27, 30, 33, 34, 35, 36, 38, 40, 41, 45, 50, 54, 55, 60, 63, 70, 78, 80, 127 |

Interpretation:

- KITI ID 10 is strengthened as a Fixed Level candidate: factory values
  include 0 and several nonzero levels up to 127, consistent with an
  Off/fixed-velocity control and its 0x7F metadata ceiling. This is not
  yet a controlled device confirmation.
- KITI ID 11 is strengthened as a Sensitivity candidate: the factory
  values occupy the documented 4-32 range and include non-default values.
  The ID-to-control association remains a candidate.
- KITI ID 0F is strengthened as Stop Mode: factory data uses codes 0-3,
  within the six-choice domain suggested by metadata 00 05 and the manual.
  Codes 4-5 were not observed, so no enum labels are assigned.
- KITI ID 13 value 1 is present in factory kits. The user's device
  confirmation still establishes only value 0 = Loop. Value 1 and the
  remaining codes are unmapped; the firmware string order is not used as
  a numeric enum.
- KITI ID 0C remains ambiguous. Values 0-3 are compatible with the
  beginning of either a Sync Group or color domain; they do not resolve
  the two candidate controls.
- KITI IDs 0E and 17 both vary, but their values do not establish which
  is Play Beat versus Stop Beat or what value 40 represents.
- KITI ID 09 has only values 0 and 2 in this factory corpus. This adds
  variation but does not prove the six Curve enum codes or the mapping
  of value 2.

This pass establishes value domains only. It does not identify physical
pad mappings, assign factory kit slots to screenshots, or authorize
writes to candidate fields. A controlled device-side before/after backup
remains necessary for confirmation.


## Factory Beat-field co-occurrence scan (2026-12-14)

A second read-only pass decoded the KITI parameter tables in all 100 numbered
factory kit files. Each file contains 24 KITI records, giving 2,400 records
for this comparison. Factory kits remain reference material only.

The candidate Beat fields co-occur as follows:

| KITI ID 0E | KITI ID 17 | Records |
|---:|---:|---:|
| 0 | 0 | 337 |
| 1 | 0 | 23 |
| 40 | 40 | 2,040 |

Marginal counts: ID 0E = 0 (337), 1 (23), 40 (2,040); ID 17 = 0 (360),
40 (2,040). Thus the fields match in 2,377 of 2,400 records. Every mismatch
has ID 0E = 1 and ID 17 = 0; no record has the reverse combination.

This is stronger evidence that IDs 0E and 17 form a related Play Beat / Stop
Beat pair than the earlier value-domain scan alone. It does not establish
which ID is Play Beat, which is Stop Beat, or what values 0, 1, and 40 mean.
In particular, do not label value 40 as 1/4 based only on co-occurrence or
assume value 1 is an enabled/disabled state. Keep both fields read-only and
unmapped until an exact screenshot-to-record match or another independent
source establishes their semantics.


## KITI ID 0C: Sync Group candidate cross-check (2026-12-14)

The official user guide describes Sync Group as a pad-group setting with
values Off and 1-16. It separately documents 17 color choices for Logo Color,
Play Color, and Stop Color. The firmware 1.3 string resources contain the
labels `Sync Group`, `Logo Color`, `Play Color`, and `Stop Color`.

A full read-only scan of the 100 numbered factory kits (24 KITI records per
file; 2,400 records total) found this ID 0C value distribution:

| Value | Records |
|---:|---:|
| 0 | 2,231 |
| 1 | 163 |
| 2 | 3 |
| 3 | 3 |

No value above 3 occurs in the factory corpus. All entries use metadata
`00 10`, consistent with a 0-16 domain. Backup005 stores value 0 in all
1,584 KITI records.

The most suggestive pattern is factory kit 010: KITI records 1-3 store 3,
records 4-6 store 2, and records 7-9 store 1. This looks like three sets of
three records assigned to three groups. Other early factory kits also assign
value 1 to small sets of records. The remaining factory corpus is mostly or
entirely value 0. This distribution is consistent with Sync Group where 0 is
Off and 1-3 are groups 1-3.

However, it is not conclusive. The manual's 17 color choices also fit the
same 0-16 numeric domain, and a color field could produce repeated values
across sets of pads. The grouped records have not been independently matched
to a device screenshot or to confirmed physical pad identities. Therefore:

- ID 0C is now a **strong Sync Group candidate**, not a confirmed mapping.
- Value 0 = Off and values 1-3 = Sync Groups 1-3 are plausible numeric
  interpretations, but remain unverified.
- The alternative that ID 0C stores one of the LED color settings remains
  open.
- Keep ID 0C read-only and display its values numerically until a controlled
  before/after comparison or an exact screenshot-to-record match resolves it.

The candidate was strengthened, but not promoted to confirmed status.


## Factory .kit parameter-scan validation correction (2026-12-14)

A direct byte-level validation pass was made against the actual numbered factory files rather than relying on the earlier aggregate report. The application's KitDecoder.FindKitiStructures signature is the eight-byte sequence 4B 49 54 49 01 80 00 00. Applying that exact signature to both 001.kit and 010.kit finds five complete 0x180-byte KITI records per file, at the same offsets. In the first record of 010.kit, the 22 four-byte slots beginning at the established +0x28 offset contain no ID 0C entry and do not show the expected ID-based parameter-table pattern.

This does not prove that the factory files contain no corresponding settings; it proves that the previous scan's assumption that the Backup005 KITI parameter-table interpretation could be applied directly to these factory .kit files has not been validated. The earlier factory .kit value-domain and co-occurrence tables—including the apparent ID 0C groups and Beat-field pair counts—must therefore be treated as withdrawn, not as evidence for parameter meanings or enum values. The decoder confidence text has been corrected accordingly. Factory files remain useful reference material, but must first be structurally decoded in their own file format before they can corroborate Backup005 parameter IDs.

For ID 0C, the remaining defensible evidence is: Backup005 stores zero in all 1,584 KITI records; metadata 00 10 is compatible with either Sync Group (Off plus groups 1–16) or the 17 documented Logo/Play/Stop Color choices; and firmware 1.3 contains the relevant UI labels. The Sync Group interpretation remains a candidate, not a confirmed mapping. No writes are enabled.


## Corrected factory preset structure and parameter cross-check (2026-12-14)

The earlier factory scans used an incorrect record-boundary/alignment assumption.
Their 535-record count, the claimed leading layer slots at `+0x8B/+0x8F`,
and the conclusion that factory KITI ID `0C` was absent with metadata
`00 10` are withdrawn. The scan below uses the actual repeated KITH/KITI
boundaries and the four-byte table alignment verified against both layer
blocks in each KITI record.

### Container and record boundaries

The committed factory source is
`resources/alesis strike multipad back up sd(no wav files)/BACKUP/KIT/STRIKE_PRESET_KIT.fac`
(992,288 bytes; Git blob
`9a2157035db6addfd0d39ade8725441edfdbf9aa`).

- It contains 100 `KITH` blocks at a fixed stride of 9,824 bytes
  (`0x2660`). The first 30 contain named factory kits; the remaining
  70 are named `Empty`.
- Each KITH block contains 24 complete `KITI 01 80 00 00` records.
  The first KITI begins at KITH +`0x260`; records have a `0x180` stride.
  This yields 2,400 KITI records.
- The KITI pad-parameter table is at KITI +`0x28`, with 22 four-byte
  slots. This is the same table offset used by the Backup005 decoder.
- Each KITI contains two `0x60` layer blocks, beginning at KITI +`0x80`
  and +`0xE0`. Their 22-slot parameter tables begin eight bytes into
  each layer block. Across 2,400 KITI records, this yields 4,800 layer
  parameter tables.
- The table entries below were counted at these aligned locations, not
  by searching for isolated ID bytes elsewhere in the file.

### Factory KITI pad-parameter table

| ID | Metadata | Factory values | Assessment |
|---|---|---|---|
| `00` | `00 64` | 50: 3; 80: 19; 90: 2,375; 99: 3 | Strong Kit Level match; 90 is the documented default. |
| `02` | `00 1F` | 15 in all 2,400 | Pan remains only a candidate in the KITI namespace; no variation. Do not conflate with Layer ID 02. |
| `08` | `00 7F` | MIDI note values span 36–127 | Supports the documented MIDI Note Output field. |
| `09` | `00 04` | 0: 2,272; 2: 128 | Curve candidate. Factory metadata differs from Backup005 (`00 05`); numeric curve labels remain unverified. |
| `0C` | `00 10` | 0: 2,231; 1: 163; 2: 3; 3: 3 | Strong Sync Group candidate; LED Color is not fully excluded. See the kit-pattern cross-check below. |
| `0E` | `00 10` | 0: 560; 1: 40; 40: 1,800 | Play Beat / Stop Beat pair candidate; control order and value 40 remain unknown. |
| `0F` | `00 05` | 0: 2,173; 1: 165; 2: 42; 3: 20 | Strong LED Stop Mode candidate; values 0–3 fit the first four manual choices in menu order, but that code mapping is not device-confirmed. |
| `10` | `00 7F` | 0: 2,350; 60: 1; 80: 24; 127: 25 | Fixed Level candidate; values fit an Off / 0–127 domain. |
| `11` | `01 20` | 4, 5, 8, 10, 16, 20, 22, 24, 30, 32 | Sensitivity candidate; exact range and ID mapping remain unverified. |
| `12` | `00 20` | 4 in all 2,400 | Threshold candidate, consistent with the documented default. |
| `13` | `00 07` | 0: 2,371; 1: 29 | Pad Play Mode: value 0 = Loop is device-confirmed; value 1 remains unmapped. |
| `14` | `00 0D` | 0: 2,342; 5: 1; 6: 25; 7: 25; 8: 3; 11: 4 | Strong Control Mode candidate; observed values fit menu-order codes, but labels are not device-confirmed. |
| `15` | `00 01` | 0 in all 2,400 | Sound On/Off candidate; factory data does not show the other state. |
| `16` | `00 7F` | 0: 344; 40: 1,823; other observed values span 4–127 | Kit FX Level candidate strongly supported by the firmware label and 0–127 values. |
| `17` | `00 10` | 0: 600; 40: 1,800 | Play Beat / Stop Beat pair candidate; control order and value 40 remain unknown. |

#### ID 0C: Sync Group versus LED Color

The factory data changes the assessment materially. In the named
`Latin Loops` kit, KITI positions 0–2 store ID `0C` value 3,
positions 3–5 store value 2, and positions 6–8 store value 1. Both
layer blocks at those positions use Layer Playback Mode code 2 (Loop).
In `Synth Loops`, positions 0–8 store ID `0C` value 1 and likewise
use Loop playback in both layers.

The repeated values across the loop-focused kits are consistent with
Sync Group use, but LED Color remains a viable alternative. Across all
169 nonzero ID 0C records, the paired layer Playback Mode values are
0/0 in 133 records, 4/4 in 6, 2/0 in 3, and 2/2 in 27. Thus nonzero
ID 0C is not exclusive to Loop-mode entries; code 4 is also unmapped.
The factory patterns strengthen Sync Group as a candidate, but do not
prove it or eliminate color grouping. Do not assign numeric group labels
beyond the raw values or enable writes without a controlled device-side
comparison. KITI positions are logical record positions; their
physical-control mapping remains unverified.

#### ID 14: Control Mode menu-order cross-check

The manual's Control Mode menu lists Off, Next Kit, Previous Kit,
Click On/Off, Tap Tempo, Panic, Looper Rec, Looper Play/Stop,
Kit FX 1 On/Off, Kit FX 2 On/Off, Kit FX 3 On/Off, and MST FX On/Off.
Factory ID 14 values are 0, 5, 6, 7, 8, and 11. In 25 named kits,
KITI position 17 stores value 6 and position 19 stores value 7; these
records also carry MIDI note values 57 and 126, respectively. This
repeated pairing is consistent with the menu-order assignments
6 = Looper Rec and 7 = Looper Play/Stop. The less common values 5,
8, and 11 likewise fit Panic, Kit FX 1 On/Off, and MST FX On/Off by
menu order. This strongly supports ID 14 as Control Mode, but does not
prove the numeric mapping. Metadata 00 0D does not directly match a simple 0–11 domain for the
12 documented choices if interpreted as an upper bound; its semantics
are not established, so this discrepancy remains open. Keep the display
numeric and read-only until a controlled device-side comparison confirms
the mapping. KITI positions are logical record
positions, not confirmed physical-control assignments.

#### ID 0F: Stop Mode candidate values

The user guide lists six pad LED Stop Mode choices in this order:
Off, Solid Dim, Solid Medium, Solid Bright, BPM Pulse, BPM Pong.
Factory ID 0F values are 0, 1, 2, and 3. Mapping those four codes to
the first four menu choices is a plausible menu-order inference only;
there is no controlled device comparison to confirm it. Codes 4 and 5
do not occur in this factory set. Do not display these as confirmed
labels or enable writes.

#### IDs 0E and 17: LED Play Beat / Stop Beat candidates

Across the 2,400 KITI records, the joint value counts for IDs `0E` and
`17` are: `0/0` in 560 records, `1/0` in 40 records, and
`40/40` in 1,800 records. Both carry metadata `00 10`. Value 40 fills
all 24 positions in 75 KITH blocks: all 70 blocks named `Empty` plus
five named blocks. In the other 25 named kits, ID `0E` uses only 0/1
and ID `17` is 0 throughout. This supports a related Play Beat /
Stop Beat pair and suggests 40 is an unused/default sentinel, but does
not establish which ID is which or map 0/1 to the four documented beat
divisions. Leave both unmapped and read-only.

### Factory layer-parameter tables

Each KITI contributes two layer tables. The same nine IDs occur in
both tables at fixed four-byte slots. Counts below combine all 4,800
layer tables.

| Layer ID | Metadata | Factory values | Assessment |
|---|---|---|---|
| `00` | `00 64` | 0–100; value 90 in 4,432 entries | Strong Layer Volume match. |
| `02` | `00 20` | 0–30; value 15 in 4,634 entries | Strong Layer Pan candidate; matches L15–Center–R15. |
| `09` | `00 05` | 0: 4,204; 2: 122; 4: 474 | Code 2 independently corroborates screenshot-confirmed Loop. Code 4 remains unknown. |
| `10` | `00 7F` | 0 in all 4,800 | Real layer-table entry, distinct from Velocity Low header byte; meaning unknown. |
| `18` | `00 FF` | 0: 4,365; nonzero values occur in both layer positions | Meaning unknown. |
| `19` | `00 01` | 0: 416; 1: 4,384 | 1 = Poly is screenshot-confirmed; 0 = Mono remains inferred. |
| `1A` | `00 64` | 0: 4,778; 10: 22 | Fade In / Fade Out pair candidate; order unresolved. |
| `1B` | `00 64` | 0: 4,770; 60: 20; 100: 10 | Fade In / Fade Out pair candidate; order unresolved. |
| `1C` | `00 02` | 0: 4,792; 2: 8 | Priority candidate; Low/Medium/High numeric labels remain unknown. |

For Layer ID `18`, the nonzero distribution differs by layer position:
the first layer block contains values 80–174, while the second contains
158 entries at 255. This is not enough to assign a setting name.

Layer ID `02` is especially informative: the factory values span 0–30
and cluster at 15, matching the guide's L15–Center–R15 pan scale.
Backup005 stores 15 in all 3,168 layer tables. This is a strong mapping,
but no Pan write support has been enabled; retain the device-side
verification boundary.

### Corrections to earlier factory claims

- The earlier 535-record count was incorrect. The verified structure is
  100 KITH blocks × 24 KITI records = 2,400 KITI records and 4,800 layer
  tables.
- The earlier apparent factory layer slots at +`0x8B` and +`0x8F`
  were a three-byte alignment error. The aligned first layer entries are
  Layer IDs `00` at +`0x88`, `02` at +`0x8C`, and `09` at
  +`0x90`.
- The earlier claim that factory KITI ID `0C` with metadata `00 10`
  was absent is withdrawn. The correctly aligned KITI table contains
  ID `0C` in all 2,400 records with that metadata.
- No numeric enum labels are inferred solely from frequency or factory
  occurrence. Unverified fields remain read-only, and no UI diagnostic
  panels or raw byte views are added.
