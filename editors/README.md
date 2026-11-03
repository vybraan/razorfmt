# Editor integration

Full CLI documentation is in the [main README](../README.md).

The CLI accepts Razor text on stdin and writes the formatted result to stdout.
That is enough for an editor or an external tool to format without writing a
temporary file.

## VS Code

See [vscode/README.md](vscode/README.md). The extension registers a document
formatting provider for `**/*.razor` and `**/*.cshtml`, and fails closed when
the CLI reports an error.

## Visual Studio

Add an external tool under **Tools → External Tools**:

| Field | Value |
| --- | --- |
| Title | `RazorFmt` |
| Command | `razorfmt` |
| Arguments | `--write "$(ItemPath)"` |
| Initial directory | `$(ItemDir)` |
| Use Output window | checked |

Run `razorfmt --check "$(ItemPath)"` as a read-only pre-check if you want to
review changes first. The CLI reports diagnostics and leaves the file untouched
on failure.

Visual Studio does not automatically refresh the editor after an external tool
writes the file; reopen or reload the file to see the result.
