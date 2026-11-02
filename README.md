# RazorFmt

RazorFmt is an experimental command-line formatter for `.razor` files. It indents markup, and formats the C# in `@code` / `@functions`, pure-C# `@{ ... }` blocks, common Razor control-flow headers, and single-line `@( ... )` expressions with Roslyn.

It supports stdin, individual files, and recursive `--check` / `--write` runs. Files keep their original encoding (UTF-8 with or without a BOM, UTF-16, UTF-32) and line endings, with `.editorconfig` `end_of_line` taking precedence. `.cshtml` is not supported yet. Review changes before using `--write` on a project.
