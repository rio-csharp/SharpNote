import { useCallback, useState } from 'react';

const WIDTH_STORAGE_KEY = 'sharpnote.pageWidth';
const SIDEBAR_WIDTH_STORAGE_KEY = 'sharpnote.sidebarWidth';
const RIGHT_PANEL_WIDTH_STORAGE_KEY = 'sharpnote.rightPanelWidth';

export const DEFAULT_SIDEBAR_WIDTH = 256;
export const DEFAULT_RIGHT_PANEL_WIDTH = 288;
export const MIN_SIDEBAR_WIDTH = 200;
export const MAX_SIDEBAR_WIDTH = 480;
export const MIN_RIGHT_PANEL_WIDTH = 240;
export const MAX_RIGHT_PANEL_WIDTH = 560;

function readStoredFullWidth(): boolean {
  try {
    return localStorage.getItem(WIDTH_STORAGE_KEY) === 'full';
  } catch {
    return false;
  }
}

function rememberFullWidth(fullWidth: boolean): void {
  try {
    localStorage.setItem(WIDTH_STORAGE_KEY, fullWidth ? 'full' : 'container');
  } catch {
    return;
  }
}

function readStoredWidth(key: string, fallback: number, min: number, max: number): number {
  try {
    const raw = localStorage.getItem(key);
    if (!raw) return fallback;
    const value = Number(raw);
    if (!Number.isFinite(value)) return fallback;
    return Math.min(max, Math.max(min, Math.round(value)));
  } catch {
    return fallback;
  }
}

function rememberWidth(key: string, value: number): void {
  try {
    localStorage.setItem(key, String(value));
  } catch {
    return;
  }
}

export function useWorkspaceLayout() {
  const [leftOpen, setLeftOpen] = useState(true);
  const [mobileSidebarOpen, setMobileSidebarOpen] = useState(false);
  const [rightOpen, setRightOpen] = useState(true);
  const [mobileRightOpen, setMobileRightOpen] = useState(false);
  const [fullWidth, setFullWidth] = useState(readStoredFullWidth);
  const [sidebarWidth, setSidebarWidth] = useState(() =>
    readStoredWidth(
      SIDEBAR_WIDTH_STORAGE_KEY,
      DEFAULT_SIDEBAR_WIDTH,
      MIN_SIDEBAR_WIDTH,
      MAX_SIDEBAR_WIDTH,
    ),
  );
  const [rightPanelWidth, setRightPanelWidth] = useState(() =>
    readStoredWidth(
      RIGHT_PANEL_WIDTH_STORAGE_KEY,
      DEFAULT_RIGHT_PANEL_WIDTH,
      MIN_RIGHT_PANEL_WIDTH,
      MAX_RIGHT_PANEL_WIDTH,
    ),
  );

  const toggleFullWidth = useCallback(() => {
    setFullWidth((current) => {
      const next = !current;
      rememberFullWidth(next);
      return next;
    });
  }, []);

  const commitSidebarWidth = useCallback((next: number) => {
    rememberWidth(SIDEBAR_WIDTH_STORAGE_KEY, next);
  }, []);

  const commitRightPanelWidth = useCallback((next: number) => {
    rememberWidth(RIGHT_PANEL_WIDTH_STORAGE_KEY, next);
  }, []);

  return {
    leftOpen,
    setLeftOpen,
    mobileSidebarOpen,
    setMobileSidebarOpen,
    rightOpen,
    setRightOpen,
    mobileRightOpen,
    setMobileRightOpen,
    fullWidth,
    toggleFullWidth,
    sidebarWidth,
    setSidebarWidth,
    commitSidebarWidth,
    rightPanelWidth,
    setRightPanelWidth,
    commitRightPanelWidth,
  };
}
