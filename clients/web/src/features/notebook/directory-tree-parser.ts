export interface DirectoryTreeNode {
  id: string;
  name: string;
  displayName: string;
  path: string;
  isDirectory: boolean;
  comment?: string;
  children: DirectoryTreeNode[];
}

export interface ParsedDirectoryTree {
  roots: DirectoryTreeNode[];
  folderPaths: string[];
  totalCount: number;
}

const BRANCH_LINE_PATTERN = /^([\s│|¦]*?)(?:[├└╠╚][─━═]*|[|+`]-+)\s+(.+)$/;
const SPACER_LINE_PATTERN = /^[\s│|¦]+$/;
const INLINE_COMMENT_PATTERN = /\s+(?:#|\/\/)\s*(.+)$/;

function expandTabs(line: string): string {
  return line.replace(/\t/g, '    ');
}

function splitNameAndComment(rawLabel: string): { label: string; comment?: string } {
  const match = INLINE_COMMENT_PATTERN.exec(rawLabel);
  if (!match) {
    return { label: rawLabel.trim() };
  }
  const label = rawLabel.slice(0, match.index).trim();
  const comment = match[1]?.trim();
  if (!label) {
    return { label: rawLabel.trim() };
  }
  return comment ? { label, comment } : { label };
}

function normalizeNodeNames(label: string): {
  name: string;
  displayName: string;
  explicitDirectory: boolean;
} {
  if (label === '.' || label === './') {
    return { name: '.', displayName: label, explicitDirectory: true };
  }
  const explicitDirectory = label.endsWith('/') || label.endsWith('\\');
  const trimmed = explicitDirectory ? label.replace(/[/\\]+$/, '') : label;
  const name = trimmed || label;
  return {
    name,
    displayName: explicitDirectory ? `${name}/` : name,
    explicitDirectory,
  };
}

function computeCommonLeadingSpaces(lines: string[]): number {
  let minIndent = Number.POSITIVE_INFINITY;
  for (const line of lines) {
    if (!line.trim() || SPACER_LINE_PATTERN.test(line)) {
      continue;
    }
    const leadingSpaces = /^ */.exec(line)?.[0].length ?? 0;
    if (leadingSpaces < minIndent) {
      minIndent = leadingSpaces;
    }
  }
  return Number.isFinite(minIndent) ? minIndent : 0;
}

export function parseDirectoryTree(code: string): ParsedDirectoryTree | null {
  const rawLines = code.replace(/\r\n?/g, '\n').split('\n').map(expandTabs);
  const commonIndent = computeCommonLeadingSpaces(rawLines);

  interface StackEntry {
    level: number;
    node: DirectoryTreeNode;
  }

  const roots: DirectoryTreeNode[] = [];
  const stack: StackEntry[] = [];
  let nextId = 0;

  for (const rawLine of rawLines) {
    const line = commonIndent > 0 ? rawLine.slice(commonIndent) : rawLine;
    if (!line.trim() || SPACER_LINE_PATTERN.test(line)) {
      continue;
    }

    let level: number;
    let content: string;

    const branchMatch = BRANCH_LINE_PATTERN.exec(line);
    if (branchMatch) {
      const prefix = branchMatch[1] ?? '';
      level = prefix.length + 1;
      content = branchMatch[2] ?? '';
    } else {
      const leadingSpaces = /^ */.exec(line)?.[0].length ?? 0;
      level = leadingSpaces;
      content = line.trim();
    }

    const { label, comment } = splitNameAndComment(content);
    if (!label) {
      continue;
    }

    const { name, displayName, explicitDirectory } = normalizeNodeNames(label);

    while (stack.length > 0 && stack[stack.length - 1]!.level >= level) {
      stack.pop();
    }

    const parent = stack.length > 0 ? stack[stack.length - 1]!.node : null;
    const node: DirectoryTreeNode = {
      id: `dt-${nextId++}`,
      name,
      displayName,
      path: '',
      isDirectory: explicitDirectory,
      ...(comment ? { comment } : {}),
      children: [],
    };

    if (parent) {
      parent.children.push(node);
      if (!parent.isDirectory) {
        parent.isDirectory = true;
        if (parent.displayName !== '.' && !parent.displayName.endsWith('/')) {
          parent.displayName = `${parent.name}/`;
        }
      }
    } else {
      roots.push(node);
    }

    stack.push({ level, node });
  }

  if (roots.length === 0) {
    return null;
  }

  const folderPathSet = new Set<string>();
  let totalCount = 0;

  function finalize(nodes: DirectoryTreeNode[], parentPath: string): void {
    for (const node of nodes) {
      totalCount += 1;
      if (node.name === '.') {
        node.path = parentPath || '.';
      } else {
        const basePath = parentPath && parentPath !== '.' ? `${parentPath}/${node.name}` : node.name;
        node.path = node.isDirectory ? `${basePath}/` : basePath;
      }

      if (node.children.length > 0) {
        folderPathSet.add(node.path);
        const childParentPath = node.name === '.' ? parentPath : node.path.replace(/\/$/, '');
        finalize(node.children, childParentPath);
      }
    }
  }

  finalize(roots, '');

  return { roots, folderPaths: Array.from(folderPathSet), totalCount };
}
