import { describe, expect, it } from 'vitest';
import { isDirectoryTreeLanguage } from './directory-tree-language';
import { parseDirectoryTree } from './directory-tree-parser';

describe('isDirectoryTreeLanguage', () => {
  it('matches tree and supported aliases case-insensitively', () => {
    expect(isDirectoryTreeLanguage('tree')).toBe(true);
    expect(isDirectoryTreeLanguage('TREE')).toBe(true);
    expect(isDirectoryTreeLanguage(' filetree ')).toBe(true);
    expect(isDirectoryTreeLanguage('directory-tree')).toBe(true);
    expect(isDirectoryTreeLanguage('text')).toBe(false);
    expect(isDirectoryTreeLanguage('mermaid')).toBe(false);
    expect(isDirectoryTreeLanguage(null)).toBe(false);
  });
});

describe('parseDirectoryTree', () => {
  it('parses standard unicode tree output with nested folders, empty folders, and full paths', () => {
    const input = [
      'hacker-stories/',
      '├── node_modules/',
      '├── public/',
      '│   └── vite.svg',
      '├── src/',
      '│   ├── assets/',
      '│   │   └── react.svg',
      '│   ├── App.css',
      '│   └── main.jsx',
      '└── vite.config.js',
    ].join('\n');

    const parsed = parseDirectoryTree(input);
    expect(parsed).not.toBeNull();
    expect(parsed!.totalCount).toBe(10);
    expect(parsed!.roots).toHaveLength(1);

    const root = parsed!.roots[0]!;
    expect(root.name).toBe('hacker-stories');
    expect(root.displayName).toBe('hacker-stories/');
    expect(root.path).toBe('hacker-stories/');
    expect(root.isDirectory).toBe(true);
    expect(root.children.map((c) => c.name)).toEqual([
      'node_modules',
      'public',
      'src',
      'vite.config.js',
    ]);

    const nodeModules = root.children[0]!;
    expect(nodeModules.isDirectory).toBe(true);
    expect(nodeModules.children).toHaveLength(0);
    expect(nodeModules.path).toBe('hacker-stories/node_modules/');

    const viteSvg = root.children[1]!.children[0]!;
    expect(viteSvg.isDirectory).toBe(false);
    expect(viteSvg.path).toBe('hacker-stories/public/vite.svg');

    const reactSvg = root.children[2]!.children[0]!.children[0]!;
    expect(reactSvg.path).toBe('hacker-stories/src/assets/react.svg');

    expect(parsed!.folderPaths).toEqual([
      'hacker-stories/',
      'hacker-stories/public/',
      'hacker-stories/src/',
      'hacker-stories/src/assets/',
    ]);
  });

  it('splits trailing # and // comments without affecting filenames or copied paths', () => {
    const input = [
      'app/',
      '├── src/  # source directory',
      '│   ├── index.ts // entry point',
      '│   └── file#1.ts',
      '└── README.md   # documentation',
    ].join('\n');

    const parsed = parseDirectoryTree(input);
    expect(parsed).not.toBeNull();

    const [src, readme] = parsed!.roots[0]!.children;
    expect(src!.displayName).toBe('src/');
    expect(src!.comment).toBe('source directory');
    expect(src!.path).toBe('app/src/');

    const [indexTs, hashFile] = src!.children;
    expect(indexTs!.displayName).toBe('index.ts');
    expect(indexTs!.comment).toBe('entry point');
    expect(indexTs!.path).toBe('app/src/index.ts');

    expect(hashFile!.displayName).toBe('file#1.ts');
    expect(hashFile!.comment).toBeUndefined();
    expect(hashFile!.path).toBe('app/src/file#1.ts');

    expect(readme!.displayName).toBe('README.md');
    expect(readme!.comment).toBe('documentation');
  });

  it('supports ASCII tree connectors, spacer lines, and dot root', () => {
    const input = [
      '.',
      '|-- server',
      '|   `-- Program.cs',
      '|',
      '+-- package.json',
    ].join('\n');

    const parsed = parseDirectoryTree(input);
    expect(parsed).not.toBeNull();
    const root = parsed!.roots[0]!;
    expect(root.name).toBe('.');
    expect(root.path).toBe('.');
    expect(root.children[0]!.isDirectory).toBe(true);
    expect(root.children[0]!.displayName).toBe('server/');
    expect(root.children[0]!.path).toBe('server/');
    expect(root.children[0]!.children[0]!.path).toBe('server/Program.cs');
    expect(root.children[1]!.path).toBe('package.json');
  });

  it('supports rootless trees and pure-indentation trees', () => {
    const rootless = parseDirectoryTree(['├── src/', '│   └── app.ts', '└── package.json'].join('\n'));
    expect(rootless?.roots.map((r) => r.path)).toEqual(['src/', 'package.json']);
    expect(rootless?.roots[0]!.children[0]!.path).toBe('src/app.ts');

    const indented = parseDirectoryTree(['  project/', '    src/', '      main.ts', '    README.md'].join('\n'));
    expect(indented?.roots).toHaveLength(1);
    expect(indented?.roots[0]!.children[0]!.children[0]!.path).toBe('project/src/main.ts');
  });

  it('returns null for empty input', () => {
    expect(parseDirectoryTree('')).toBeNull();
    expect(parseDirectoryTree('   \n│\n  ')).toBeNull();
  });
});
