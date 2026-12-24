const MAX_SVG_CACHE = 32;
const svgCache = new Map<string, string>();

export function getCachedMermaidSvg(key: string): string | null {
  const cached = svgCache.get(key);
  if (cached === undefined) {
    return null;
  }
  svgCache.delete(key);
  svgCache.set(key, cached);
  return cached;
}

export function setCachedMermaidSvg(key: string, svg: string): void {
  if (svgCache.has(key)) {
    svgCache.delete(key);
  } else if (svgCache.size >= MAX_SVG_CACHE) {
    const oldest = svgCache.keys().next().value;
    if (oldest !== undefined) {
      svgCache.delete(oldest);
    }
  }
  svgCache.set(key, svg);
}

export function clearMermaidSvgCacheForTest(): void {
  svgCache.clear();
}
