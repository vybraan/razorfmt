# RazorFmt for VS Code

Formats `.razor` and `.cshtml` files with the RazorFmt CLI.

## Requirements

Install the tool first:

```powershell
dotnet tool install --global RazorFmt.Cli
razorfmt --version
```

## Install the extension from source

```powershell
cd editors/vscode
npm install --global @vscode/vsce
vsce package
code --install-extension razorfmt-vscode-0.1.0.vsix
```

For development, open this folder in VS Code and press `F5`.

## Usage

- Run **RazorFmt: Format Document**, or
- Enable `editor.formatOnSave` for Razor files:

```json
"[razor]": {
  "editor.formatOnSave": true
}
```

## Settings

| Setting | Default | Meaning |
| --- | --- | --- |
| `razorfmt.executablePath` | `razorfmt` | Path to the CLI. |
| `razorfmt.indentSize` | `4` | Spaces per indent level. |
| `razorfmt.useTabs` | `false` | Indent with tabs. |
| `razorfmt.splitTags` | `false` | Put adjacent tags on separate lines. |
| `razorfmt.wrapAttributes` | `false` | Wrap long tags, one attribute per line. |
| `razorfmt.splitCode` | `false` | Reflow one-line C# statements and methods. |
| `razorfmt.maxLineLength` | `120` | Tag wrapping threshold. |

The extension sends the document through the CLI's stdin mode. Stdin does not
read `.editorconfig`, so set indentation in the extension settings.

If formatting fails, the extension shows the CLI diagnostic and returns no
edits, leaving the document unchanged.
