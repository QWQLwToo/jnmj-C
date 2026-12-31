import { Spinner } from "@heroui/react";

// Layout belongs to the stationary slot; only the square SVG rotates.
// Keep the slot when work finishes so adjacent status text does not jump.
export function LoadingIndicator({ label, size = "lg", active = true }: {
  label: string; size?: "md" | "lg"; active?: boolean;
}) {
  return <span className="loading-indicator-slot" data-loading={active || undefined}>
    {active && <Spinner size={size} aria-label={label} />}
  </span>;
}
