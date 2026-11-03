'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const { buildArgs } = require('../formatter');

test('buildArgs omits disabled options', () => {
  assert.deepEqual(buildArgs({ indentSize: 4, maxLineLength: 120 }), [
    '--indent-size', '4',
    '--max-line-length', '120',
  ]);
});

test('buildArgs emits enabled options', () => {
  assert.deepEqual(buildArgs({
    useTabs: true,
    indentSize: 2,
    splitTags: true,
    wrapAttributes: true,
    splitCode: true,
    maxLineLength: 80,
  }), [
    '--tabs',
    '--indent-size', '2',
    '--split-tags',
    '--wrap-attributes',
    '--split-code',
    '--max-line-length', '80',
  ]);
});
