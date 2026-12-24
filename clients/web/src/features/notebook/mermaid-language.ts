export function isMermaidLanguage(language: string | null | undefined): boolean {
  return (language ?? '').trim().toLowerCase() === 'mermaid';
}
