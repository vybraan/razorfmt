'use strict';

const vscode = require('vscode');
const { formatText } = require('./formatter');

function options() {
  const config = vscode.workspace.getConfiguration('razorfmt');
  return {
    executable: config.get('executablePath', 'razorfmt'),
    indentSize: config.get('indentSize', 4),
    useTabs: config.get('useTabs', false),
    splitTags: config.get('splitTags', false),
    wrapAttributes: config.get('wrapAttributes', false),
    splitCode: config.get('splitCode', false),
    maxLineLength: config.get('maxLineLength', 120),
  };
}

class RazorFmtProvider {
  async provideDocumentFormattingEdits(document) {
    const text = document.getText();
    try {
      const formatted = await formatText(text, options());
      if (formatted === text) return [];
      const range = new vscode.Range(document.positionAt(0), document.positionAt(text.length));
      return [vscode.TextEdit.replace(range, formatted)];
    } catch (error) {
      vscode.window.showErrorMessage(`RazorFmt: ${error.message}`);
      return [];
    }
  }
}

function activate(context) {
  const provider = new RazorFmtProvider();
  const selector = [
    { pattern: '**/*.razor' },
    { pattern: '**/*.cshtml' },
  ];

  context.subscriptions.push(
    vscode.languages.registerDocumentFormattingEditProvider(selector, provider),
    vscode.commands.registerCommand('razorfmt.formatDocument', () =>
      vscode.commands.executeCommand('editor.action.formatDocument'))
  );
}

function deactivate() {}

module.exports = { activate, deactivate };
