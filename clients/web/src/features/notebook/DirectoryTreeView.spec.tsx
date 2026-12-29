import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { DirectoryTreeHeaderControls, DirectoryTreeView } from './DirectoryTreeView';
import { useDirectoryTreeController } from './use-directory-tree-controller';

const SAMPLE_TREE = [
  'hacker-stories/',
  '├── node_modules/',
  '├── public/',
  '│   └── vite.svg',
  '├── src/  # source files',
  '│   ├── App.jsx  // root component',
  '│   └── main.jsx',
  '└── package.json',
].join('\n');

function Harness({ code }: { code: string }) {
  const controller = useDirectoryTreeController(code, true);
  return (
    <div>
      <DirectoryTreeHeaderControls controller={controller} />
      {controller.showSource ? (
        <pre>{code}</pre>
      ) : (
        <DirectoryTreeView controller={controller} />
      )}
    </div>
  );
}

describe('DirectoryTreeView', () => {
  it('renders folders, files, inline comments, and toggles folder collapse', async () => {
    const user = userEvent.setup();
    render(<Harness code={SAMPLE_TREE} />);

    expect(screen.getByText('hacker-stories/')).toBeInTheDocument();
    expect(screen.getByText('node_modules/')).toBeInTheDocument();
    expect(screen.getByText('vite.svg')).toBeInTheDocument();
    expect(screen.getByText('source files')).toBeInTheDocument();
    expect(screen.getByText('root component')).toBeInTheDocument();

    await user.click(screen.getByText('src/'));
    expect(screen.queryByText('App.jsx')).not.toBeInTheDocument();

    await user.click(screen.getByText('src/'));
    expect(screen.getByText('App.jsx')).toBeInTheDocument();
  });

  it('supports collapse all / expand all, filtering, and toggling code view', async () => {
    const user = userEvent.setup();
    render(<Harness code={SAMPLE_TREE} />);

    await user.click(screen.getByRole('button', { name: 'Collapse all' }));
    expect(screen.queryByText('vite.svg')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Expand all' })).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Expand all' }));
    expect(screen.getByText('vite.svg')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Filter files' }));
    const searchInput = screen.getByPlaceholderText('Filter files and folders…');
    await user.type(searchInput, 'vite');
    expect(screen.getByText('public/')).toBeInTheDocument();
    expect(screen.queryByText('package.json')).not.toBeInTheDocument();

    await user.clear(searchInput);
    await user.type(searchInput, 'nonexistent');
    expect(screen.getByText('No matching files or folders.')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Clear filter' }));
    await user.click(screen.getByRole('button', { name: 'Code' }));
    expect(screen.getByText(/├── node_modules\//)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Tree' }));
    expect(screen.getByRole('list', { name: 'Directory tree' })).toBeInTheDocument();
  });

  it('copies the clean full path when clicking Copy path', async () => {
    const user = userEvent.setup();
    const writeText = vi.fn().mockResolvedValue(undefined);
    Object.defineProperty(navigator, 'clipboard', {
      value: { writeText },
      configurable: true,
    });

    render(<Harness code={SAMPLE_TREE} />);

    const copyButtons = screen.getAllByRole('button', { name: 'Copy path' });
    // Index 5 corresponds to App.jsx (hacker-stories, node_modules, public, vite.svg, src, App.jsx)
    await user.click(copyButtons[5]!);
    expect(writeText).toHaveBeenCalledWith('hacker-stories/src/App.jsx');
  });

  it('preserves folder collapse state by path when tree text changes', async () => {
    const user = userEvent.setup();
    const { rerender } = render(<Harness code={SAMPLE_TREE} />);

    await user.click(screen.getByText('src/'));
    expect(screen.queryByText('App.jsx')).not.toBeInTheDocument();

    const updatedTree = [
      'hacker-stories/',
      '├── docs/',
      '│   └── guide.md',
      '├── node_modules/',
      '├── public/',
      '│   └── vite.svg',
      '├── src/  # source files',
      '│   ├── App.jsx  // root component',
      '│   └── main.jsx',
      '└── package.json',
    ].join('\n');

    rerender(<Harness code={updatedTree} />);

    expect(screen.getByText('guide.md')).toBeInTheDocument();
    expect(screen.queryByText('App.jsx')).not.toBeInTheDocument();
  });
});
