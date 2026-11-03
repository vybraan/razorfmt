# RazorFmt

RazorFmt is an experimental command-line formatter for `.razor` and `.cshtml` files. It indents markup and formats the C# in `@code` / `@functions`, pure-C# `@{ ... }` blocks, control-flow headers, common directives, and `@( ... )` expressions with Roslyn.

See [CHANGELOG.md](CHANGELOG.md) for release notes.

## Install

```shell
dotnet tool install --global RazorFmt.Cli
```

## Usage

```shell
razorfmt Page.razor          # print the formatted file to stdout
razorfmt --check .           # list files that would change
razorfmt --diff .            # print a unified diff, write nothing
razorfmt --write .           # rewrite files in place
razorfmt --split-tags .      # also put adjacent tags on separate lines
razorfmt --wrap-attributes . # wrap long tags, one attribute per line
razorfmt --split-code .      # reflow one-line C# statements and methods
```

Directories are scanned recursively for `.razor` and `.cshtml` files. A file is only rewritten when formatting succeeds; malformed or unsupported input is reported and left unchanged. Files keep their original encoding and line endings, with `.editorconfig` `end_of_line` taking precedence.

## Configuration

`.editorconfig` supports `max_line_length`, `razorfmt_split_tags`, `razorfmt_wrap_attributes`, and `razorfmt_split_code`. Command-line flags override them; use `--no-split-tags`, `--no-wrap-attributes`, or `--no-split-code` to turn a setting off for one run.

## Editors

VS Code and Visual Studio setup is in [editors/README.md](editors/README.md).

## Known limitations

- Razor template syntax inside `@code` blocks (`@<div> ... </div>`) is preserved as written, not reformatted.
- `--split-tags` handles markup lines and inline Razor blocks; it does not split C# statements inside `@code` blocks.
- Splitting tags can add whitespace between inline elements; the option is off by default.
- `--wrap-attributes` wraps the opening tag and keeps any trailing text or child markup on the last attribute line.
- `--split-code` uses Roslyn's normalized layout and can compact some existing multi-line expressions.
- Attribute continuation lines are normalized to one indent level instead of preserving manual alignment.

## Safety

C# is formatted by Roslyn; RazorFmt only locates the spans. Unsupported structure fails closed instead of being guessed at. Run `--check` first and review changes before `--write`.

## License

MIT
