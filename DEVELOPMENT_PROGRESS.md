# Strike MultiPad Editor — Development Progress Log

Last updated: 2026-12-15

## Current working branch

- Repository: https://github.com/Ksvetikas/StrikeMultiPadEditor
- Working branch: `feature/confirmed-loop-playback-edit`
- Base branch: `main`
- The work described here is committed to the feature branch only. Do not assume it has been merged into `main`.

## Working method

1. Preserve original kit bytes unless a field has a sufficiently supported mapping.
2. Keep raw/unknown bytes and metadata intact.
3. Distinguish structural observations, strong candidates, and device-confirmed mappings.
4. Prefer controlled device edits followed by fresh backup comparisons to identify enum values and parameter IDs.
5. Validate offsets and expected parameter IDs before writing.
6. Record negative findings and unresolved questions as well as successful decoding.
7. Do not claim a build passed unless Windows CI or a local Windows/.NET build actually reports success.

## Current binary structure findings

- KITI records have the signature/record size documented in `KitDecoder.cs`; the record size is `0x180`.
- KITI position-parameter table begins at KITI + `0x28`, with 22 entries of 4 bytes each.
- Each parameter entry is `ID, value, metadata byte 1, metadata byte 2`. `FF` marks unused entries in examined records.
- Layer parameter table begins at Layer + `0x08`, with the same 22 × 4-byte entry format.
- Layer parameter IDs are a separate namespace from KITI position parameter IDs. Never infer that equal IDs mean equal controls.
- Metadata bytes are retained verbatim; do not assume all metadata pairs are min/max values.
- Candidate sound-layer header contains sample reference at +0/+1, velocity low at +2 and velocity high at +3 in the current decoder model. Preserve other header bytes unless specifically decoded.
- Physical hardware pad/trigger/footswitch mapping to KITI records remains unverified. KITI record order and descriptor families must not be presented as a proven hardware mapping.

## Parameter mapping confidence

### Strong / currently used by editor

- KITI ID `00`: Kit Level; matches documented 0–100 range/default and is consistent across the analysed set.
- KITI ID `08`: MIDI Note Output; values match documented 0–127 range and stored note values.
- Layer ID `00`: Layer Volume; strong match to documented 0–100 range.
- Layer ID `09`: Playback Mode parameter slot is identified as a parameter entry in the layer table, but its enum values are not all confirmed. See correction below.
- Layer sample reference and velocity boundaries are decoded/writable by the existing candidate-layer editor; retain the current endian and offset assumptions pending independent device round-trip validation.

### Candidates — not device-confirmed

- KITI ID `02`: Pan candidate; observed value 15 with metadata 00 1F, consistent with a centered setting.
- KITI ID `09`: Curve candidate; observed default zero matches Normal, but alternative values not established.
- KITI ID `10`: Fixed Level candidate; observed 0/90 pattern is consistent with Off/fixed velocity.
- KITI ID `11`: Sensitivity candidate; values/ranges and shared-note patterns support the interpretation.
- KITI ID `12`: Threshold candidate; common value 4 matches documented default.
- KITI ID `16`: Kit FX Level candidate.
- Layer ID `02`: Pan candidate; observed default 15, but no non-default sample proves mapping.
- Layer IDs `1A` and `1B`: Fade In/Fade Out pair candidate only; all observed values are zero.
- Layer ID `1C`: Priority candidate; metadata 00 02 fits three documented choices, but only value zero observed.
- Layer ID `19`: unresolved; could be assignment/enabled state or Poly/Mono. Do not label it either way.
- KITI IDs `0C`, `0F`, `13`, `14`, `15`, `0E`, and `17`: option-count / paired-control candidates only; see detailed parameter notes.

## Playback mode — important correction

The layer-table ID `09` has metadata `00 05`. Backup005 has 3,168 records with values:
- 0: 3,148 occurrences
- 1: 17 occurrences
- 2: 1 occurrence
- 5: 2 occurrences

Code 5 is a strong RoundRobin candidate because both layers of the same CUSTOM DRUMS KITI position contain code 5, matching Alesis' documented automatic paired-layer RoundRobin behavior.

Code 0 is a OneShot candidate. Codes 1 and 2 plausibly correspond to Alter and Loop by menu order, but that is not independently established. The Lenny Kravitz export associates code 2 with sample Verse and code 1 with BigBen; sample names alone do not prove their playback modes.

**Correction to the editor work on this branch:** an earlier UI implementation labelled code 2 as “confirmed Loop”. That wording overstated the evidence. Code 2 must be shown as a *Loop candidate (unconfirmed)*. Do not treat it as confirmed, and do not assign names to codes 0, 1, or 2 as proven enum mappings until a controlled device edit/fresh-backup comparison confirms them. The current playback selector is disabled and contains only the preserve-current-value option. Playback Mode is displayed read-only; no playback-mode write is currently implemented.

## Editor implementation checkpoint

- Branch `feature/confirmed-loop-playback-edit` contains a new playback-mode selector in the selected sound-layer editor.
- Before a playback write, the code checks the layer block bounds, parameter table slot alignment, expected ID `09`, and that the slot lies within the layer block.
- The volume writer uses a similar ID-checked slot resolver for layer ID `00`.
- The selector preserves the raw playback value unless the candidate Loop/code 2 option is explicitly selected.
- Existing velocity/sample/volume edits are retained.
- The editor stages changes in memory; user must export the edited kit to persist them.
- No build or test result has yet been confirmed for these latest commits. The repo's Windows GitHub Actions workflow targets .NET 10 and runs `dotnet build StrikeMultiPadEditor.csproj --configuration Release`; run/verify that workflow before calling this build-ready.

## Next investigation

1. Perform controlled device changes for one layer parameter at a time: pan, fade in, fade out, priority, and playback mode. Save fresh backups after each single change.
2. Compare corresponding KITI/layer records and record changed offsets, old/new bytes, metadata, and repeatability.
3. Check whether a field changes in both A/B layers or only the selected layer.
4. Verify whether values are direct integers, enums, signed values, or scaled values.
5. Only after a mapping is supported, add the editor control and a validated writer.
6. Add regression fixtures from the supplied backup resources so decoders and writers can be tested without hardware.

## Evidence references

- Detailed historical decoder analysis: `DECODED_PARAMETER_UPDATE_NOTES.txt`.
- Candidate layer parsing: `CandidateLayerDecoder.cs`.
- Parameter decoding: `StrikeParameterDecoder.cs`.
- KITI structure: `KitDecoder.cs`.
- Official user guide: https://cdn.inmusicbrands.com/alesis/StrikeMultipad/strike-multipad-user-guide-v1_0.pdf
- Official Alesis FAQ (RoundRobin paired-layer behavior): https://support.alesis.com/support/solutions/articles/69000840182-alesis-strike-multipad-frequently-asked-questions


## Evidence reconciliation — playback mode confirmation (2026-12-11)

A later section of `DECODED_PARAMETER_UPDATE_NOTES.txt` records two explicit user/device confirmations that supersede the earlier provisional wording above:

- **KITI position parameter ID 13, value 0 = Loop** is confirmed for the pad-level Play Mode. This is separate from the per-layer field.
- **Layer parameter ID 09, value 2 = Loop** is confirmed for the assigned `Verse` sample in the Lenny Kravitz kit. This is separate from KITI ID 13.
- Layer ID 09 code 1 remains an Alter candidate based on menu order, not confirmed.
- Layer ID 09 code 0 remains a OneShot candidate, not confirmed.
- Layer ID 09 code 5 remains a strong RoundRobin candidate because both layers of the same CUSTOM DRUMS position store code 5 and the official FAQ describes paired-layer behavior. It is not yet a controlled enum confirmation.

The earlier section in this log that calls layer code 2 “candidate, unconfirmed” is superseded by this addendum. The source notes' later confirmation is based on the user's explicit device observation, not on the sample name alone. The editor's Playback Mode label and parameter display have now been aligned with that evidence. The editor still preserves other raw enum values and only writes code 2 when Loop is explicitly selected.

## Work completed in this continuation

- Reconciled the decoder's UI descriptions with the later evidence in the detailed notes.
- Updated the pad-level KITI ID 13 display to state that code 0 = Loop is device-confirmed.
- Updated the layer ID 09 display and editor label to state that code 2 = Loop is device-confirmed for Verse.
- Kept codes 0, 1, and 5 at their existing confidence levels; no additional enum meanings were inferred.
- Build remains unverified: the current Windows workflow triggers for pushes to `main`, pull requests targeting `main`, or manual dispatch. This feature branch push alone does not run it.


## Binary regression harness and safe parameter-slot resolution (2026-12-11)

A dependency-free regression harness has been added at `tests/StrikeMultiPadEditor.RegressionTests`. It is a small .NET console project referencing the WPF editor assembly; it uses synthetic fixtures so it does not need to modify or redistribute a user's backup.

Current checks:

1. Parameter table decoding skips unused `FF` slots and retains both metadata bytes and the layer-relative slot offset.
2. Parameter value offset resolution checks record bounds and the live slot ID, and verifies that a value-byte edit leaves every other byte—including metadata—unchanged.
3. Candidate layer decoding reads the two-byte sample reference in big-endian order, velocity low/high from header bytes +02/+03, and the Layer A/Layer B assignment state.
4. Backup extraction accepts a synthetic `PACKBKF` / `FILEH` / `KITC` entry with the observed 0x2660-byte kit payload, preserves the kit name, and retains five sentinel trailing bytes exactly.
5. Invalid backup signatures are rejected with `InvalidDataException`.

A shared `StrikeParameterDecoder.TryGetValueOffset` method now resolves parameter value-byte offsets for both KITI (0x180-byte record) and layer (0x60-byte block) tables. It checks the containing record bounds, table bounds, and the actual parameter ID at the resolved slot. The editor's layer-parameter write path uses this resolver after confirming that the decoded layer contains the requested ID.

The main WPF project explicitly excludes test source files from its default compile glob. The Windows Actions workflow builds the app and runs the regression harness. The workflow's push trigger now includes `feature/**` so this work can be validated on the working branch without opening or merging a pull request.

Repository hygiene: `.gitignore` now excludes `bin/`, `obj/`, and `.vs/` in addition to `publish/`. Existing tracked build artifacts are not removed in this change; ignore rules prevent new untracked build output from being added.

**Verification status:** the test harness is committed but has not yet been executed. This environment has no .NET SDK installed, so I cannot claim a local build or test pass. The Windows workflow was updated to include `feature/**` pushes and to run only when code, project, XAML, or workflow files change. GitHub Actions run #17 (run ID `48763363131`) was created for the regression-harness changes. At the latest check, checkout and .NET 10 SDK installation had succeeded and the WPF application build was in progress; the regression runner had not started yet. Do not treat the synthetic tests as proof that all real-world BKF variants are supported.


## Windows CI verification — successful (2026-12-11)

The earlier “Verification status” paragraph above is superseded by this result.

GitHub Actions workflow run [#17](https://github.com/Ksvetikas/StrikeMultiPadEditor/actions/runs/48763363131), for commit `1aa9b4cb31a52ae1d9e61743a99ab3e9bed4c74e` on `feature/confirmed-loop-playback-edit`, completed with conclusion **success**.

Both substantive workflow steps completed successfully on the Windows runner using the .NET 10 SDK:

- **Build WPF editor** — success.
- **Run binary regression checks** — success (all five harness checks).

Checkout, SDK setup, and job cleanup also completed successfully. This confirms the application compiles and the current synthetic regression suite passes in the CI environment. It does not replace a real-device round-trip test, prove every BKF variant is supported, or confirm the still-candidate parameter mappings listed above.

The local environment used during this work does not have the .NET SDK installed; verification was performed by GitHub Actions, not a local build. The workflow run is attached to commit `1aa9b4c`; subsequent changes to this log are documentation-only.


## Inspector label correction (2026-12-11)

A review of the selected-layer editor found that the Layer Volume input still said
“parameter mapping candidate”, even though Layer parameter ID `00` is already
classified as a strong mapping to the documented Sound > Mix > Volume control
(0–100). The XAML label now reads “Layer Volume (0–100; Layer parameter ID 00)”.
This is a wording correction only; no binary write behavior or parameter mapping
was changed.

Because the Windows workflow includes XAML changes in its push path filter, this
commit should receive a fresh Windows build and regression run. The successful
run #17 above verifies the preceding code/test commit, not this later XAML-only
label change.


## Ambiguous parameter-slot write guard (2026-12-11)

Reviewing the shared parameter-offset resolver exposed one remaining ambiguity:
if a malformed or unexpected record contains the same parameter ID in multiple
slots, the resolver previously returned the first match. That could direct an
edit to the wrong value byte without any indication that the table was
ambiguous.

The resolver now succeeds only when exactly one slot matches the requested ID.
Missing IDs, invalid/truncated records, and duplicate IDs all return false.
The regression harness now explicitly creates a duplicate ID and verifies that
the resolver refuses to choose a slot. The existing metadata-preservation and
unrelated-byte checks remain in place.

This is defensive write-path hardening, not a claim that duplicate IDs occur in
valid device files. Windows CI was triggered by these source/test changes; its
result will be recorded separately.


## Ambiguous-slot guard — Windows CI verification (2026-12-11)

GitHub Actions workflow run [#21](https://github.com/Ksvetikas/StrikeMultiPadEditor/actions/runs/48764319911), for the duplicate-ID regression-test commit `2b3d7505175e34e79d090e2f01bc81ee15609542`, completed with conclusion **success**.

Both substantive steps passed on the Windows runner using .NET 10:

- **Build WPF editor** — success.
- **Run binary regression checks** — success, including the duplicate-parameter-ID refusal test.

This verifies the shared offset resolver and current synthetic regression harness compile and pass in CI. It does not establish that duplicate IDs occur in valid device backups, nor does it replace testing edits through a real Strike MultiPad backup/device round trip. Local build remains unavailable because this environment has no .NET SDK installed.


## Parameter-table record-boundary guard (2026-12-11)

A further decoder review found that the table parser checked whether the 22 slots fit in the overall byte array, but did not independently require the complete containing record/block to be present. In a truncated input, a table could therefore be parsed even though its enclosing KITI record or layer block was incomplete.

`DecodeKitiTable` now requires the full 0x180-byte KITI record at the supplied offset. `DecodeLayerTable` requires the full 0x60-byte layer block. Negative and out-of-range offsets return an empty parameter list rather than decoding partial data. This prevents a truncated structure from being interpreted using bytes that merely happen to remain in the file.

The regression harness adds checks for a truncated KITI record whose table bytes alone would fit, a one-byte-short layer block, and invalid offsets. Existing valid-record parsing and metadata-preservation checks remain unchanged. Windows CI verification is pending for these source/test changes.


## Regression fixture correction after CI run #23 (2026-12-11)

The first CI attempt for the record-boundary tests exposed an error in the new test fixture, not in the application build or decoder: the synthetic 0x5F-byte truncated layer buffer attempted to fill all 22 parameter slots (88 bytes) starting at offset 0x08, which exceeded the fixture's length. The WPF application build passed; the regression runner stopped in fixture setup before it could exercise the new boundary assertions.

The fixture now fills only the bytes actually present after offset 0x08. The intended assertion remains that a layer block one byte shorter than 0x60 is rejected. This is a test-data correction only; decoder behavior is unchanged. A new Windows CI run is expected from this test-only commit.


## Read-only KITI control inspector expansion (2026-12-11)

The selected candidate-layer inspector now surfaces additional KITI position
parameters alongside the existing response fields: Kit Level (ID 00), Pad Pan
(ID 02), Stop Mode (ID 0F), Sound On/Off (ID 15), and Kit FX Level (ID 16).
The labels explicitly retain candidate wording where the mapping is not
confirmed. Kit Level remains labelled without a candidate qualifier because
its 0-100 range/default match is strong.

The inspector is read-only for these additional fields. It displays the
decoded raw value and the decoder's current meaning text; no new binary write
path or enum interpretation was added. This is a presentation improvement
based on the existing parameter evidence, not proof of the candidate mappings.
The physical hardware-position-to-KITI-record relationship remains unverified.

Windows CI run #24 (run ID `48767163828`) completed successfully after the
record-boundary guard and regression-fixture correction: the WPF editor build
and binary regression checks both passed. The next XAML/C# inspector change
will receive its own Windows CI verification.


The inspector's parameter formatter now shows each parameter's two raw metadata
bytes and its record-relative slot offset alongside the interpreted value and
meaning. If a requested ID occurs more than once, the display reports the
duplicate as ambiguous instead of silently showing the first entry. This
matches the write-path rule that refuses duplicate IDs. It improves forensic
visibility without changing or writing any binary data.

The Windows workflow's push path filter was broadened to include explicit
root-level and nested `.cs` / `.xaml` glob forms. This ensures source-file
commits reliably trigger the build and regression workflow. The new inspector
C# formatter change and this workflow adjustment are pending a fresh CI run.


## Inspector UI verification checkpoint (2026-12-11)

Windows workflow run [#25](https://github.com/Ksvetikas/StrikeMultiPadEditor/actions/runs/48767608114)
completed successfully. Both the WPF editor build and the binary regression
runner passed for the XAML inspector expansion commit.

A subsequent Windows workflow run
[#28](https://github.com/Ksvetikas/StrikeMultiPadEditor/actions/runs/48767782503)
was triggered from the workflow-filter update after the C# inspector formatter
change. At the latest check, checkout had completed and .NET 10 SDK installation
was still in progress; the WPF build and regression runner had not started.
Therefore run #25 verifies the XAML expansion, while run #28 is the pending
verification for the latest C# formatter and complete branch state.


## Keep the application focused on editing (2026-12-11)

Following user feedback, removed the additional read-only KITI candidate fields
from the main inspector (Kit Level, Pad Pan, Stop Mode, Sound On/Off, Kit FX
Level). Also removed raw metadata-byte and slot-offset details from the
parameter display. These were investigative/diagnostic presentation elements,
not necessary editing controls. Existing useful kit/layer information and the
duplicate-ID safety refusal remain. The decoder notes and regression harness
are retained as developer references/tests, not exposed as UI features.
Future work is focused on practical editing and reliable save/reopen behavior.


The subsequent Windows workflow run #28
(https://github.com/Ksvetikas/StrikeMultiPadEditor/actions/runs/48767782503)
also completed successfully. Its WPF build and binary regression checks passed.
This run verifies the C# parameter formatter change and workflow path-filter
adjustment. The later removal of diagnostic-only UI fields is a small XAML/C#
cleanup and is being verified separately.


## Atomic layer-edit writer (2026-12-11)

Moved the byte-writing portion of Apply Layer Changes into
`LayerEditWriter.TryApply`. The writer validates the complete layer block,
velocity range, optional sample reference, optional layer volume, and allowed
playback value before changing any bytes. It resolves requested parameter
slots uniquely before writing. At present, only the device-confirmed Loop
playback code (2) is accepted; unconfirmed playback codes are refused.

The operation updates only the requested sample-reference bytes, velocity
boundary bytes, and the value bytes for Layer Volume / confirmed Loop. It
preserves parameter metadata and all unrelated bytes. The WPF click handler
now delegates the actual mutation to this writer.

Added regression coverage for successful sample/velocity/volume/Loop edits,
big-endian sample references, metadata and unrelated-byte preservation,
duplicate-ID rejection without partial mutation, unsupported playback-code
rejection, and invalid velocity rejection. Windows CI is pending for these
changes.


The diagnostic-UI cleanup had two closely spaced CI pushes. Run #29 failed
because it checked out the intermediate XAML-only removal commit while the
C# references to the removed controls were still present; the compiler listed
those five missing control names. The following run #30 checked out the paired
XAML/C# cleanup and passed both the WPF build and regression runner. This was
a commit-order mismatch, not a decoder or edit-writer defect.

Atomic layer-edit writer commits have since triggered runs #32 and #33. They
are the relevant pending verification for the new write path and regression
coverage.


## Playback-mode evidence correction and safe preservation (2026-12-12)

Reconciled the two separate Loop controls against the user's clarification:
KITI position parameter ID 13 code 0 = Loop is confirmed for pad-level Play
Mode. The earlier Lenny Kravitz statement does not confirm Layer ID 09 code
2 = Loop, because it referred to pad-level Play Mode rather than the
sample-level Playback Mode.

Updated decoder wording so Layer ID 09 codes 0, 1, 2, and 5 remain candidate
mappings. Disabled the sample-level Playback Mode edit selector and removed
playback writes from LayerEditWriter. The editor now preserves the existing
raw value while still allowing the validated sample-reference, velocity,
and Layer Volume edits. Regression tests assert that the playback value byte
is unchanged by those edits.


## Additional manual cross-checks (2026-12-12)

Cross-checked the existing Pan and Curve candidates against the official
User Guide. Layer ID 02 = Pan is strengthened by the documented
L15–Center–R15 range, exact firmware UI label, and stored default value 15
in all 3,168 layer records. Its metadata and non-default encoding remain
unverified, so no edit path is added.

KITI ID 09 = Curve is strengthened by the documented six-choice list and
Normal default. All 1,584 KITI records store 0. Decoder display now calls
value 0 the documented-default candidate and codes 1–5 menu-order
candidates, rather than presenting the numeric mapping as proven.
No non-default values exist in Backup005 to confirm the enum order.


### User-supplied settings screenshots and SD-card cross-check (2026-12-12)

- Lenny Kravitz U002, Pad P9, Wave A "Verse" visibly has Playback Mode
  Loop, Poly/Mono Poly, and Start Click ON. Loop and Poly therefore coexist
  in the displayed device state; do not assume Loop permanently forces Mono.
- The same pad shows Sensitivity 24, Curve Normal, Threshold 04, Fixed
  Level 080, Kit FX Level 040, and MIDI Note Output Bb1-046.
- SONGS1.0 Pad P4 shows Curve Normal, Threshold 04, Fixed Level 080,
  Play Mode Audio Master, Play Beat 1/4, Stop Mode Solid Dim, Stop Beat 1/4,
  Kit FX Level 000, and Audio Output Phone Only.
- The supplied SD-card KIT/002.kit is "Cash Money Kit", not the
  screenshot's U002 "Lenny Kravitz". Do not treat those as the same kit
  based only on the U002 slot label. The screenshot and Backup005 Lenny
  Kravitz text export are consistent for Verse's Loop + Poly state, but
  numeric layer codes remain non-writable pending an exact matching kit
  binary or controlled before/after backup.

### Source clarification and direct screenshot match (2026-12-12)

The factory SD-card files and Backup005 are separate sources. Factory files
are reference data only; Backup005.bkf is the user's own backup and contains
their user kits and sampler settings. Do not compare screenshots to factory
KIT slot numbers.

The Backup005 Lenny Kravitz layer report identifies the exact user backup,
the Lenny Kravitz user kit, and an assigned layer named "Verse". The screenshot
shows Lenny Kravitz Pad P9 Wave A "Verse" with Playback Mode Loop and
Poly/Mono Poly. The matching Backup005 Verse layer stores Layer ID 09 = 2
and Layer ID 19 = 1. This directly confirms Layer ID 09 value 2 = Loop and
Layer ID 19 value 1 = Poly for this layer. Other Playback Mode codes remain
unconfirmed. Feel-page values should not be assigned to a specific KITI
position until pad-to-record ordering is established.


### Full resource inventory and layer-mode cross-check (2026-12-12)

- Inventory: 8,878 files under resources. The factory SD-card set contains 100 standalone KIT files, one combined factory kit file, 8,132 HAD metadata files, nine WAV sample-list indexes, setup/self-check/log data.
- Backup005 has a reversible 153,079,310-byte export split into 584 base64 parts with a manifest containing source offsets, per-part SHA-256 hashes, original length and whole-file SHA-256.
- A separate reversible 11,726,944-byte LDST_UPD.DAT export contains the Strike MultiPad v1.3 firmware update and its accompanying PDF manual.
- The exact Backup005 Lenny Kravitz Verse layer is matched to the user screenshot: ID 09 = 2 is Loop; ID 19 = 1 is Poly. These are now shown as confirmed in decoder descriptions. ID 19 = 0 is Mono by complement of the two-state field, but remains explicitly marked inferred.
- Layer Playback Mode 0, 1 and 5 remain candidate mappings. The manual's documented choices and the paired code-5 pattern support One Shot, Alter and Round Robin respectively, but only code 2 = Loop has direct screenshot-to-backup confirmation.
- Factory SD resources and Backup005 remain separate sources: factory kit files provide reference kits/catalogue data, not the user's kit state.


## Resource-based decoding continuation — evidence reconciliation (2026-12-12)

The detailed notes now explicitly reconcile older provisional statements with the direct user evidence. The matching Backup005 Lenny Kravitz Verse layer and screenshot confirm Layer ID 09 value 2 = Loop and Layer ID 19 value 1 = Poly. The screenshot demonstrates Loop and Poly coexist. Layer ID 19 value 0 = Mono is complementary/inferred, not directly observed. Other Playback Mode values remain candidates; code 5 is a strong RoundRobin candidate, not confirmed.

Decoding workflow for remaining controls: firmware 1.3 strings identify labels; the official manual supplies choices/ranges; Backup005 provides real stored values; screenshots provide visible settings. These sources must be joined only when the exact kit/record/layer identity is established. Factory SD kits are reference material and must not be matched to user screenshots by slot number. The systempara.stp SETH file is global setup data, not a kit/layer parameter table; its repeated 0x400-byte groups need a controlled before/after global-setting backup before any field is named.

Highest-value remaining pad candidates are KITI IDs 11 Sensitivity, 12 Threshold, 10 Fixed Level, and 16 Kit FX Level. KITI IDs 0C, 0F, 13, 14, 15, 0E, and 17 have firmware/manual label or option-count clues, and the SONGS1.0 P4 screenshots show useful non-default settings, but record-to-control identity is still unresolved. Layer Pan/Fade/Priority candidates remain display-only without a non-default byte-to-screen match. No new parameter writes are enabled by this pass.

CI note: run 48949668049 failed at commit 45c4dd8 because that commit's decoder referenced GetVelocityCurveName before the method was present in that exact commit. The current branch file now contains the method; a later commit must be verified by a fresh Windows build before calling the branch build-ready.


## Editor UI update — Poly / Mono visibility (2026-12-12)

Wave A and Wave B details now each display Poly / Mono from layer parameter ID 19. Stored value 1 is labelled Poly (directly corroborated by the matching Backup005 Lenny Kravitz Verse layer and device screenshot); value 0 is labelled Mono (complementary-value inference). This field remains read-only. Playback Mode display remains read-only and preserves all values; the UI now explains that code 2 = Loop is confirmed while other enum values remain unresolved. Regression tests now assert the user-visible display text for Loop, Poly, and inferred Mono. No raw metadata or diagnostic UI was added.


## Pad Output fields added to the editor (2026-12-12)

The selected KITI record's Pad Response panel now includes Kit FX Level (clearly marked candidate, KITI ID 16) and MIDI Note Output (KITI ID 08, documented field), alongside Sensitivity, Curve, Threshold and Fixed Level. They are read-only; no KITI setting write support was added. The UI continues to state that physical pad-to-KITI mapping is unverified.


# HANDOFF / NEXT-SESSION CHECKPOINT (2026-12-15)

## Active working baseline

- Continue from branch `feature/confirmed-loop-playback-edit`.
- Do not silently switch to `main` or the separate `parameter-decoding-corrections` branch.
- The feature branch contains substantially more implementation and analysis than the earlier decoder-only branch. Compare histories and reconcile deliberately before any merge/cherry-pick; do not overwrite either branch.
- The earlier pull request #1 (from `parameter-decoding-corrections`) overlaps this branch's Play Mode display work. Do not merge it blindly or duplicate its changes.
- The feature branch has not been declared build-verified. A prior CI run failed at an older commit because `GetVelocityCurveName` was missing at that commit. Run a fresh Windows/.NET build and regression suite against the current HEAD before claiming build success.

## Confirmed decoder distinctions — do not regress

- KITI parameter ID `0x13`: KITI-position Play Mode; value `0` = Loop is device-confirmed.
- Layer parameter ID `0x09`: per-sample-layer Playback Mode; value `2` = Loop is device-confirmed.
- These are separate parameter namespaces and different controls. Never describe KITI ID 13 as a global kit-wide setting, and never conflate its value 0 with Layer ID 09 value 2.
- Layer ID `0x19`: value `1` = Poly is screenshot-confirmed; value `0` = Mono is inferred by complement, not independently device-confirmed.
- Layer ID `0x00`: Layer Volume, 0–100.
- Layer ID `0x02`: Pan is strongly supported by 0–30 values and the manual's L15–Center–R15 scale, but remains read-only pending direct device-side comparison.

## Existing edit capability on this branch

- `LayerEditWriter.cs` and the editor flow support staged edits to velocity low/high, sample reference, and layer volume, followed by exporting the modified kit.
- The Playback Mode selector in `MainWindow.xaml` defaults to preserving the stored value and offers one explicit write choice: Layer ID `0x09` code `2` = Loop.
- `LayerEditWriter.TryApply` accepts an optional playback-mode edit and permits only code `2`; it requires exactly one Layer ID `0x09` slot.
- Missing/duplicate slots and every unconfirmed playback code are rejected before any bytes are changed. The writer changes only the parameter value byte and preserves its ID, metadata, and unrelated layer bytes.

## Confirmed Loop edit implementation — complete (2026-12-15)

The scoped Layer Playback Mode edit is implemented:
1. The UI defaults to "Keep current value" and offers only "Set selected layer to Loop (confirmed code 2)".
2. The writer's optional playback-mode argument is a no-op when absent.
3. A write requires exactly one Layer ID `0x09` entry; missing or duplicate slots are rejected.
4. Only that entry's value byte is changed. The ID, both metadata bytes, and all unrelated bytes are preserved.
5. Regression coverage verifies the confirmed write, missing/duplicate IDs, unsupported code 4, incomplete layer block, and exact byte preservation. The existing atomic-edit test also verifies that omitting the optional playback edit preserves the original mode byte.
6. Codes 0, 1, 4, 5, and all other unverified values remain non-selectable and preserved.

## Decoding roadmap after the safe writer

Prioritize evidence gathering and read-only decoding for:
- Layer IDs `0x1A` / `0x1B`: determine Fade In vs Fade Out ordering using a controlled device change and before/after backup pair.
- Layer ID `0x1C`: Priority candidate; establish numeric labels.
- Layer ID `0x02`: Pan candidate; verify encoding against device settings.
- KITI ID `0x0C`: distinguish Sync Group from LED Color.
- KITI ID `0x0F`: decode Stop Mode values.
- KITI IDs `0x0E` and `0x17`: resolve Play Beat / Stop Beat pairing, order, and special value 40.
- KITI ID `0x14`: Control Mode is structurally strengthened by factory-preset patterns but remains not device-confirmed; keep numeric/read-only.
- `systempara.stp`: separate global setup structure with repeated 0x400-byte groups; do not treat as KITI/layer records or name fields without controlled before/after global-setting comparisons.

## Factory preset structural correction to retain

The corrected factory parse is 100 KITH blocks at 0x2660-byte strides, each with 24 KITI records at KITH +0x260 and 0x180-byte strides: 2,400 KITI records total. Each KITI has two 0x60-byte layer blocks at +0x80 and +0xE0, for 4,800 layer parameter tables. KITI parameter tables start at KITI +0x28; layer parameter tables start at layer +0x08. An earlier incorrect alignment/count analysis was explicitly withdrawn in the detailed notes; do not reuse its 535-record count or +0x8B/+0x8F slot assumptions.

## Evidence and safety rules

- Keep the confidence distinction explicit: device-confirmed, strongly supported candidate, weak candidate, inferred, unknown.
- Firmware strings/menu order and frequency patterns are clues, not sufficient alone to confirm numeric enum values.
- Match screenshots to backups only when kit/record/layer identity is established.
- Factory presets are reference material, not the user's current kit state.
- KITI logical record index is not a proven physical pad/trigger mapping.
- Keep diagnostic/raw-byte UI out of scope unless needed to support a concrete decoding or editing task.
- Record negative findings and exact evidence, not just conclusions.


## Layer-header auxiliary byte +0x05 — Start Click candidate (2026-12-15)

A new cross-check identified a promising field outside the 22-entry layer
parameter table. The layer decoder already preserves byte +0x05 separately
as `AuxiliaryByte05`; it is not part of the sample reference, velocity
low/high bytes (+0x00..+0x03), or the parameter table beginning at +0x08.

In the Backup005 Lenny Kravitz layer report:
- Layer A sample `Verse` has auxiliary bytes +0x04..+0x07 = `00 01 00 00`,
  so byte +0x05 = 1.
- The user's matching device screenshot for Lenny Kravitz / Verse visibly
  shows Start Click = ON.
- Other assigned layers in that same kit report (BigBen, TRAIMO~1, and
  Bongo Small _02) have byte +0x05 = 0. Unassigned layers also show 0.

This is a plausible direct correlation for layer-header byte +0x05 =
Start Click state (1 = On, 0 = Off), but it is not yet a confirmed mapping:
the screenshot gives a positive example only, and the other samples'
Start Click settings are not independently visible. The byte could also
correlate with another per-layer property. Keep the byte preserved and
read-only; do not add a writer or user-facing label yet.

Next validation: obtain a second screenshot or controlled before/after
backup for the same assigned layer with Start Click toggled Off/On while
leaving sample assignment and all other settings unchanged. Confirm that
only byte +0x05 changes, and repeat once. If confirmed, document its
scope and polarity before adding an editor control.

This finding is based on the exact Backup005 Lenny Kravitz report and the
user-supplied matching Verse screenshot. It does not change any existing
parameter-ID mapping or write behavior.


## Firmware 1.3 string-table and factory Playback Mode cross-check (2026-12-15)

The reversible firmware update export
`resources/Strike-Multipad-Feature-Update-v1_3-LDST_UPD_TextExport/`
was scanned for printable strings. The export manifest records a verified
11,726,944-byte original with SHA-256
`835F3EE81DD1F3CC37D08FD37F4818AF971845998F6E6AECA2F8C679A2AF546A`.
The extracted UI vocabulary includes distinct labels for Playback Mode,
Play Mode, Stop Mode, Start Click, Poly/Mono, Sync Group, Retrigger,
Logo/Stop/Play Color, Logo/Stop/Play Beat, Fade In, Fade Out, Pan,
Priority, Sensitivity, Threshold, Fixed Level, Kit Level, and Kit FX Level.
It also contains option strings including OneShot, Loop, Alter, LoopBeat,
RRobin, Mono, and Poly. These strings confirm the device UI terminology,
but string-table order alone is not treated as a binary enum map.

### Stronger Layer ID 09 result: code 4 is the RoundRobin leader

I re-parsed the checked-in
`resources/alesis strike multipad back up sd(no wav files)/BACKUP/KIT/STRIKE_PRESET_KIT.fac`
directly (992,288 bytes; 100 KITH blocks; 4,800 layer parameter tables).
Layer ID 09 / metadata 00 05 distribution is:
- code 0: 4,204 entries
- code 2: 122 entries
- code 4: 474 entries
- no code 5 entries in this factory file

Crucially, code 4 occurs on 452 assigned layers, and those form exactly
226 two-layer KITI positions. Every one of those 226 assigned two-layer
positions has code 4 on both layers. The remaining 22 code-4 entries are
unassigned template layers. This exact paired-layer pattern is strongly
consistent with the official RoundRobin behavior that automatically
sets both layers to RoundRobin. Code 4 is therefore the leading
RoundRobin mapping, substantially stronger than the previous code-5
hypothesis based on the single paired example in Backup005.

Backup005 contains two code-5 assigned layers in one paired position,
but code 5 does not occur in the factory preset. Do not label code 5
RoundRobin; keep it unmapped pending evidence. Current Layer ID 09
interpretations: code 2 = Loop (device/screenshot-confirmed); code 4 =
RoundRobin (strong structural candidate); code 0 = OneShot candidate;
code 1 = Alter candidate; code 5 = unknown. The firmware string
`LoopBeat` is present, but no numeric code is assigned to it.

### Layer-header byte +0x05 follow-up

A direct scan of all 4,800 factory layer blocks found byte +0x05 = 0
in every block (as well as +0x04, +0x06, and +0x07). In Backup005,
the only nonzero example in the inspected Lenny Kravitz report is the
assigned Verse layer (+0x05 = 1), matching the screenshot's Start Click
= ON. Other assigned layers in that kit and the assigned layers in
CUSTOM DRUMS show 0. This supports a possible default-Off / enabled-On
Start Click field, but still rests on one screenshot-backed positive
example. Keep read-only and candidate-labelled; no writer or UI edit
control is authorized yet.

### Additional firmware label cross-checks

The 1.3 firmware vocabulary makes these existing candidates more
specific, without by itself proving their numeric IDs:
- KITI ID 0C: Sync Group is now favored over an LED Color interpretation;
  the same string table separately exposes Logo Color, Stop Color, and
  Play Color labels. Keep Sync Group as a strong candidate, not confirmed.
- KITI ID 0F: exact Stop Mode label supports the existing LED Stop Mode
  candidate; numeric value labels remain unknown.
- Layer ID 1A/1B: Fade In and Fade Out labels support the pair; order
  remains unresolved.
- Layer ID 1C: Priority label supports the existing candidate; numeric
  Low/Medium/High mapping remains unknown.
- Layer ID 02: Pan label supports the existing Layer Pan candidate;
  KITI ID 02 remains separate and unresolved.
- Layer ID 19: firmware has Mono and Poly labels. Code 1 = Poly remains
  screenshot-confirmed; code 0 = Mono is strengthened as the only
  complementary binary value but is still inferred, not independently
  screenshot-confirmed.

No new device backups were needed. The firmware string scan and factory
preset re-parse used only checked-in resources. No full application build
or regression test run was performed for this update.


## Implementation and CI checkpoint (2026-12-15)

- `StrikeParameterDecoder.cs` now displays Layer ID 09 code 4 as
  RoundRobin with strong factory-preset evidence. Code 5 is explicitly
  shown as unmapped; the earlier code-5 RoundRobin hypothesis has been
  withdrawn. Code 2 remains the only screenshot/device-confirmed Loop
  mapping for this layer field.
- Regression checks now cover code 4's 452 assigned layers, 22
  unassigned template layers, and 226 paired assigned positions.
- KITI ID 0C confidence text now incorporates the exact firmware
  Sync Group label and separate Logo/Stop/Play Color labels.
- GitHub Actions Windows build for latest commit
  `25f56ee2533cc025f3dd6e7d8779e34c2563b9ea` was still in progress
  at the time of this checkpoint. An earlier run at commit
  `65ea17f5366d4cca7d0216ca7f45d81c6e8ba983` and the subsequent
  test-update run built successfully but failed the regression step:
  the suite still asserted the old `pad-level Play Mode` wording after
  the decoder had been corrected to `KITI-position Play Mode`. The
  assertion has now been aligned, and the outdated code-4-unmapped
  expectation has also been replaced with the paired-layer evidence
  checks. Do not treat those earlier failures as the final result.
- No local build was run in this session. Await the latest CI result
  before claiming build/test success.

## Decoder investigation checkpoint — Play/Stop Beat, Fade, Priority (2026-12-15)

The existing firmware export and corrected factory-preset parse were re-reviewed against the current decoder and regression assertions. No new numeric enum mapping is justified from the checked-in evidence; the read-only status below is intentional.

- **KITI IDs 0x0E and 0x17 — Play Beat / Stop Beat pair:** firmware contains both exact UI labels and the manual documents beat divisions 1/2, 1/4, 1/8, and 1/16. In the 2,400-record factory parse, ID 0x0E has values 0 (560), 1 (40), and 40 (1,800); ID 0x17 has values 0 (600) and 40 (1,800). The value 40 occurs in both fields at every position in 75 KITH blocks. In the other 25 named kits, ID 0x0E uses only 0/1 and ID 0x17 is 0 throughout. This supports a paired-control interpretation and suggests 40 is a sentinel/default for the 75 templates, but does not identify which ID is Play Beat versus Stop Beat or map 0/1 to beat divisions. Keep both numeric and read-only.
- **Layer IDs 0x1A and 0x1B — Fade In / Fade Out:** firmware confirms the two UI labels and the factory metadata is 00 64 for both IDs. Across 4,800 layer entries, ID 0x1A has values 0 (4,778) and 10 (22); ID 0x1B has values 0 (4,770), 60 (20), and 100 (10). These nonzero values support two independent 0–100 controls, but the available preset patterns do not establish which ID is Fade In and which is Fade Out. Keep the pair named but order unresolved; do not add writes.
- **Layer ID 0x1C — Priority:** the firmware label and metadata 00 02 support a three-choice field. Factory values are 0 (4,792) and 2 (8); value 1 is absent. This does not establish Low/Medium/High ordering or even which endpoint is Low/High. Keep numeric and read-only.
- **KITI ID 0x0F — Stop Mode:** firmware label and metadata 00 05 support the candidate. Factory values are 0 (2,173), 1 (165), 2 (42), and 3 (20); codes 4 and 5 are absent. The six documented menu choices provide a possible menu-order hypothesis only, not a confirmed enum. Keep numeric labels unassigned.
- **KITI ID 0x0C — Sync Group:** separate firmware strings for Sync Group, Logo Color, Stop Color, and Play Color, plus grouped-position patterns in Latin Loops and Synth Loops, make Sync Group the leading candidate. It remains unconfirmed and its numeric values remain unlabelled/read-only.

### CI verification and current branch head

The Windows workflow run [49499920750](https://github.com/Ksvetikas/StrikeMultiPadEditor/actions/runs/49499920750), for source/test commit `5b672c3090ae09657a6eec1a1bfba7fcfd324c0b`, completed successfully on 2026-12-15. Both substantive steps passed on the Windows runner with .NET 10: **Build WPF editor** and **Run binary regression checks**. The regression step includes the updated KITI-position terminology assertion and the factory paired-layer code-4 RoundRobin checks.

The current feature branch HEAD is `6f729fddb9a6eb7abb063249ae609dd4bc125868`. That commit changes only this progress document, so the successful build/test result applies to the unchanged application and test source at the current HEAD. No local build was run. This CI result does not validate any of the still-candidate mappings above or replace a real-device round trip.

### Next evidence-driven work

Continue with the remaining checked-in firmware and factory/Backup005 resources, but do not manufacture enum meanings from frequency or menu order. For Play/Stop Beat, Fade In/Out, Priority, Stop Mode, and Sync Group, the next decisive evidence would be a controlled one-setting device change with a before/after backup; absent that, retain numeric values and preserve all raw bytes. Do not ask the user for another backup as a prerequisite to unrelated code improvements.


## Confirmed Loop writer — Windows CI verification (2026-12-15)

GitHub Actions run [49500750962](https://github.com/Ksvetikas/StrikeMultiPadEditor/actions/runs/49500750962), for commit `895f4f299099a1989b5a81e34bdd2daa0e08aac5`, completed with conclusion **success**. Both substantive steps passed on the Windows runner with .NET 10:

- **Build WPF editor** — success.
- **Run binary regression checks** — success, including the new confirmed Loop write and playback-slot guard test.

The new UI and writer changes are committed on `feature/confirmed-loop-playback-edit`. This validates compilation and the synthetic regression suite; it does not replace a real-device round trip. Only Layer ID `0x09` code `2` is enabled for writing. The code-4 RoundRobin interpretation remains a strong factory-preset candidate, not an editable/confirmed value.

## SD user KIT collection cross-check — 2026-12-15

The checked-in resource directory
`resources/alesis strike multipad back up sd(no wav files)/KIT/`
was scanned in addition to the factory preset and Backup005. It contains
100 numbered `.kit` slots but only 33 distinct binary files by Git blob
SHA; the other 67 slots are duplicate copies. Each distinct file is one
9,824-byte KITH block containing 24 KITI positions and 48 layer blocks.
The scan therefore covers 792 KITI positions and 1,584 layer headers,
without inflating counts by repeatedly counting identical slots.

### Independent user-kit evidence

- **Start Click auxiliary byte:** layer-header byte +0x05 is 0 in all
  1,584 layer blocks across the 33 distinct user KIT files. The factory
  preset also has 0 in all 4,800 layer headers. Backup005's screenshot-
  backed Lenny Kravitz Verse layer remains the only inspected +0x05=1
  example. This strengthens 0=Off as a likely default, but does not add
  another positive example or justify a writer/UI control. Keep raw and
  read-only.
- **KITI IDs 0x0E / 0x17:** across 792 user-kit KITI positions, ID 0x0E
  has values 0 (560), 1 (40), and 40 (192); ID 0x17 has 0 (600) and
  40 (192). Every user-kit position with 0x0E=40 also has 0x17=40.
  Where 40 is absent, ID 0x0E uses only 0/1 and ID 0x17 is 0. This
  independently reproduces the factory paired-field pattern and supports
  40 as a special/default sentinel. It still does not identify which ID
  is Play Beat versus Stop Beat or map 0/1 to beat divisions.
- **Layer ID 0x1A:** values 0 (1,562) and 10 (22) across 1,584 layers.
- **Layer ID 0x1B:** values 0 (1,554), 60 (20), and 100 (10).
  These exact nonzero counts match the 4,800-layer factory preset
  (ID 0x1A value 10 in 22 layers; ID 0x1B values 60 in 20 and 100 in
  10). In user kit 027, all 20 layers with ID 0x1A=10 also have
  ID 0x1B=60. This strongly reinforces the paired 0–100 Fade control
  interpretation, but still does not resolve which ID is Fade In and
  which is Fade Out.
- **Layer ID 0x1C Priority:** values 0 (1,576) and 2 (8) across 1,584
  layers, reproducing the factory preset's rare value-2 count of eight.
  The numeric Low/Medium/High ordering remains unknown.

The application decoder's confidence descriptions for IDs 0x0E, 0x17,
0x1A, 0x1B, and 0x1C have been updated to include this independent SD
collection cross-check. No candidate enum labels or writes were enabled.
The 33 distinct files were counted once each; duplicate numbered slots
were not treated as independent samples. No new device backup was needed.

### Next work

Use the same checked-in collection to examine remaining KITI/layer fields
and the setup/log resources where their formats can be read safely.
Do not infer physical pad mapping from KITI array order. Keep uncertain
fields numeric/read-only and prioritize useful editing improvements only
where a value and byte layout are already confirmed.

## Remaining SD support-file inspection — 2026-12-15

The same SD resource collection was checked for additional parameter
evidence:

- `SETUP/systempara.stp` is 18,816 bytes: 18 complete 0x400-byte
  regions plus a final 0x180-byte tail. Its only printable ASCII token
  is `SETH`; no readable setting labels or direct field-to-control
  mapping were found. Keep it separate from KITI/layer parameter tables.
- `SelfCheck.bin` is a 16,384-byte repeated printable-character test
  pattern, not an identifiable settings table.
- `LOG/SysInfo.log` is a 742,767-byte event log. It identifies SD Card
  Version `V00.00.44` and contains repeated initialization records,
  25 "Delete all kit files" messages, and 50 error records, including
  one `KIT_03,Kit loading error!` record and multiple file-search,
  audio-read, SD-open, and import errors. The repository explicitly
  omits WAV assets, so audio/file errors cannot be attributed to kit
  parameter corruption from this log alone. The log contains no direct
  Start Click, Play Beat, Stop Beat, Fade, or Priority setting labels.
  Treat it as device/SD operational context, not a source for enum
  mappings.

No additional writable parameter mapping was justified by these support
files. The user KIT cross-check above remains the substantive new
parameter evidence.

### Additional Playback Mode code-4 cross-check in user KIT files

A follow-up pass over all 33 distinct user KIT binaries parsed the two
layer tables in every KITI position and classified sample assignments
using the existing layer-header sample-reference field. The independent
user-kit result exactly reproduces the factory paired-layer structure:

- 452 assigned code-4 layers.
- Exactly 226 KITI positions with both assigned layers set to code 4.
- 22 unassigned code-4 template layers.
- Zero positions with only one assigned code-4 layer.
- No code-5 entries in the user KIT collection.

This is strong independent corroboration for the RoundRobin candidate,
because Alesis documents that RoundRobin automatically applies to both
layers. It is still not a controlled device-side confirmation, so code 4
remains read-only and is not offered as a writer option. The decoder's
confidence text and display label now identify the combined factory +
user-kit evidence; regression assertions protect the paired-position
and no-single-layer conditions.

## SD collection decoder update — Windows CI checkpoint (2026-12-15)

The decoder confidence text now includes the user KIT cross-check for
KITI IDs 0x0E/0x17 and Layer IDs 0x1A/0x1B/0x1C. Layer Playback Mode
code 4 is now described as supported by both factory and user-kit
paired-layer structure, while remaining explicitly a read-only candidate.

The regression expectations were updated to match the expanded evidence
text. Intermediate CI attempts built successfully but failed on stale
string assertions (first the revised Play/Stop Beat wording, then the
revised Priority wording); these were assertion-text mismatches, not
compiler errors or discovered binary regressions. The final Windows
workflow run [49503429318](https://github.com/Ksvetikas/StrikeMultiPadEditor/actions/runs/49503429318)
for test/code commit `2cd175caf4cd75aa1921964a940e092bb467795a`
completed successfully:
- Build WPF editor — success.
- Run binary regression checks — success.

The later commits in this checkpoint update only development/decoding
documentation. No local build was run. This CI validates the current
decoder and regression code, but does not device-confirm RoundRobin,
Fade field order, Priority labels, or the Play/Stop Beat enum.
