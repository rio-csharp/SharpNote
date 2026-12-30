import { HighlightedText } from '@core/ui/HighlightedText';
import type { SearchNoteHit } from './search-api';

export { HighlightedText };

export function SearchHitIcon({ hit }: { hit: SearchNoteHit }) {
  if (hit.blockId) {
    return (
      <svg
        className="h-4 w-4 shrink-0 text-primary/75"
        viewBox="0 0 24 24"
        fill="none"
        stroke="currentColor"
        strokeWidth={1.7}
        strokeLinecap="round"
        strokeLinejoin="round"
        aria-hidden="true"
      >
        <path d="M4 6h16M4 12h12M4 18h8" />
      </svg>
    );
  }

  return (
    <svg
      className="h-4 w-4 shrink-0 text-muted"
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth={1.7}
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden="true"
    >
      <path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8Z" />
      <path d="M14 2v6h6" />
    </svg>
  );
}
