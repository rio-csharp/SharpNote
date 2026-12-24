import { EditorContent, useEditor } from '@tiptap/react';
import StarterKit from '@tiptap/starter-kit';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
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
}: {
  editable: boolean;
  language: string;
  code: string;
}) {
  const editor = useEditor({
    editable,
    extensions: [StarterKit.configure({ codeBlock: false }), CodeBlockExtension],
    content: {
      type: 'doc',
      content: [
        {
          type: 'codeBlock',
          attrs: { language, caption: null },
          content: code ? [{ type: 'text', text: code }] : [],
        },
      ],
    },
  });

  return <EditorContent editor={editor} />;
}

describe('CodeBlockNodeView Mermaid support', () => {
  beforeEach(() => {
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
});
