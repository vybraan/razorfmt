# RazorFmt

RazorFmt is an experimental command-line formatter for `.razor` and `.cshtml` files. It indents markup and formats the C# in `@code` / `@functions`, pure-C# `@{ ... }` blocks, control-flow headers, and `@( ... )` expressions with Roslyn.

## Install

```shell
dotnet tool install --global RazorFmt.Cli
```

## Usage

```shell
razorfmt Page.razor          # print the formatted file to stdout
razorfmt --check .           # list files that would change
razorfmt --write .           # rewrite files in place
razorfmt --split-tags .      # also put adjacent tags on separate lines
```

Directories are scanned recursively for `.razor` and `.cshtml` files. A file is only rewritten when formatting succeeds; malformed or unsupported input is reported and left unchanged. Files keep their original encoding and line endings, with `.editorconfig` `end_of_line` taking precedence.

## Known limitations

- Razor template syntax inside `@code` blocks (`@<div> ... </div>`) is preserved as written, not reformatted.
- `--split-tags` only splits lines that start with markup. Lines starting with an inline Razor control-flow header are left intact.
- Splitting tags can add whitespace between inline elements; the option is off by default.
- Attribute continuation lines are normalized to one indent level instead of preserving manual alignment.

## Safety

C# is formatted by Roslyn; RazorFmt only locates the spans. Unsupported structure fails closed instead of being guessed at. Run `--check` first and review changes before `--write`.

## License

MIT
