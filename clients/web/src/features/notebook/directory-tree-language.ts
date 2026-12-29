const DIRECTORY_TREE_LANGUAGES = new Set(['tree', 'filetree', 'directory-tree']);

export function isDirectoryTreeLanguage(language: string | null | undefined): boolean {
  return DIRECTORY_TREE_LANGUAGES.has((language ?? '').trim().toLowerCase());
}
