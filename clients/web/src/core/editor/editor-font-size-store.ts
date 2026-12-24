import { create } from 'zustand';

export type EditorFontSize = 'sm' | 'md' | 'lg' | 'xl';

export const EDITOR_FONT_SIZES: readonly EditorFontSize[] = ['sm', 'md', 'lg', 'xl'];

const STORAGE_KEY = 'sharpnote.editorFontSize';

function parseFontSize(value: string | null): EditorFontSize | null {
  if (value === 'sm' || value === 'md' || value === 'lg' || value === 'xl') {
    return value;
  }
  return null;
}

function storedFontSize(): EditorFontSize {
  try {
    return parseFontSize(localStorage.getItem(STORAGE_KEY)) ?? 'md';
  } catch {
    return 'md';
  }
}

function rememberFontSize(size: EditorFontSize): void {
  try {
    localStorage.setItem(STORAGE_KEY, size);
  } catch {
    // Storage can be blocked in restricted browser contexts.
  }
}

export interface EditorFontSizeState {
  fontSize: EditorFontSize;
  setFontSize: (size: EditorFontSize) => void;
}

export const useEditorFontSizeStore = create<EditorFontSizeState>((set) => ({
  fontSize: storedFontSize(),
  setFontSize: (size) => {
    rememberFontSize(size);
    set({ fontSize: size });
  },
}));

if (typeof window !== 'undefined') {
  window.addEventListener('storage', (event: StorageEvent) => {
    if (event.storageArea !== null && event.storageArea !== localStorage) {
      return;
    }
    if (event.key !== STORAGE_KEY && event.key !== null) {
      return;
    }
    useEditorFontSizeStore.setState({ fontSize: storedFontSize() });
  });
}

export function resetEditorFontSizeStoreForTest(): void {
  useEditorFontSizeStore.setState({ fontSize: storedFontSize() });
}
