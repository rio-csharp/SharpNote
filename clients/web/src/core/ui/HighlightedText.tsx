import { Fragment } from 'react';

function escapeRegExp(value: string): string {
  return value.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
}

export interface HighlightedTextProps {
  text: string;
  query: string;
  collapseWhitespace?: boolean;
  markClassName?: string;
}

export function HighlightedText({
  text,
  query,
  collapseWhitespace = false,
  markClassName = 'rounded bg-primary/20 px-0.5 font-medium text-ink',
}: HighlightedTextProps) {
  const term = collapseWhitespace ? query.trim().replace(/\s+/g, ' ') : query.trim();
  if (!term) {
    return <>{text}</>;
  }

  const escaped = escapeRegExp(term);
  const pattern = new RegExp(
    `(${collapseWhitespace ? escaped.replace(/ /g, '\\s+') : escaped})`,
    'gi',
  );
  const parts = text.split(pattern);
  if (parts.length === 1) {
    return <>{text}</>;
  }

  return (
    <>
      {parts.map((part, index) =>
        index % 2 === 1 ? (
          <mark key={index} className={markClassName}>
            {part}
          </mark>
        ) : part ? (
          <Fragment key={index}>{part}</Fragment>
        ) : null,
      )}
    </>
  );
}
