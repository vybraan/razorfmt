# Changelog

All notable changes to RazorFmt are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/); versions use SemVer.

## [Unreleased]

### Fixed

- Mixed Razor/markup `@{ ... }` blocks that use plain C# statements with a
  same-line brace, such as `foreach (var x in xs) {`, `if (...) {`, or
  `do {`, are no longer rejected with `RF022`.
- SVG containers such as `<defs>`, `<clipPath>`, `<linearGradient>`, `<mask>`,
  and `<filter>` are no longer treated as void elements, so SVG with child
  elements or explicit closing tags is no longer rejected with `RF020`.
- SVG and MathML elements such as `<g>`, `<path>`, and `<mrow>` now indent
  their children.

## [0.7.0] - 2026-11-13

### Added

- Formatting of Razor `@<tag> ... </tag>` templates inside `@code` /
  `@functions` blocks when the template boundaries are clear.
- `RF027` diagnostic for `@code` blocks whose template boundaries cannot be
  resolved.

### Fixed

- A line beginning with `}` followed by C# continuation punctuation, such as
  `}.Where(...)`, now closes a brace instead of being treated as unclosed.

## [0.6.0] - 2026-11-04

### Added

- VS Code extension for formatting `.razor` and `.cshtml` files on demand or
  on save.
- Visual Studio external-tool recipe.
- Package icon and SourceLink repository metadata.
- Expanded README covering the full CLI, `.editorconfig`, syntax support,
  diagnostics, troubleshooting, and the API.
- Seeded fuzz tests for well-formed and malformed Razor input.
- `RazorFmt.Benchmarks` console harness and a fixture performance budget.
- CI coverage for the editor helper tests.

### Changed

- The publish workflow also runs from `v*` tags and refuses to publish when the
  tag does not match the project version.
- Portable PDBs are embedded in the tool assemblies; a separate symbols
  package is not published for the CLI.

## [0.5.0] - 2026-11-03

### Added

- `.editorconfig` keys `max_line_length`, `razorfmt_split_tags`,
  `razorfmt_wrap_attributes`, and `razorfmt_split_code`.
- `--no-split-tags`, `--no-wrap-attributes`, and `--no-split-code` overrides.
- Roslyn formatting for `@attribute`, `@implements`, `@inherits`, and
  `@typeparam` payloads.

### Changed

- `--wrap-attributes` also wraps opening tags that have trailing text or child
  markup.

### Rejected

- Formatting plain component attribute values. Quoted values such as
  `Value="a+b"` are string literals, not C#; changing their whitespace would
  change the rendered value.

## [0.4.0] - 2026-11-03

### Added

- `--split-code` to reflow one-line C# methods and statements.
- `--diff` to print unified diffs without writing files.
- Compile-level fixture test using the Razor SDK.

### Changed

- `--write` is atomic: it writes a sibling temporary file, flushes it, then
  replaces the original. Windows uses `File.Replace` with a rename fallback;
  Unix preserves the original file mode.

## [0.3.0] - 2026-11-03

### Added

- `--wrap-attributes` and `--max-line-length` for long tags.

## [0.2.1] - 2026-11-03

### Added

- `--split-tags` also splits inline Razor blocks into header, brace, and
  markup lines.

## [0.2.0] - 2026-11-03

### Added

- `--split-tags` for minified markup.

## [0.1.1] - 2026-11-03

### Added

- `.cshtml` support, including MVC and tag-helper fixtures.
- Release workflow and package metadata.

### Fixed

- Code-block indentation for nested types, collection/object initializers,
  switch expressions, and unbraced bodies.
- Multi-line string content is preserved exactly.
- `@code` blocks containing `@<tag>` templates are preserved rather than
  rewritten as C#.
- Markup scanning for inline Razor blocks, template starts, `<text>`, headers,
  quoted values, and expressions inside attributes.
- Multi-line tags containing `=>` or a quoted `>`, and multi-line implicit
  expressions.
- `@:` lines are treated as literal text.
- Unterminated Razor expressions report `RF026`.

## [0.1.0] - 2026-11-02

### Added

- Initial `.razor` formatter: markup indentation, Roslyn formatting for
  `@code` / `@functions`, pure-C# `@{ ... }` blocks, control-flow headers, and
  single-line `@( ... )` expressions.
- Multiline headers and tags, comments, raw elements, and optional end tags.
- Encoding, BOM, and line-ending preservation.
- Fail-closed diagnostics for unsupported structure.

[Unreleased]: https://github.com/vybraan/razorfmt/compare/v0.7.0...HEAD
[0.7.0]: https://github.com/vybraan/razorfmt/compare/v0.6.0...v0.7.0
[0.6.0]: https://github.com/vybraan/razorfmt/compare/v0.5.0...v0.6.0
[0.5.0]: https://github.com/vybraan/razorfmt/compare/v0.4.0...v0.5.0
[0.4.0]: https://github.com/vybraan/razorfmt/compare/v0.3.0...v0.4.0
[0.3.0]: https://github.com/vybraan/razorfmt/compare/v0.2.1...v0.3.0
[0.2.1]: https://github.com/vybraan/razorfmt/compare/v0.2.0...v0.2.1
[0.2.0]: https://github.com/vybraan/razorfmt/compare/v0.1.1...v0.2.0
[0.1.1]: https://github.com/vybraan/razorfmt/compare/v0.1.0...v0.1.1
[0.1.0]: https://www.nuget.org/packages/RazorFmt.Cli/0.1.0
