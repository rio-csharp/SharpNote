import katex from 'katex';
import 'katex/dist/katex.min.css';

export function renderKatexSafe(expression: string, displayMode: boolean): string | null {
  try {
    return katex.renderToString(expression, {
      displayMode,
      throwOnError: false,
      strict: false,
    });
  } catch {
    return null;
  }
}
