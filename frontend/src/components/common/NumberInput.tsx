import React, { useEffect, useState } from 'react';

type NumberInputProps = Omit<React.InputHTMLAttributes<HTMLInputElement>, 'type' | 'value' | 'onChange' | 'min'> & {
  value: number;
  onValueChange: (value: number) => void;
  /** Allow values below this (default: negatives allowed). Use 0 for prices and quantities that can't go negative. */
  min?: number;
  /** Show an empty field (with the placeholder) instead of "0", e.g. for optional prices. */
  emptyWhenZero?: boolean;
};

const toText = (value: number, emptyWhenZero: boolean) =>
  emptyWhenZero && value === 0 ? '' : String(value);

const parse = (text: string) => {
  if (text === '' || text === '-' || text === '.' || text === '-.') return 0;
  const n = Number(text);
  return Number.isFinite(n) ? n : 0;
};

/**
 * A number field that keeps what the user typed as text. A plain controlled
 * `<input type="number" value={n}>` leaves the starting "0" in place, so typing 55 shows "055".
 * Here leading zeros are dropped as you type ("055" → "55", "0.5" stays), anything that isn't a
 * number is ignored, and the parent always gets a number (an empty field counts as 0).
 */
export const NumberInput: React.FC<NumberInputProps> = ({
  value,
  onValueChange,
  min,
  step,
  emptyWhenZero = false,
  onFocus,
  ...rest
}) => {
  const [text, setText] = useState(() => toText(value, emptyWhenZero));
  const allowNegative = min === undefined || min < 0;
  const allowDecimal = step !== undefined && String(step) !== '1';
  const pattern = new RegExp(`^${allowNegative ? '-?' : ''}\\d*${allowDecimal ? '\\.?\\d*' : ''}$`);

  // Follow changes made from outside (form reset, opening another product).
  useEffect(() => {
    if (parse(text) !== value) setText(toText(value, emptyWhenZero));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [value, emptyWhenZero]);

  return (
    <input
      {...rest}
      type="text"
      inputMode={allowDecimal ? 'decimal' : 'numeric'}
      value={text}
      onFocus={(e) => {
        // Selecting the content means typing replaces a lone "0" instead of appending to it.
        e.currentTarget.select();
        onFocus?.(e);
      }}
      onChange={(e) => {
        const raw = e.target.value.replace(',', '.').trim();
        if (!pattern.test(raw)) return; // ignore letters and other stray characters
        const cleaned = raw.replace(/^(-?)0+(?=\d)/, '$1');
        setText(cleaned);
        onValueChange(parse(cleaned));
      }}
    />
  );
};
