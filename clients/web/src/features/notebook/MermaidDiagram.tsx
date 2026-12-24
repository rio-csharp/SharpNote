import type { Mermaid } from 'mermaid';
import { useEffect, useId, useRef, useState } from 'react';
import { useTranslator } from '@core/i18n/translator';
import { useThemeStore } from '@core/theme/theme-store';

let mermaidPromise: Promise<Mermaid> | null = null;
let renderQueue: Promise<void> = Promise.resolve();
let renderCounter = 0;

function loadMermaid(): Promise<Mermaid> {
  mermaidPromise ??= import('mermaid')
    .then((mod) => mod.default)
    .catch((error: unknown) => {
      mermaidPromise = null;
      throw error;
    });
  return mermaidPromise;
}

function resolveMermaidFontFamily(): string {
  if (typeof window === 'undefined' || !document.body) {
    return 'sans-serif';
  }
  const computed = window.getComputedStyle(document.body).fontFamily.trim();
  if (!computed || computed === 'inherit' || computed === 'initial' || computed === 'unset') {
    return 'sans-serif';
  }
  return computed;
}

function enqueueMermaidRender(code: string, isDark: boolean, baseId: string): Promise<string> {
  const safeBase = baseId.replace(/[^a-zA-Z0-9_-]/g, '');
  const id = `sn-mermaid-${safeBase}-${++renderCounter}`;

  const task = renderQueue.then(async () => {
    const mermaid = await loadMermaid();
    mermaid.initialize({
      startOnLoad: false,
      securityLevel: 'strict',
      suppressErrorRendering: true,
      theme: isDark ? 'dark' : 'default',
      fontFamily: resolveMermaidFontFamily(),
    });

    try {
      const { svg } = await mermaid.render(id, code);
      return svg;
    } finally {
      document.getElementById(`d${id}`)?.remove();
      document.getElementById(id)?.remove();
    }
  });

  renderQueue = task.then(
    () => undefined,
    () => undefined,
  );

  return task;
}

interface RenderState {
  key: string | null;
  svg: string | null;
  error: string | null;
}

export interface MermaidDiagramProps {
  code: string;
  debounceMs?: number;
  className?: string;
}

export function MermaidDiagram({ code, debounceMs = 200, className }: MermaidDiagramProps) {
  const t = useTranslator();
  const isDark = useThemeStore((state) => state.isDark);
  const reactId = useId();
  const trimmed = code.trim();
  const renderKey = trimmed ? `${isDark ? 'dark' : 'light'}:${trimmed}` : null;
  const lastRenderedCodeRef = useRef<string | null>(null);
  const [state, setState] = useState<RenderState>({
    key: null,
    svg: null,
    error: null,
  });

  if (!trimmed && state.key !== null) {
    setState({ key: null, svg: null, error: null });
  }

  useEffect(() => {
    if (!trimmed || !renderKey) {
      lastRenderedCodeRef.current = null;
      return;
    }

    let cancelled = false;
    const isCodeEdit =
      lastRenderedCodeRef.current !== null && lastRenderedCodeRef.current !== trimmed;
    const delay = isCodeEdit ? debounceMs : 0;

    const timer = window.setTimeout(() => {
      void enqueueMermaidRender(trimmed, isDark, reactId).then(
        (svg) => {
          if (cancelled) return;
          lastRenderedCodeRef.current = trimmed;
          setState({ key: renderKey, svg, error: null });
        },
        (error: unknown) => {
          if (cancelled) return;
          lastRenderedCodeRef.current = trimmed;
          const message = error instanceof Error ? error.message : String(error);
          setState({ key: renderKey, svg: null, error: message });
        },
      );
    }, delay);

    return () => {
      cancelled = true;
      window.clearTimeout(timer);
    };
  }, [trimmed, renderKey, isDark, reactId, debounceMs]);

  if (!trimmed) {
    return (
      <div className={`sn-mermaid px-3 py-4 text-center text-xs text-muted ${className ?? ''}`}>
        {t('editor.mermaidEmpty')}
      </div>
    );
  }

  if (state.error) {
    return (
      <div
        role="alert"
        className={`sn-mermaid flex flex-col gap-1 rounded-xl bg-error-soft px-3 py-2 text-xs text-on-error-soft ${className ?? ''}`}
      >
        <span className="font-medium">{t('editor.mermaidRenderError')}</span>
        <span className="font-mono text-[0.7rem] break-all opacity-85">{state.error}</span>
      </div>
    );
  }

  if (!state.svg) {
    return (
      <div className={`sn-mermaid px-3 py-4 text-center text-xs text-muted ${className ?? ''}`}>
        {t('editor.mermaidLoading')}
      </div>
    );
  }

  return (
    <div
      className={`sn-mermaid overflow-x-auto px-3 py-3 [&_svg]:mx-auto [&_svg]:block [&_svg]:h-auto [&_svg]:max-w-full ${className ?? ''}`}
      dangerouslySetInnerHTML={{ __html: state.svg }}
    />
  );
}
