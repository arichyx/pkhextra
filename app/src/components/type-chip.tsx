import { useApp } from "@/lib/store";
import { typeColor } from "@/lib/pokemon";
import { cn } from "@/lib/utils";

export function TypeChip({ type, className, size = "md" }: { type: number; className?: string; size?: "sm" | "md" }) {
  const names = useApp((s) => s.lists?.types);
  if (type < 0) return null;
  const c = typeColor(type);
  return (
    <span
      className={cn(
        "inline-flex shrink-0 items-center gap-1.5 rounded-full font-medium whitespace-nowrap",
        size === "sm" ? "h-5 px-2 text-[11px]" : "h-6 px-2.5 text-xs",
        className,
      )}
      style={{
        color: `color-mix(in oklch, ${c} 55%, white)`,
        background: `color-mix(in oklch, ${c} 20%, transparent)`,
        boxShadow: `inset 0 0 0 1px color-mix(in oklch, ${c} 38%, transparent)`,
      }}
    >
      <span className="size-1.5 rounded-full" style={{ background: c }} />
      {names?.[type] ?? `#${type}`}
    </span>
  );
}
