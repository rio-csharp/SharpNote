import { render, screen } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { resetThemeStoreForTest, useThemeStore } from '@core/theme/theme-store';
import { clearMermaidSvgCacheForTest } from './mermaid-cache';
import { isMermaidLanguage } from './mermaid-language';
import { MermaidDiagram } from './MermaidDiagram';

const mermaidMock = vi.hoisted(() => ({
  initialize: vi.fn(),
  render: vi.fn(),
}));

vi.mock('mermaid', () => ({
  default: mermaidMock,
}));

describe('MermaidDiagram', () => {
  beforeEach(() => {
    localStorage.clear();
    document.documentElement.style.colorScheme = '';
    delete document.documentElement.dataset['theme'];
    resetThemeStoreForTest();
    clearMermaidSvgCacheForTest();
    mermaidMock.initialize.mockReset();
    mermaidMock.render.mockReset();
  });

  it('detects mermaid language case-insensitively', () => {
    expect(isMermaidLanguage('mermaid')).toBe(true);
    expect(isMermaidLanguage(' Mermaid ')).toBe(true);
    expect(isMermaidLanguage('typescript')).toBe(false);
    expect(isMermaidLanguage(null)).toBe(false);
  });

  it('shows empty state without invoking mermaid', () => {
    render(<MermaidDiagram code="   " />);
    expect(screen.getByText('Empty Mermaid diagram')).toBeInTheDocument();
    expect(mermaidMock.render).not.toHaveBeenCalled();
  });

  it('renders SVG and tracks dark mode theme', async () => {
    useThemeStore.setState({ isDark: true });
    mermaidMock.render.mockResolvedValue({
      svg: '<svg data-testid="diagram-svg"></svg>',
    });

    render(<MermaidDiagram code="flowchart LR\n  A --> B" />);

    expect(await screen.findByTestId('diagram-svg')).toBeInTheDocument();
    expect(mermaidMock.initialize).toHaveBeenCalledWith(
      expect.objectContaining({
        theme: 'dark',
        securityLevel: 'strict',
        suppressErrorRendering: true,
      }),
    );
    const initConfig = mermaidMock.initialize.mock.calls[0]?.[0] as { fontFamily?: string };
    expect(initConfig.fontFamily).toBeTruthy();
    expect(initConfig.fontFamily).not.toMatch(/^inherit$/i);
  });

  it('shows an error alert when mermaid fails to render', async () => {
    mermaidMock.render.mockRejectedValue(new Error('Syntax error in graph'));

    render(<MermaidDiagram code="invalid mermaid" />);

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Failed to render Mermaid diagram');
    expect(alert).toHaveTextContent('Syntax error in graph');
  });

  it('clears stale SVG after emptying code and avoids flashing old diagram', async () => {
    mermaidMock.render.mockResolvedValueOnce({
      svg: '<svg data-testid="first-svg"></svg>',
    });

    const { rerender } = render(<MermaidDiagram code="flowchart LR\n  A --> B" />);
    expect(await screen.findByTestId('first-svg')).toBeInTheDocument();

    rerender(<MermaidDiagram code="   " />);
    expect(screen.getByText('Empty Mermaid diagram')).toBeInTheDocument();

    let resolveSecond!: (value: { svg: string }) => void;
    mermaidMock.render.mockReturnValueOnce(
      new Promise((resolve) => {
        resolveSecond = resolve;
      }),
    );

    rerender(<MermaidDiagram code="flowchart TD\n  C --> D" />);
    expect(screen.queryByTestId('first-svg')).not.toBeInTheDocument();
    expect(screen.getByText('Rendering diagram…')).toBeInTheDocument();

    resolveSecond({ svg: '<svg data-testid="second-svg"></svg>' });
    expect(await screen.findByTestId('second-svg')).toBeInTheDocument();
  });
});
