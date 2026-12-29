import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { AiMarkdown } from './AiMarkdown';
import { clearMermaidSvgCacheForTest } from './mermaid-cache';

const mermaidMock = vi.hoisted(() => ({
  initialize: vi.fn(),
  render: vi.fn(),
}));

vi.mock('mermaid', () => ({
  default: mermaidMock,
}));

describe('AiMarkdown', () => {
  beforeEach(() => {
    clearMermaidSvgCacheForTest();
    mermaidMock.initialize.mockReset();
    mermaidMock.render.mockReset();
    mermaidMock.render.mockResolvedValue({
      svg: '<svg data-testid="mermaid-svg"><text>Flow</text></svg>',
    });
  });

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
    expect(screen.getByText('Watch out!').closest('div[class*="border-warning"]')).not.toBeNull();
    expect(screen.getByRole('cell', { name: 'Alice' })).toBeInTheDocument();
    expect(screen.getByText('const n = 42;')).toBeInTheDocument();
    expect(screen.getByText('sample.ts')).toBeInTheDocument();
  });

  it('renders mermaid code fences as diagrams and toggles source view', async () => {
    const user = userEvent.setup();
    render(
      <AiMarkdown
        content={['```mermaid title="Build flow"', 'flowchart LR', '  A --> B', '```'].join('\n')}
      />,
    );

    expect(screen.getByText('mermaid')).toBeInTheDocument();
    expect(screen.getByText('Build flow')).toBeInTheDocument();
    expect(await screen.findByTestId('mermaid-svg')).toBeInTheDocument();
    expect(mermaidMock.initialize).toHaveBeenCalledWith(
      expect.objectContaining({
        startOnLoad: false,
        securityLevel: 'strict',
        suppressErrorRendering: true,
      }),
    );

    await user.click(screen.getByRole('button', { name: 'Source' }));
    expect(screen.getByText(/A --> B/)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Diagram' }));
    expect(screen.getByTestId('mermaid-svg')).toBeInTheDocument();
    expect(mermaidMock.render).toHaveBeenCalledTimes(1);

    await user.click(screen.getByRole('button', { name: 'Expand' }));
    expect(screen.getByRole('dialog', { name: 'Build flow' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Close' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('defers mermaid rendering while streaming and renders once complete', async () => {
    const content = ['```mermaid', 'flowchart LR', '  A --> B', '```'].join('\n');
    const { rerender } = render(<AiMarkdown content={content} streaming />);

    expect(screen.getByText(/A --> B/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Source' })).not.toBeInTheDocument();
    expect(mermaidMock.render).not.toHaveBeenCalled();

    rerender(<AiMarkdown content={content} streaming={false} />);
    expect(await screen.findByTestId('mermaid-svg')).toBeInTheDocument();
    expect(mermaidMock.render).toHaveBeenCalledTimes(1);
  });

  it('renders tree code fences as interactive directory trees and defers while streaming', async () => {
    const user = userEvent.setup();
    const content = [
      '```tree title="Project layout"',
      'app/',
      '├── src/  # source',
      '│   └── index.ts',
      '└── package.json',
      '```',
    ].join('\n');

    const { rerender } = render(<AiMarkdown content={content} streaming />);
    expect(screen.queryByRole('list', { name: 'Directory tree' })).not.toBeInTheDocument();
    expect(screen.getByText(/├── src\//)).toBeInTheDocument();

    rerender(<AiMarkdown content={content} streaming={false} />);
    expect(screen.getByText('Project layout')).toBeInTheDocument();
    expect(screen.getByRole('list', { name: 'Directory tree' })).toBeInTheDocument();
    expect(screen.getByText('index.ts')).toBeInTheDocument();
    expect(screen.getByText('source')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Code' }));
    expect(screen.queryByRole('list', { name: 'Directory tree' })).not.toBeInTheDocument();
    expect(screen.getByText(/├── src\//)).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Tree' }));
    expect(screen.getByRole('list', { name: 'Directory tree' })).toBeInTheDocument();
  });
});
