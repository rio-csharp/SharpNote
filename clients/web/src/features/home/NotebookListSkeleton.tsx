import { useTranslator } from '@core/i18n/translator';

const SKELETON_COUNT = 6;

export function NotebookListSkeleton() {
  const t = useTranslator();

  return (
    <>
      <span className="sr-only" role="status">
        {t('notebooks.loading')}
      </span>
      <ul aria-hidden="true" className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-3">
        {Array.from({ length: SKELETON_COUNT }, (_, index) => (
          <li
            key={index}
            className="flex flex-col gap-3 rounded-2xl border border-line-strong/25 bg-card/70 p-4 backdrop-blur-md"
          >
            <div className="flex items-start gap-3">
              <div className="skeleton-bar h-9 w-9 shrink-0 rounded-xl" />
              <div className="flex flex-1 flex-col gap-2 pt-0.5">
                <div className="skeleton-bar h-4 w-3/4 rounded-md" />
                <div className="skeleton-bar h-3 w-1/2 rounded-md" />
              </div>
              <div className="skeleton-bar h-5 w-14 shrink-0 rounded-full" />
            </div>
            <div className="flex flex-col gap-1.5 pt-1">
              <div className="skeleton-bar h-3.5 w-full rounded-md" />
              <div className="skeleton-bar h-3.5 w-4/5 rounded-md" />
            </div>
            <div className="mt-2 border-t border-ink/6 pt-2.5">
              <div className="skeleton-bar h-3 w-1/3 rounded-md" />
            </div>
          </li>
        ))}
      </ul>
    </>
  );
}
