import { EditorContent, useEditor } from '@tiptap/react';
import StarterKit from '@tiptap/starter-kit';
import { fireEvent, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { clearMermaidSvgCacheForTest } from '../mermaid-cache';
import { CodeBlockExtension } from './custom-nodes';

const mermaidMock = vi.hoisted(() => ({
  initialize: vi.fn(),
  render: vi.fn(),
}));

vi.mock('mermaid', () => ({
  default: mermaidMock,
}));

function TestCodeEditor({
  editable,
  language,
  code,
  caption = null,
}: {
  editable: boolean;
  language: string;
  code: string;
  caption?: string | null;
}) {
  const editor = useEditor({
    editable,
    extensions: [StarterKit.configure({ codeBlock: false }), CodeBlockExtension],
    content: {
      type: 'doc',
      content: [
        {
          type: 'codeBlock',
          attrs: { language, caption },
          content: code ? [{ type: 'text', text: code }] : [],
        },
      ],
    },
  });

  return <EditorContent editor={editor} />;
}

describe('CodeBlockNodeView Mermaid support', () => {
  beforeEach(() => {
    clearMermaidSvgCacheForTest();
    mermaidMock.initialize.mockReset();
    mermaidMock.render.mockReset();
    mermaidMock.render.mockResolvedValue({
      svg: '<svg data-testid="editor-mermaid-svg"><text>Graph</text></svg>',
    });
  });

  it('renders both source and live diagram preview when editable', async () => {
    render(<TestCodeEditor editable language="mermaid" code={'flowchart LR\n  A --> B'} />);

    expect(await screen.findByLabelText('Language')).toHaveValue('mermaid');
    expect(screen.getByText(/A --> B/)).toBeInTheDocument();
    expect(await screen.findByTestId('editor-mermaid-svg')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Source' })).not.toBeInTheDocument();
  });

  it('toggles between diagram and source in read-only mode without re-rendering', async () => {
    const user = userEvent.setup();
    render(<TestCodeEditor editable={false} language="mermaid" code={'flowchart LR\n  A --> B'} />);

    const svg = await screen.findByTestId('editor-mermaid-svg');
    expect(svg.closest('.hidden')).toBeNull();
    expect(mermaidMock.render).toHaveBeenCalledTimes(1);

    await user.click(screen.getByRole('button', { name: 'Source' }));
    expect(svg.closest('.hidden')).not.toBeNull();

    await user.click(screen.getByRole('button', { name: 'Diagram' }));
    expect(svg.closest('.hidden')).toBeNull();
    expect(mermaidMock.render).toHaveBeenCalledTimes(1);
  });

  it('switches a plain code block to mermaid via the language selector', async () => {
    const user = userEvent.setup();
    render(<TestCodeEditor editable language="text" code={'flowchart LR\n  A --> B'} />);

    const select = await screen.findByLabelText('Language');
    expect(mermaidMock.render).not.toHaveBeenCalled();

    await user.selectOptions(select, 'mermaid');
    expect(await screen.findByTestId('editor-mermaid-svg')).toBeInTheDocument();
  });

  it('opens the mermaid lightbox with zoom controls, keyboard/wheel zoom, and cached SVG', async () => {
    const user = userEvent.setup();
    render(<TestCodeEditor editable={false} language="mermaid" code={'flowchart LR\n  A --> B'} />);

    await screen.findByTestId('editor-mermaid-svg');
    expect(mermaidMock.render).toHaveBeenCalledTimes(1);

    await user.click(screen.getByRole('button', { name: 'Expand' }));

    const dialog = screen.getByRole('dialog');
    expect(dialog).toBeInTheDocument();
    expect(mermaidMock.render).toHaveBeenCalledTimes(1);
    expect(screen.getByRole('button', { name: 'Reset zoom' })).toHaveTextContent('100%');

    await user.click(screen.getByRole('button', { name: 'Zoom in' }));
    expect(screen.getByRole('button', { name: 'Reset zoom' })).toHaveTextContent('125%');

    fireEvent.keyDown(dialog, { key: '+', ctrlKey: true });
    expect(screen.getByRole('button', { name: 'Reset zoom' })).toHaveTextContent('125%');

    fireEvent.keyDown(dialog, { key: '-' });
    expect(screen.getByRole('button', { name: 'Reset zoom' })).toHaveTextContent('100%');

    fireEvent.keyDown(dialog, { key: '=' });
    expect(screen.getByRole('button', { name: 'Reset zoom' })).toHaveTextContent('125%');

    fireEvent.keyDown(dialog, { key: '0' });
    expect(screen.getByRole('button', { name: 'Reset zoom' })).toHaveTextContent('100%');

    const stage = dialog.querySelector('.touch-none')!;
    fireEvent.wheel(stage, { deltaY: -100 });
    expect(screen.getByRole('button', { name: 'Reset zoom' })).toHaveTextContent('115%');

    await user.click(screen.getByRole('button', { name: 'Reset zoom' }));
    expect(screen.getByRole('button', { name: 'Reset zoom' })).toHaveTextContent('100%');

    await user.click(screen.getByRole('button', { name: 'Close' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('centers captions for mermaid blocks and code block headers while keeping editable code inputs left-aligned', async () => {
    const first = render(
      <TestCodeEditor
        editable={false}
        language="mermaid"
        code={'flowchart LR\n  A --> B'}
        caption="Flowchart caption"
      />,
    );

    const mermaidCaption = await screen.findByText('Flowchart caption');
    expect(mermaidCaption.parentElement).toHaveClass('text-center');
    first.unmount();

    const second = render(
      <TestCodeEditor
        editable={false}
        language="typescript"
        code={'const x = 1;'}
        caption="Code caption"
      />,
    );

    const codeCaption = await screen.findByText('Code caption');
    expect(codeCaption).toHaveClass('text-center');
    second.unmount();

    const third = render(
      <TestCodeEditor
        editable
        language="mermaid"
        code={'flowchart LR\n  A --> B'}
        caption="Editable mermaid caption"
      />,
    );

    const mermaidInput = await screen.findByDisplayValue('Editable mermaid caption');
    expect(mermaidInput).toHaveClass('text-center');
    third.unmount();

    render(
      <TestCodeEditor
        editable
        language="typescript"
        code={'const x = 1;'}
        caption="Editable code caption"
      />,
    );

    const codeInput = await screen.findByDisplayValue('Editable code caption');
    expect(codeInput).not.toHaveClass('text-center');
  });
});

describe('CodeBlockNodeView Directory tree support', () => {
  const sampleTree = ['project/', '├── src/  # source', '│   └── App.tsx', '└── README.md'].join('\n');

  it('shows only source code when editable', async () => {
    render(<TestCodeEditor editable language="tree" code={sampleTree} />);

    expect(await screen.findByLabelText('Language')).toHaveValue('tree');
    expect(screen.getByText(/├── src\//)).toBeInTheDocument();
    expect(screen.queryByRole('list', { name: 'Directory tree' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Code' })).not.toBeInTheDocument();
  });

  it('renders interactive tree in read-only mode and toggles back to source', async () => {
    const user = userEvent.setup();
    render(<TestCodeEditor editable={false} language="tree" code={sampleTree} />);

    expect(await screen.findByRole('list', { name: 'Directory tree' })).toBeInTheDocument();
    expect(screen.getByText('project/')).toBeInTheDocument();
    expect(screen.getByText('source')).toBeInTheDocument();
    expect(screen.getByText('App.tsx')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: /src\// }));
    expect(screen.queryByText('App.tsx')).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Code' }));
    expect(screen.queryByRole('list', { name: 'Directory tree' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Tree' }));
    expect(screen.getByRole('list', { name: 'Directory tree' })).toBeInTheDocument();
  });
});
