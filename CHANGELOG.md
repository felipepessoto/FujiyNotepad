# Changelog

All notable changes to FujiyNotepad are documented here. The format is based on
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project uses a `major.minor.0` release
tag per published build. Each release also has downloadable builds and notes on the
[GitHub Releases](https://github.com/felipepessoto/FujiyNotepad/releases) page.

## [Unreleased]

<!-- Release notes are not written here. Each change adds its own file under changelog.d/<category>/, so
     concurrent pull requests never touch the same file. See changelog.d/README.md, and run
     ./scripts/assemble-changelog.ps1 -Preview to see what is queued for the next release. -->

## [4.17.0] - 2026-12-18

### Added
- **Exclude noisy lines from the filter view** — turn on Exclude to hide lines matching a term or regex,
  with the same case and whole-word options. Copy Filtered Lines and Save Filtered Lines As export the
  remaining rows; severity presets still start in inclusion mode (issue #155).

### Fixed
- **Stricter UTF-8 auto-detection** — when no byte-order mark or UTF-16 pattern identifies the encoding,
  malformed UTF-8 now falls back to Windows-1252. Valid characters cut off by the detection sample are still
  accepted (issue #197).
- **Accurate character counts for large Unicode files** — UTF-8 characters and UTF-16 surrogate pairs split
  between read chunks no longer cause over- or under-counting (issue #201).

### Security
- **Bundled .NET security fixes** — FujiyNotepad now includes the fixes from .NET 11.0.1. Update the app
  itself to get these fixes; installing .NET separately does not update the bundled runtime (PR #218).

### Internal
- **Safer local UI tests** — the harness stops only the viewer it launched, rejects overlapping runs and
  detected same-user viewers (including other sessions), and protects the viewer's Windows settings location
  even when environment variables are overridden. Settings are restored only after confirming its process
  has exited; failed restoration retains recovery files and instructions instead of silently losing settings
  (issue #199).
- **Safer downloadable packages** — CI and packaging now share conservative pruning, preserve required runtime
  and localized resources, and exercise the extracted final ZIPs on x64, x86 and native ARM64, retaining package
  diagnostics when validation fails (issue #200).
- **Updated test framework** — the engine and presentation tests now use xUnit v3 instead of the deprecated
  v2 package, with the same `dotnet test` commands and coverage checks (PR #218).

## [4.16.0] - 2026-11-11

### Changed
- **.NET 11 runtime** — Move to stable .NET 11 while retaining self-contained Native AOT builds for x64,
  ARM64, and x86. Intel/AMD CPUs now need x86-64-v2-class features, including SSE4.2 and POPCNT; the Windows
  version floor and ARM64 CPU minimum are unchanged, and no separate runtime installation is needed (issue #192).

## [4.15.0] - 2026-11-11

### Changed
- **Updated Windows UI runtime** — bundles Windows App SDK 2.6.5 with servicing fixes for file-picker focus,
  rendering, and popup handling, while preserving the existing text renderer and styles (issue #191).

## [4.14.0] - 2026-09-25

### Added
- **One-click severity filtering** — choose a minimum level from the Filter bar's Severity menu to hide
  lower-severity noise immediately, such as showing only WARN / ERROR / FATAL lines. The generated filter
  stays editable and works with Copy / Save Matching Lines and highlight rules (issue #126).

## [4.13.0] - 2026-08-06

### Fixed
- **A slow regular expression can no longer freeze the app** — Find, Filter and highlight-rule patterns now
  carry a per-line time limit, so a pattern with catastrophic backtracking (e.g. `(a+)+$` meeting a long line)
  is abandoned instead of hanging. Find and Filter report *"Regex too slow"*; a highlight rule that exceeds the
  budget switches itself off rather than stalling every repaint. This mattered most for highlight rules: they
  are saved, so a bad one used to make the app unusable on every launch with no way to fix it from inside the
  app (issue #163).
- **Filter's whole-word option gave different results on non-English text depending on timing** — with the
  whole-word toggle on, a term surrounded by non-Latin characters (e.g. CJK) matched or didn't depending on
  whether the line index had finished building, because the two code paths that implement the filter disagreed
  about what counts as a word character. Both now use the same rule (issue #164).
- **Crash after a log rotation / truncation** — if the open file shrank on disk (`logrotate` copytruncate,
  `> app.log`) while the app still held the longer index, the next repaint could throw an unhandled
  `IndexOutOfRangeException` and terminate the app. The line lookup now clamps to the last line that still
  exists, matching how offset-to-line already behaved (issue #165).
- **Index corruption from Stop then Start indexing** — *Edit > Start indexing* no longer starts a second
  indexing pass while the previous one is still stopping. Two passes writing the same index could double the
  reported line count and leave the index unsorted, which broke line lookups and could in turn trigger the
  crash above. Starting a pass while one is running is now rejected outright rather than silently corrupting
  the index (issue #166).
- **"Stop indexing" did nothing on files with very long lines** — cancellation was only checked once per line
  found, so on a file with a huge single line (minified JS/JSON, a base64 blob, a one-line SQL dump) stopping
  the index — and therefore opening another file, reloading, or closing — waited for the scan to reach the next
  newline, making the app look hung. The scan is now cancelled directly (issue #167).
- **Stale last line while following a growing file** — with Follow Tail on, a background Find/count running at
  the moment the file grew could write the pre-append text of the final line back into the cache just after it
  was invalidated, leaving the view showing a truncated last line until the file next changed size (and
  indefinitely if it stopped growing). The decode is now discarded if the file changed while it was in flight
  (issue #168).
- **Filter could show a row that doesn't contain the search term** — when the file grew while a Filter scan was
  running (or Follow Tail restarted indexing underneath it), matches in the not-yet-indexed region were all
  attributed to the last known line, producing a bogus row — sometimes one past the end of the file — and hiding
  the real matches. The scan is now limited to the region the line index actually covers (issue #169).

### Internal
- **Diagnostic logging for silent failures** — the deliberately-swallowed exceptions behind three best-effort
  operations (the file-change watcher failing to start, a tail read failing, and indexing teardown) are now
  recorded to `%LOCALAPPDATA%\FujiyNotepad\diagnostics.log` (separate from `crash.log`, which stays reserved for
  real crashes) so a persistently-failing watcher or an unexpected fault is diagnosable instead of invisible.
  Reports are de-duplicated per site, so a per-tick failure logs once rather than every tick. No behaviour change
  (issue #143).
- **Multi-byte encoding hardening** — systematic Core coverage for UTF-16 LE/BE and UTF-32 across the whole
  chain that has to agree about code-unit boundaries: match alignment, whole-word neighbours, surrogate pairs
  through line decoding and byte→char column mapping, BOM handling, truncated/misaligned input, multi-byte line
  terminators, and the literal-filter fast path cross-checked against the per-line decode path. Uncovered the
  whole-word inconsistency fixed above (issue #164).
- **Changelog notes moved to per-change files** — each pull request now adds its release note as its own file
  under `changelog.d/`, instead of every one appending to the same `[Unreleased]` section of `CHANGELOG.md`.
  Two pull requests no longer touch the same file, so a merge stops leaving every other open pull request
  conflicting over release notes. `scripts/assemble-changelog.ps1` previews what is queued and folds the
  fragments into `CHANGELOG.md` when a release is cut; CI rejects a malformed fragment on the pull request
  that adds it (issue #175).

## [4.12.0] - 2026-07-14

### Added
- **Match whole word in the Filter bar** — the Filter / grep view now has a **whole-word** (`[ab]`) toggle next to
  Match case and Regex, matching the Find bar, so you can filter to lines containing a term only as a standalone
  word (e.g. `id` without matching `width`). It works with the fast literal scan and with the regex toggle (which
  wraps the pattern in `\b(?:…)\b`).
- **Progress bar for long operations** — the status bar now shows a determinate progress bar while building the
  line index, running a Filter scan, and generating the sample file, so the wait on a very large file is legible
  instead of just a percentage in text. Sample-file generation can also be **cancelled** with a Cancel button next
  to the bar (the index already has *View > Stop Indexing* and a Filter is cancelled with Esc); cancelling sample
  generation removes the partial file (issue #144).

## [4.11.0] - 2026-06-21

### Added
- **Spark / YARN highlight preset** — the Highlight Rules dialog's **Insert preset** menu has a new
  **Spark / YARN** preset tuned for Apache Spark driver/executor logs: it emphasises scheduler and lifecycle
  events (job/stage scheduling, executor add/remove, durations) and failures, while dimming the repetitive
  token/SAS boilerplate (`TokenLibrary`, `SystemSASProviderWithRefresh`, ...). Drop it in and tweak as needed.

### Fixed
- **Selection highlighting now works during a search** — selecting a word while the Find bar is active now
  highlights that word's other occurrences too, alongside the search matches. Previously the selection
  highlight stood down entirely whenever Find was active. Occurrences that land exactly on a Find match are
  still skipped, so selecting the searched word itself doesn't paint a second colour over the Find highlights.
- **Scrollbar stays visible with markers** — the find-match and bookmark ticks on the scrollbar are now drawn
  in a narrow overview-ruler strip on the inner edge instead of across the whole scrollbar, so they no longer
  cover the scrollbar thumb. Previously a search that matched many lines painted over the thumb and made the
  scroll position impossible to find.

### Internal
- **Less GC pressure on the search hot path** — the ~1 MiB byte buffer used to scan the file for every Find,
  Find Previous, line-index expansion and filter pass is now rented from a shared pool instead of allocated
  each call. That buffer was a Large Object Heap allocation, so reusing it removes the per-operation LOH
  allocations and the Gen 2 garbage collections they triggered (measured ~1 MB/op → a few hundred bytes/op on
  the engine benchmarks), with no change in throughput or behaviour.
- **Less allocation while scrolling** — building a line's on-screen layout now takes an allocation-free fast
  path for the common line that has no tabs and no double-width characters (its display text is the source and
  its column maps are the identity). This removes the two integer maps and the string copy (~1.4 KB for a
  100-char line) that were allocated per newly-revealed line, so fast scrolling churns the GC less.
- **Filter and export no longer thrash the line cache** — a full-file Filter/grep scan (and the matching-line
  export) reads every line exactly once, so it now reads through a non-caching path instead of inserting every
  line into the bounded line cache. Previously a big scan evicted the lines the viewport was showing (and
  re-stored lines it never revisits); the viewport's cached lines now survive a filter.
- **Less allocation during random navigation** — expanding a line-index checkpoint block (done when jumping
  around a huge file via Go To Line/Offset/Percentage or the scrollbar) now writes the line offsets straight
  into the cached array instead of via a throwaway list, roughly halving the per-block allocation (measured
  ~16.3 MB -> ~8.3 MB for 1000 cold random line reads on the engine benchmark). No behaviour change.
- **Less duplicated UI code** — the Find and Filter bars' option toggles (match case / regex) now share a single
  `OptionToggleStyle`, and the file open and close paths call shared `ResetFollowTailState`,
  `ResetFindAndCountState` and `SetFileCommandsEnabled` helpers instead of repeating the same reset/teardown and
  menu-enable blocks (issue #146). No behaviour change.
- **Faster literal Filter** — applying a Filter with a plain (non-regex) term over a fully-indexed file now scans
  the raw bytes with the same vectorized engine Find uses and maps matches to lines, instead of decoding and
  testing every line. Its cost scales with the number of matches rather than the total line count, so filtering a
  huge log down to a handful of lines is far faster and allocates far less (~33x faster and ~196 MB -> under 1 KB
  allocated on the engine benchmark's rare-literal filter). A regex filter, a non-ASCII case-insensitive term, or a
  file that is still indexing keep the per-line scan. The literal filter now also matches consistently with Find,
  including a term that occurs beyond a very long line's first 64 KB — which the old per-line filter (it truncates
  each line at 64 KB before testing) could miss.

## [4.10.0] - 2026-06-19

### Added
- **Highlight occurrences of the selected text** — selecting a word (or any single-line run of text) now subtly
  highlights every other occurrence of it in view, so you can eyeball where a token recurs without running a
  search. It's a single-line, length-bounded reading aid that stands aside while Find is active (Find wins), and
  you can turn it off any time with **View ▸ Highlight Selection Occurrences** (the setting persists).
- **Word wrap** — **View ▸ Word Wrap** wraps long lines to the window width instead of scrolling sideways
  (the horizontal scrollbar hides while it's on). It keeps the constant-memory model — the file still scrolls
  by source line, so even multi-gigabyte files wrap instantly — and the setting persists across sessions.
- **Reopen last file on startup** — launching with no file now reopens the file you had open, scrolled back to
  where you left it (first visible line and caret), so resuming a big log is instant. Toggle it off any time
  with **File ▸ Reopen Last File on Startup** (which also forgets the remembered file). Closing a file
  explicitly with **File ▸ Close** (Ctrl+W) also clears it, so an intentionally-closed file isn't reopened —
  only closing the window resumes it next time.
- **Screen reader support for file content** — the text surface now exposes the caret line's text to Narrator
  and other assistive tech through UI Automation, reading each line aloud (via a UIA notification) as you move
  through the file with the arrow keys, and announcing the line/column on focus. Previously the viewer could be
  focused but its content was opaque to screen readers.

### Fixed
- **Text stays rock-steady on caret blink** — the caret is now drawn as a separate composition overlay above
  the text surface, so the blink toggles only the caret and no longer repaints (and re-rasterizes) the text.
  This makes the long-standing "text shifts up/down by a pixel as the caret blinks" problem *structurally*
  impossible — at any display scale (it was most visible at 150%) and regardless of future layout changes —
  rather than relying on every redraw staying perfectly pixel-aligned. Line heights and tops are still snapped
  to whole physical pixels to keep the text crisp.

### Changed
- **Faster open for very large files** — the exact character count is no longer computed with a full-file
  decode every time you open a multi-gigabyte file. Above ~256 MB the status bar shows the file size with a
  **Count characters** action you can click when you actually want the exact total. Single-byte encodings
  (Windows-1252) still show the count instantly, since it equals the byte count.

### Internal
- **Localization** — user-facing strings now resolve from resource tables (`Strings/<lang>/Resources.resw`)
  instead of being hardcoded: the menu bar, Find/Filter bars, status-bar links, and all dialogs bind via
  `x:Uid` or a new AOT-safe `LocalizedStrings` (`ResourceLoader`) helper. A **Brazilian Portuguese (pt-BR)**
  translation ships as a worked example; set the `FUJIY_LANG` environment variable (e.g. `pt-BR`) to preview a
  language without changing Windows. English is the default/fallback — no visible change for English users.

## [4.9.0] - 2026-06-19

### Added
- **Search history** — the Find and Filter boxes remember recently used terms; press **Up / Down** in either
  box to recall them. The history persists across sessions and can be cleared from **Edit ▸ Clear Search
  History**.
- **Go To Percentage** — **Edit ▸ Go To Percentage…** jumps to a byte position by percentage (e.g. 50%),
  alongside Go To Line and Go To Offset. Works on huge files and even before indexing finishes.
- **Highlight presets** — the Highlight Rules dialog has an **Insert preset** menu with ready-made rule sets
  (Log levels, Web access log, JSON, Timestamps & IDs) you can drop in and then tweak.
- **Incremental find** — the Find bar highlights matches and shows the match count **as you type** (debounced),
  honouring the match-case / whole-word / regex toggles; Enter and F3 still jump between matches.
- **Follow Tail** — **View ▸ Follow Tail** live-tails a growing file (logs): appended lines are pulled in
  automatically and the view sticks to the end while you're at the bottom (scroll up to read history without
  being yanked). The status bar shows **Following**.
- **Open at a line from the command line** — `FujiyNotepad app.log --line 1234 --column 7` (or a trailing
  `app.log:1234:7`) opens the file and jumps to that location, so build output / grep / stack traces can link
  straight in. The drive colon in a Windows path is not mistaken for a line separator.
- **Read piped input** — `tool | FujiyNotepad -` reads standard input and shows it as it streams in, with
  **Follow Tail** on so the view keeps up with a live producer. The piped data is spooled to a temporary file
  (the viewer needs random access) which is removed automatically when the window closes.

### Fixed
- **No more text jitter** — the text no longer shifts up and down by a pixel as the caret blinks. The line
  height is now snapped to a whole device pixel so every line lands on the physical pixel grid, instead of
  being re-rasterized a pixel off between redraws.
- **Timestamp delta** now recognizes the `yyyy-MM-dd HH:mm:ss,SSS` log format — a comma before the
  milliseconds, as emitted by log4j and Python `logging` — and keeps sub-second precision, so two events
  within the same second no longer report a `0` delta.

### Internal
- A BenchmarkDotNet harness over the engine's hot paths plus a large-file integration test, guarding the
  large-file performance and memory behaviour.
- `TimestampParser`'s fixed patterns now use the source-generated `[GeneratedRegex]` engine (the
  Native-AOT-recommended path); behaviour is unchanged and the published-size impact is negligible (~15 KB).

## [4.8.0] - 2026-06-17

### Added
- **Bookmarks** — toggle lines (Ctrl+F2) and jump between them (F2 / Shift+F2), with ticks in a new
  scrollbar marker margin alongside find-match positions.
- **Theme override** — System / Light / Dark, plus **High Contrast** support on the Win2D text surface.
- **Show Whitespace** — spaces, tabs, trailing-space runs, and control characters as markers; the status bar
  shows the line-ending style (LF / CRLF / Mixed).
- **Filter export** — copy or save just the lines matching the current filter.
- **Timestamp delta** — selecting two timestamped log lines shows the elapsed time between them in the
  status bar.
- **Quick actions** — Copy File Path, Reveal in Explorer, and Copy with Line Numbers.
- **Crash diagnostics** — unhandled exceptions are written to `%LOCALAPPDATA%\FujiyNotepad\crash.log`.
- A richer **Open Sample** that showcases the features above.

### Changed
- Accessibility, async, and theming best-practices pass; modernized the find / filter / status surfaces.

### Internal
- App-layer UI tests drive the published app through UI Automation in CI; coverage is shown in the CI
  summary and gated at 85% line coverage. Refactors toward a device-free presentation layer.

## [4.7.0] - 2026-06-16

### Added
- Persistent **highlight rules** (colour text by pattern).
- **Filter / grep view** (show only matching lines).
- Line-ending type (LF / CRLF / Mixed) in the status bar.

## [4.6.0] - 2026-06-16

### Added
- **Sparse line index** — ~1024× less index memory for huge files.
- Reload the current file (F5) with a file-changed hint.
- Open shortcut (Ctrl+O), Go To Offset, and whole-word find in UTF-16 / UTF-32.

## [4.5.0] - 2026-06-15

### Added
- Selection length in the status bar.
- Line-number gutter (View ▸ Line Numbers).
- Open files that another process is still writing, and fail gracefully.

## [4.4.0] - 2026-06-15

### Added
- View options: monospace font choice, zoom, and a status-bar character count.
- Help ▸ About dialog.
- Character encoding support (UTF-16 / UTF-32 / ANSI) with auto-detection.

---

For releases **v4.3.0 and earlier**, see the
[GitHub Releases](https://github.com/felipepessoto/FujiyNotepad/releases) page.

[Unreleased]: https://github.com/felipepessoto/FujiyNotepad/compare/v4.8.0...HEAD
[4.8.0]: https://github.com/felipepessoto/FujiyNotepad/compare/v4.7.0...v4.8.0
[4.7.0]: https://github.com/felipepessoto/FujiyNotepad/compare/v4.6.0...v4.7.0
[4.6.0]: https://github.com/felipepessoto/FujiyNotepad/compare/v4.5.0...v4.6.0
[4.5.0]: https://github.com/felipepessoto/FujiyNotepad/compare/v4.4.0...v4.5.0
[4.4.0]: https://github.com/felipepessoto/FujiyNotepad/compare/v4.3.0...v4.4.0
