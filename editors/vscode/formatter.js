'use strict';

const { spawn } = require('child_process');

function buildArgs(options) {
  const args = [];
  if (options.useTabs) args.push('--tabs');
  if (options.indentSize) args.push('--indent-size', String(options.indentSize));
  if (options.splitTags) args.push('--split-tags');
  if (options.wrapAttributes) args.push('--wrap-attributes');
  if (options.splitCode) args.push('--split-code');
  if (options.maxLineLength) args.push('--max-line-length', String(options.maxLineLength));
  return args;
}

function formatText(text, options = {}, executable = 'razorfmt') {
  return new Promise((resolve, reject) => {
    const child = spawn(executable, buildArgs(options), {
      stdio: ['pipe', 'pipe', 'pipe'],
      windowsHide: true,
    });

    let stdout = '';
    let stderr = '';
    let settled = false;
    const finish = (fn, value) => {
      if (settled) return;
      settled = true;
      clearTimeout(timer);
      fn(value);
    };
    const timer = setTimeout(() => {
      child.kill();
      finish(reject, new Error('razorfmt timed out'));
    }, options.timeout ?? 30_000);

    child.stdout.setEncoding('utf8');
    child.stderr.setEncoding('utf8');
    child.stdout.on('data', (chunk) => { stdout += chunk; });
    child.stderr.on('data', (chunk) => { stderr += chunk; });
    child.on('error', (error) => finish(reject, error));
    child.on('close', (code) => {
      if (code === 0) {
        finish(resolve, stdout);
      } else {
        const error = new Error(stderr.trim() || `razorfmt exited with code ${code}`);
        error.exitCode = code;
        error.stderr = stderr;
        finish(reject, error);
      }
    });

    child.stdin.end(text, 'utf8');
  });
}

module.exports = { buildArgs, formatText };
