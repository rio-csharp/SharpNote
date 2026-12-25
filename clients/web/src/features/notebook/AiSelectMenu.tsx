import { useEffect, useRef, useState } from 'react';
import { handleMenuKeyDown } from '@core/ui/roving-focus';
import { useDismissibleMenu } from '@core/ui/use-dismissible-menu';

export interface MenuOption<T extends string> {
  value: T;
  label: string;
  description?: string;
  badge?: string;
  ariaLabel?: string;
}

interface AiSelectMenuProps<T extends string> {
  label: string;
  value: T;
  options: readonly MenuOption<T>[];
  onChange: (value: T) => void;
  disabled?: boolean;
  className?: string;
  buttonClassName: string;
  menuClassName?: string;
  menuPlacement?: 'top' | 'bottom';
}

export function AiSelectMenu<T extends string>({
  label,
  value,
  options,
  onChange,
  disabled = false,
  className,
  buttonClassName,
  menuClassName = 'left-0 right-0 min-w-52',
  menuPlacement = 'bottom',
}: AiSelectMenuProps<T>) {
  const [open, setOpen] = useState(false);
  const rootRef = useRef<HTMLDivElement>(null);
  const buttonRef = useRef<HTMLButtonElement>(null);
  const menuRef = useRef<HTMLDivElement>(null);
  const menuOpen = open && !disabled;
  useDismissibleMenu(menuOpen, () => setOpen(false), rootRef);
  const selected = options.find((option) => option.value === value);

  useEffect(() => {
    if (!menuOpen) return;
    const container = menuRef.current;
    if (!container) return;
    const target =
      container.querySelector<HTMLElement>('[role="menuitemradio"][aria-checked="true"]') ??
      container.querySelector<HTMLElement>('[role="menuitemradio"]:not([disabled])');
    target?.focus();
  }, [menuOpen]);

  return (
    <div ref={rootRef} className={`relative ${className ?? ''}`}>
      <button
        ref={buttonRef}
        type="button"
        aria-label={label}
        aria-haspopup="menu"
        aria-expanded={menuOpen}
        disabled={disabled}
        onClick={() => setOpen((current) => !current)}
        className={buttonClassName}
      >
        <span className="flex min-w-0 items-center gap-1.5">
          <span className="truncate">{selected?.label ?? ''}</span>
          {selected?.badge && (
            <span className="shrink-0 rounded-full bg-ink/8 px-1.5 py-0.5 text-[10px] text-muted">
              {selected.badge}
            </span>
          )}
        </span>
        <svg
          className={`h-3.5 w-3.5 shrink-0 text-muted transition-transform duration-150 ${menuOpen ? 'rotate-180' : ''}`}
          viewBox="0 0 24 24"
          fill="none"
          stroke="currentColor"
          strokeWidth={2}
          strokeLinecap="round"
          strokeLinejoin="round"
          aria-hidden="true"
        >
          <path d="m6 9 6 6 6-6" />
        </svg>
      </button>

      {menuOpen && (
        <div
          ref={menuRef}
          role="menu"
          onKeyDown={(event) =>
            handleMenuKeyDown(event, menuRef, () => {
              setOpen(false);
              buttonRef.current?.focus();
            })
          }
          className={`menu-pop absolute z-30 flex max-h-64 flex-col gap-0.5 overflow-y-auto rounded-xl border border-line-strong/40 bg-elevated p-1 shadow-lg backdrop-blur-md ${
            menuPlacement === 'top' ? 'bottom-full mb-1' : 'top-full mt-1'
          } ${menuClassName}`}
        >
          {options.map((option) => {
            const active = option.value === value;
            return (
              <button
                key={option.value}
                type="button"
                role="menuitemradio"
                aria-checked={active}
                aria-label={option.ariaLabel}
                onClick={() => {
                  setOpen(false);
                  onChange(option.value);
                  buttonRef.current?.focus();
                }}
                className={`flex w-full cursor-pointer items-start gap-2 rounded-lg px-2.5 py-2 text-left text-xs transition-colors hover:bg-ink/6 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary ${
                  active ? 'bg-primary/12 text-primary' : 'text-ink'
                }`}
              >
                <span className="flex min-w-0 flex-1 flex-col gap-0.5">
                  <span className="truncate font-medium">{option.label}</span>
                  {option.description && (
                    <span className="truncate text-[10px] text-muted">{option.description}</span>
                  )}
                </span>
                {option.badge && (
                  <span className="shrink-0 rounded-full bg-ink/8 px-1.5 py-0.5 text-[10px] text-muted">
                    {option.badge}
                  </span>
                )}
                {active && (
                  <svg
                    className="mt-0.5 h-3.5 w-3.5 shrink-0"
                    viewBox="0 0 24 24"
                    fill="none"
                    stroke="currentColor"
                    strokeWidth={2.2}
                    strokeLinecap="round"
                    strokeLinejoin="round"
                    aria-hidden="true"
                  >
                    <path d="m5 13 4 4L19 7" />
                  </svg>
                )}
              </button>
            );
          })}
        </div>
      )}
    </div>
  );
}
