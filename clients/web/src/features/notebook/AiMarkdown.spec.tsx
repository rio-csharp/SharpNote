import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { AiMarkdown } from './AiMarkdown';

describe('AiMarkdown', () => {
  it('renders headings, emphasis, code, callouts, tables and math', () => {
    render(
      <AiMarkdown
        content={[
          '# Heading',
          '',
          'Hello **bold**, *italic*, `code`, and export_page_native.',
          '',
          '> [!WARNING]',
          '> Watch out!',
          '',
          '| Name | Score |',
          '| :--- | ---: |',
          '| Alice | 100 |',
          '',
          '```ts title="sample.ts"',
          'const n = 42;',
          '```',
          '',
          '$$',
          'a+b',
          '$$',
        ].join('\n')}
      />,
    );

    expect(screen.getByRole('heading', { name: 'Heading' })).toBeInTheDocument();
    expect(screen.getByText('bold').tagName).toBe('STRONG');
    expect(screen.getByText('italic').tagName).toBe('EM');
    expect(screen.getByText('code').tagName).toBe('CODE');
    expect(screen.getByText(/export_page_native/)).toBeInTheDocument();
    expect(screen.queryByText('page')).toBeNull();
    expect(screen.getByText('Watch out!').closest('div[class*="border-l-warning"]')).not.toBeNull();
    expect(screen.getByRole('cell', { name: 'Alice' })).toBeInTheDocument();
    expect(screen.getByText('const n = 42;')).toBeInTheDocument();
    expect(screen.getByText('sample.ts')).toBeInTheDocument();
  });
});
