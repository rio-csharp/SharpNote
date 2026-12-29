export interface SegmentedSwitchProps {
  label: string;
  leftLabel: string;
  rightLabel: string;
  isRightActive: boolean;
  onSelectLeft: () => void;
  onSelectRight: () => void;
  compact?: boolean;
}

export function SegmentedSwitch({
  label,
  leftLabel,
  rightLabel,
  isRightActive,
  onSelectLeft,
  onSelectRight,
  compact = false,
}: SegmentedSwitchProps) {
  return (
    <div
      role="group"
      aria-label={label}
      className={`relative grid grid-cols-2 items-center rounded-full border border-ink/10 bg-ink/7 p-0.5 select-none ${
        compact ? 'text-[10px]' : 'text-[11px]'
      }`}
    >
      <span
        aria-hidden="true"
        className={`pointer-events-none absolute top-0.5 bottom-0.5 left-0.5 w-[calc(50%-0.125rem)] rounded-full bg-elevated shadow-xs ring-1 ring-ink/8 transition-transform duration-200 ease-out ${
          isRightActive ? 'translate-x-full' : 'translate-x-0'
        }`}
      />
      <button
        type="button"
        aria-pressed={!isRightActive}
        onClick={onSelectLeft}
        className={`relative z-10 cursor-pointer rounded-full font-medium whitespace-nowrap transition-colors ${
          compact ? 'px-2 py-0.5' : 'px-2.5 py-0.5'
        } ${!isRightActive ? 'text-ink' : 'text-muted hover:text-ink'}`}
      >
        {leftLabel}
      </button>
      <button
        type="button"
        aria-pressed={isRightActive}
        onClick={onSelectRight}
        className={`relative z-10 cursor-pointer rounded-full font-medium whitespace-nowrap transition-colors ${
          compact ? 'px-2 py-0.5' : 'px-2.5 py-0.5'
        } ${isRightActive ? 'text-ink' : 'text-muted hover:text-ink'}`}
      >
        {rightLabel}
      </button>
    </div>
  );
}
