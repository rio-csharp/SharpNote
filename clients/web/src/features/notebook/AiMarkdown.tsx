import 'katex/dist/katex.min.css';
import { createContext, memo, useContext, useState, type ComponentPropsWithoutRef } from 'react';
import ReactMarkdown, { type Components } from 'react-markdown';
import rehypeKatex from 'rehype-katex';
import remarkGfm from 'remark-gfm';
import remarkMath from 'remark-math';
import { useTranslator } from '@core/i18n/translator';
import { CopyCodeButton } from './CopyCodeButton';
import { isDirectoryTreeLanguage } from './directory-tree-language';
import {
  DirectoryTreeActionButtons,
  DirectoryTreeModeSwitch,
  DirectoryTreeView,
} from './DirectoryTreeView';
import { useDirectoryTreeController } from './use-directory-tree-controller';
import { isMermaidLanguage } from './mermaid-language';
import { MermaidDiagram } from './MermaidDiagram';
import { MermaidLightbox } from './MermaidLightbox';

const CALLOUT_STYLES: Record<string, { container: string; label: string }> = {
  NOTE: { container: 'border-info/25 bg-info/8', label: 'text-info' },
  TIP: { container: 'border-success/25 bg-success/8', label: 'text-success' },
  IMPORTANT: { container: 'border-primary/25 bg-primary/8', label: 'text-primary' },
  WARNING: { container: 'border-warning/25 bg-warning/8', label: 'text-warning' },
  CAUTION: { container: 'border-error/25 bg-error/8', label: 'text-error' },
};

const CALLOUT_PATTERN = /^\[!(NOTE|TIP|IMPORTANT|WARNING|CAUTION)\](?:\r?\n|[ \t]+)?/i;

interface MdastNode {
  type?: string;
  value?: string;
  children?: MdastNode[];
  data?: {
    hProperties?: Record<string, unknown>;
    meta?: string;
  };
}

function remarkCallouts() {
  return (tree: MdastNode) => {
    const visit = (node: MdastNode) => {
      if (node.type === 'blockquote' && node.children && node.children.length > 0) {
        const first = node.children[0];
        const firstText = first?.type === 'paragraph' ? first.children?.[0] : undefined;
        if (firstText?.type === 'text' && typeof firstText.value === 'string') {
          const match = CALLOUT_PATTERN.exec(firstText.value);
          if (match) {
            const variant = match[1]!.toUpperCase();
            firstText.value = firstText.value.slice(match[0].length);
            if (!firstText.value && first?.children?.length === 1) {
              node.children.shift();
            }
            node.data ??= {};
            node.data.hProperties = {
              ...node.data.hProperties,
              'data-callout': variant,
            };
          }
        }
      }
      if (node.children) {
        for (const child of node.children) {
          visit(child);
        }
      }
    };
    visit(tree);
  };
}

type BlockquoteProps = ComponentPropsWithoutRef<'blockquote'> & {
  'data-callout'?: string;
};

type CodeProps = ComponentPropsWithoutRef<'code'> & {
  node?: {
    data?: {
      meta?: string | null;
    };
  };
};

const AiMarkdownStreamingContext = createContext(false);

function AiMermaidBlock({ code, title }: { code: string; title?: string }) {
  const t = useTranslator();
  const streaming = useContext(AiMarkdownStreamingContext);
  const [showSource, setShowSource] = useState(false);
  const [lightboxOpen, setLightboxOpen] = useState(false);
  const hasCode = code.trim().length > 0;

  return (
    <div className="overflow-hidden rounded-xl border border-ink/10 bg-ink/5">
      <div className="flex items-center justify-between gap-2 border-b border-ink/10 px-2.5 py-1 text-[10px] text-muted">
        <div className="flex min-w-0 items-center gap-2">
          <span className="font-mono">mermaid</span>
          {title && <span className="truncate">{title}</span>}
        </div>
        {!streaming && (
          <div className="flex shrink-0 items-center gap-1">
            {hasCode && (
              <button
                type="button"
                onClick={() => setLightboxOpen(true)}
                className="cursor-pointer rounded px-1.5 py-0.5 text-[10px] text-muted transition-colors hover:bg-ink/8 hover:text-ink"
              >
                {t('editor.mermaidExpand')}
              </button>
            )}
            <button
              type="button"
              onClick={() => setShowSource((prev) => !prev)}
              className="cursor-pointer rounded px-1.5 py-0.5 text-[10px] text-muted transition-colors hover:bg-ink/8 hover:text-ink"
            >
              {showSource ? t('editor.mermaidViewDiagram') : t('editor.mermaidViewCode')}
            </button>
          </div>
        )}
      </div>
      {streaming ? (
        <pre className="overflow-x-auto p-2.5 font-mono text-[11px] leading-relaxed">
          <code>{code}</code>
        </pre>
      ) : (
        <>
          <pre
            className={`overflow-x-auto p-2.5 font-mono text-[11px] leading-relaxed ${showSource ? '' : 'hidden'}`}
          >
            <code>{code}</code>
          </pre>
          <div className={showSource ? 'hidden' : undefined}>
            <MermaidDiagram code={code} />
          </div>
        </>
      )}
      {lightboxOpen && hasCode && (
        <MermaidLightbox code={code} title={title} onClose={() => setLightboxOpen(false)} />
      )}
    </div>
  );
}

function AiCodeBlock({
  code,
  language,
  title,
}: {
  code: string;
  language: string;
  title?: string;
}) {
  const streaming = useContext(AiMarkdownStreamingContext);
  return (
    <div className="overflow-hidden rounded-xl border border-ink/10 bg-ink/5">
      <div className="flex items-center justify-between gap-2 border-b border-ink/10 px-2.5 py-1 text-[10px] text-muted">
        <div className="flex min-w-0 items-center gap-2">
          <span className="font-mono">{language || 'text'}</span>
          {title && <span className="truncate">{title}</span>}
        </div>
        {!streaming && <CopyCodeButton code={code} compact />}
      </div>
      <pre className="overflow-x-auto p-2.5 font-mono text-[11px] leading-relaxed">
        <code>{code}</code>
      </pre>
    </div>
  );
}

function AiDirectoryTreeBlock({ code, title }: { code: string; title?: string }) {
  const t = useTranslator();
  const streaming = useContext(AiMarkdownStreamingContext);
  const treeController = useDirectoryTreeController(code, !streaming);
  const hasRenderedTree = !streaming && treeController.parsed !== null;

  return (
    <div className="overflow-hidden rounded-xl border border-ink/10 bg-ink/5">
      <div className="flex items-center justify-between gap-2 border-b border-ink/10 px-2.5 py-1 text-[10px] text-muted">
        <div className="flex min-w-0 items-center gap-2">
          <span className="font-mono">{hasRenderedTree ? t('editor.treeTitle') : 'tree'}</span>
          {title && <span className="truncate">{title}</span>}
        </div>
        {!streaming && (
          <div className="flex shrink-0 items-center gap-1.5">
            {hasRenderedTree && <DirectoryTreeActionButtons controller={treeController} compact />}
            <CopyCodeButton code={code} compact />
            {hasRenderedTree && <DirectoryTreeModeSwitch controller={treeController} compact />}
          </div>
        )}
      </div>
      {hasRenderedTree && !treeController.showSource ? (
        <DirectoryTreeView controller={treeController} compact />
      ) : (
        <pre className="overflow-x-auto p-2.5 font-mono text-[11px] leading-relaxed">
          <code>{code}</code>
        </pre>
      )}
    </div>
  );
}

const MARKDOWN_COMPONENTS: Components = {
  h1: ({ children }) => <h1 className="text-base font-semibold text-ink">{children}</h1>,
  h2: ({ children }) => <h2 className="text-sm font-semibold text-ink">{children}</h2>,
  h3: ({ children }) => <h3 className="text-[13px] font-semibold text-ink">{children}</h3>,
  h4: ({ children }) => <h4 className="text-xs font-semibold text-ink">{children}</h4>,
  h5: ({ children }) => <h5 className="text-xs font-medium text-muted">{children}</h5>,
  h6: ({ children }) => (
    <h6 className="text-[11px] font-medium tracking-wide text-muted uppercase">{children}</h6>
  ),
  p: ({ children }) => <p>{children}</p>,
  a: ({ href, children, title }) => {
    const isHash = href?.startsWith('#');
    return (
      <a
        href={href}
        title={title}
        target={isHash ? undefined : '_blank'}
        rel={isHash ? undefined : 'noreferrer'}
        className="text-primary underline underline-offset-2"
      >
        {children}
      </a>
    );
  },
  img: ({ src, alt, title }) => (
    <img src={src} alt={alt ?? ''} title={title} className="max-w-full rounded-lg" />
  ),
  hr: () => <hr className="my-1 border-ink/10" />,
  ul: ({ children }) => <ul className="list-disc space-y-1 pl-5">{children}</ul>,
  ol: ({ children }) => <ol className="list-decimal space-y-1 pl-5">{children}</ol>,
  li: ({ children, className }) => (
    <li className={className?.includes('task-list-item') ? 'list-none' : undefined}>{children}</li>
  ),
  input: ({ type, checked, ...rest }) =>
    type === 'checkbox' ? (
      <input
        type="checkbox"
        checked={Boolean(checked)}
        readOnly
        className="mr-1.5 h-3 w-3 align-middle accent-primary"
      />
    ) : (
      <input type={type} {...rest} />
    ),
  blockquote: ({ children, 'data-callout': callout }: BlockquoteProps) => {
    if (callout) {
      const style = (CALLOUT_STYLES[callout] ?? CALLOUT_STYLES['NOTE'])!;
      return (
        <div className={`rounded-xl border px-3 py-2 ${style.container}`}>
          <div className={`mb-1 text-[10px] font-semibold tracking-wide uppercase ${style.label}`}>
            {callout}
          </div>
          <div className="flex flex-col gap-1.5">{children}</div>
        </div>
      );
    }
    return (
      <blockquote className="border-l-2 border-primary/40 pl-2.5 text-muted">
        <div className="flex flex-col gap-1.5">{children}</div>
      </blockquote>
    );
  },
  pre: ({ children }) => <>{children}</>,
  code: ({ className, children, node }: CodeProps) => {
    const match = /language-([^\s]+)/.exec(className ?? '');
    const meta = node?.data?.meta ?? '';
    const titleMatch = /title="([^"]*)"/.exec(meta);
    const text =
      typeof children === 'string'
        ? children
        : Array.isArray(children)
          ? children.filter((part): part is string => typeof part === 'string').join('')
          : '';
    const isBlock = match !== null || titleMatch !== null || text.includes('\n');

    if (!isBlock) {
      return (
        <code className="rounded bg-ink/8 px-1 py-0.5 font-mono text-[0.85em]">{children}</code>
      );
    }

    const language = match?.[1] ?? '';
    const codeText = text.replace(/\n$/, '');

    if (isMermaidLanguage(language)) {
      return <AiMermaidBlock code={codeText} title={titleMatch?.[1]} />;
    }

    if (isDirectoryTreeLanguage(language)) {
      return <AiDirectoryTreeBlock code={codeText} title={titleMatch?.[1]} />;
    }

    return <AiCodeBlock code={codeText} language={language} title={titleMatch?.[1]} />;
  },
  table: ({ children }) => (
    <div className="overflow-x-auto">
      <table className="w-full border-collapse text-left text-xs">{children}</table>
    </div>
  ),
  th: ({ children, style }) => (
    <th style={style} className="border border-ink/10 px-2 py-1 font-medium text-ink">
      {children}
    </th>
  ),
  td: ({ children, style }) => (
    <td style={style} className="border border-ink/10 px-2 py-1 align-top text-ink">
      {children}
    </td>
  ),
};

const REMARK_PLUGINS = [remarkGfm, remarkMath, remarkCallouts];
const REHYPE_PLUGINS = [rehypeKatex];

export const AiMarkdown = memo(function AiMarkdown({
  content,
  streaming = false,
}: {
  content: string;
  streaming?: boolean;
}) {
  if (!content.trim()) return null;
  return (
    <AiMarkdownStreamingContext.Provider value={streaming}>
      <div className="flex flex-col gap-2 text-xs leading-relaxed break-words text-ink">
        <ReactMarkdown
          remarkPlugins={REMARK_PLUGINS}
          rehypePlugins={REHYPE_PLUGINS}
          components={MARKDOWN_COMPONENTS}
        >
          {content}
        </ReactMarkdown>
      </div>
    </AiMarkdownStreamingContext.Provider>
  );
});
