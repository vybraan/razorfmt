# RazorFmt

RazorFmt is an experimental command-line formatter for `.razor` files. It indents markup and formats `@code` and `@functions` blocks with Roslyn.

It supports stdin, individual files, and recursive `--check` / `--write` runs. `.cshtml` is not supported yet. Review changes before using `--write` on a project.
